// Command neighborhood runs a single neighborhood server for local
// development. State is kept in a SQLite database and survives restarts.
// Players sign in with Steam when the server has a Steam Web API key
// (STEAM_WEB_API_KEY), and with development tokens unless -dev-signin=false.
// Development tokens prove nothing, so don't expose it publicly with them on.
package main

import (
	"context"
	"errors"
	"flag"
	"log/slog"
	"net/http"
	"os"
	"os/signal"
	"syscall"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/auth"
	"github.com/heyitsmdr/porchlight/server/internal/gateway"
	"github.com/heyitsmdr/porchlight/server/internal/maps"
	"github.com/heyitsmdr/porchlight/server/internal/sim"
	"github.com/heyitsmdr/porchlight/server/internal/store"
)

func main() {
	addr := flag.String("addr", "127.0.0.1:7777", "address to listen on")
	dbPath := flag.String("db", "porchlight.db", "SQLite database file")
	id := flag.String("neighborhood", "dev", "ID of the neighborhood to run")
	mapsDir := flag.String("maps", "../maps", "folder of map files exported from the neighborhood scenes")
	mapName := flag.String("map", "ElmStreet", "map to lay out a new neighborhood on; a saved one keeps its own")
	tick := flag.Duration("tick", time.Second, "simulation tick interval")
	grow := flag.Duration("grow", 2*time.Minute, "how long a tomato takes to ripen")
	saveEvery := flag.Duration("save", 10*time.Second, "how often to save changed state")
	rent := flag.Int64("rent", 20, "coins charged per rent period")
	rentEvery := flag.Duration("rent-every", 10*time.Minute, "how often rent is charged")
	mailDelay := flag.Duration("mail", time.Minute, "how long a letter takes to arrive")
	devSignIn := flag.Bool("dev-signin", true, "let players sign in with development tokens (local development only)")
	steamAppID := flag.String("steam-app-id", "2960740", "Steam app ID that sign-in tickets must be for")
	flag.Parse()

	log := slog.New(slog.NewTextHandler(os.Stderr, nil))
	signIn := auth.Service{AllowDev: *devSignIn, Log: log}
	// The key is a secret, so it comes from the environment, not a flag
	// that would show in the process list.
	if key := os.Getenv("STEAM_WEB_API_KEY"); key != "" {
		signIn.Steam = &auth.Steam{AppID: *steamAppID, Key: key}
	}
	if err := run(*addr, *dbPath, *mapsDir, *mapName, *grow, signIn, sim.Config{
		ID:         *id,
		Tick:       *tick,
		SaveEvery:  *saveEvery,
		RentAmount: *rent,
		RentEvery:  *rentEvery,
		MailDelay:  *mailDelay,
		Log:        log,
	}, log); err != nil {
		log.Error("server failed", "err", err)
		os.Exit(1)
	}
}

func run(addr, dbPath, mapsDir, mapName string, grow time.Duration, signIn auth.Service, cfg sim.Config, log *slog.Logger) error {
	// SIGTERM is what systemd sends to stop a service, so the last save
	// happens on a deploy or reboot too, not only on Ctrl+C.
	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)
	defer stop()

	db, err := store.Open(ctx, dbPath)
	if err != nil {
		return err
	}
	defer db.Close()

	cfg.GrowTimes = map[string]time.Duration{"tomato": grow}
	cfg.Save = db.SaveNeighborhood
	cfg.Journal = db.Journal

	var n *sim.Neighborhood
	snap, err := db.LoadNeighborhood(ctx, cfg.ID)
	switch {
	case errors.Is(err, store.ErrNotFound):
		if cfg.LastObjectID, cfg.LastJournalID, err = db.LastIDs(ctx); err != nil {
			return err
		}
		if cfg.Map, err = maps.LoadNamed(mapsDir, mapName); err != nil {
			return err
		}
		n = sim.NewNeighborhood(cfg)
		log.Info("created neighborhood", "neighborhood", cfg.ID, "map", cfg.Map.Name, "map_version", cfg.Map.Version, "plots", len(cfg.Map.Plots))
	case err != nil:
		return err
	default:
		if cfg.Map, err = maps.LoadNamed(mapsDir, snap.Map); err != nil {
			return err
		}
		if n, err = sim.Restore(cfg, snap); err != nil {
			return err
		}
		log.Info("loaded neighborhood", "neighborhood", snap.ID, "map", cfg.Map.Name, "map_version", cfg.Map.Version, "plots", len(cfg.Map.Plots))
	}

	// Run stops when ctx is cancelled and saves one last time; wait for it
	// before closing the database.
	simDone := make(chan struct{})
	go func() {
		n.Run(ctx)
		close(simDone)
	}()
	defer func() { <-simDone }()

	mux := http.NewServeMux()
	signIn.Accounts = db
	mux.Handle("/ws", gateway.Handler(n, signIn, log))
	srv := &http.Server{Addr: addr, Handler: mux, ReadHeaderTimeout: 10 * time.Second}

	go func() {
		<-ctx.Done()
		shutdownCtx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
		defer cancel()
		srv.Shutdown(shutdownCtx)
	}()

	log.Info("neighborhood server listening", "addr", "ws://"+addr+"/ws", "db", dbPath, "tick", cfg.Tick, "grow", grow, "rent", cfg.RentAmount, "rent_every", cfg.RentEvery, "mail", cfg.MailDelay,
		"steam_signin", signIn.Steam != nil, "dev_signin", signIn.AllowDev)
	if err := srv.ListenAndServe(); err != nil && !errors.Is(err, http.ErrServerClosed) {
		stop()
		return err
	}
	return nil
}
