// Command neighborhood runs a single neighborhood server for local
// development. State lives in memory and is lost when it stops.
package main

import (
	"context"
	"errors"
	"flag"
	"log/slog"
	"net/http"
	"os"
	"os/signal"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/gateway"
	"github.com/heyitsmdr/porchlight/server/internal/sim"
)

func main() {
	addr := flag.String("addr", "127.0.0.1:7777", "address to listen on")
	tick := flag.Duration("tick", time.Second, "simulation tick interval")
	grow := flag.Duration("grow", 2*time.Minute, "how long a tomato takes to ripen")
	width := flag.Int("width", 8, "plot width in tiles")
	height := flag.Int("height", 6, "plot height in tiles")
	flag.Parse()

	log := slog.New(slog.NewTextHandler(os.Stderr, nil))
	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt)
	defer stop()

	n := sim.NewNeighborhood(sim.Config{
		PlotWidth:  *width,
		PlotHeight: *height,
		GrowTimes:  map[string]time.Duration{"tomato": *grow},
		Tick:       *tick,
		Log:        log,
	})
	go n.Run(ctx)

	mux := http.NewServeMux()
	mux.Handle("/ws", gateway.Handler(n, log))
	srv := &http.Server{Addr: *addr, Handler: mux, ReadHeaderTimeout: 10 * time.Second}

	go func() {
		<-ctx.Done()
		shutdownCtx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
		defer cancel()
		srv.Shutdown(shutdownCtx)
	}()

	log.Info("neighborhood server listening", "addr", "ws://"+*addr+"/ws", "tick", *tick, "grow", *grow)
	if err := srv.ListenAndServe(); err != nil && !errors.Is(err, http.ErrServerClosed) {
		log.Error("server failed", "err", err)
		os.Exit(1)
	}
}
