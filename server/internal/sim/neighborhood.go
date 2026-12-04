package sim

import (
	"context"
	"fmt"
	"log/slog"
	"sync/atomic"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

// sessionBuffer is how many outgoing messages a session may have queued
// before the neighborhood treats the client as stuck and drops it.
const sessionBuffer = 256

// finalSaveTimeout bounds the save made when the neighborhood stops.
const finalSaveTimeout = 10 * time.Second

// Player is an authenticated account. Signing in happens before a player
// reaches the neighborhood, so the simulation never sees credentials.
type Player struct {
	ID   string
	Name string
}

// Session is one connected client. The neighborhood writes to Out and
// closes it when the session ends, for any reason.
type Session struct {
	Player Player
	Out    <-chan *pb.ServerMessage

	out chan *pb.ServerMessage
}

type intent struct {
	session *Session
	msg     *pb.ClientMessage
}

// Neighborhood runs one neighborhood's simulation. All state is owned by
// the Run goroutine; everything else talks to it through channels.
type Neighborhood struct {
	id         string
	streetName string
	plotWidth  int
	plotHeight int
	plots      []*Plot // plots[i].ID == i+1

	tick      time.Duration
	saveEvery time.Duration
	save      SaveFunc
	now       func() time.Time
	log       *slog.Logger

	joins   chan *Session
	leaves  chan *Session
	intents chan intent
	done    chan struct{}

	sessions  map[*Session]struct{}
	online    map[string]*Session  // player ID to their current session
	residents map[string]*Resident // player ID to where they are, online or not

	// dirty means state changed since the last snapshot was handed to the saver.
	dirty bool
	// saveFailed is set by the saver when a write fails, so the next save
	// interval tries again even if nothing else changed.
	saveFailed atomic.Bool
}

// Config sets up a neighborhood.
type Config struct {
	ID         string // defaults to "dev"
	StreetName string // defaults to "Elm Street"
	PlotCount  int    // number of plots on the street
	PlotWidth  int
	PlotHeight int
	GrowTimes  map[string]time.Duration
	Tick       time.Duration

	// Save, if set, is called with a snapshot every SaveEvery while state
	// has changed, and once more when Run returns. It runs on its own
	// goroutine and never blocks the tick loop.
	Save      SaveFunc
	SaveEvery time.Duration // defaults to 10s

	Now func() time.Time // defaults to time.Now
	Log *slog.Logger     // defaults to slog.Default()
}

func (cfg *Config) defaults() {
	if cfg.ID == "" {
		cfg.ID = "dev"
	}
	if cfg.StreetName == "" {
		cfg.StreetName = "Elm Street"
	}
	if cfg.SaveEvery <= 0 {
		cfg.SaveEvery = 10 * time.Second
	}
	if cfg.Now == nil {
		cfg.Now = time.Now
	}
	if cfg.Log == nil {
		cfg.Log = slog.Default()
	}
}

// NewNeighborhood makes a fresh neighborhood of vacant plots. Call Run to start it.
func NewNeighborhood(cfg Config) *Neighborhood {
	cfg.defaults()
	n := newNeighborhood(cfg, cfg.ID, cfg.StreetName, cfg.PlotWidth, cfg.PlotHeight)
	for i := 0; i < cfg.PlotCount; i++ {
		p := NewPlot(cfg.PlotWidth, cfg.PlotHeight, cfg.GrowTimes)
		p.ID, p.Number = i+1, i+1
		n.plots = append(n.plots, p)
	}
	n.dirty = true // a new neighborhood hasn't been saved yet
	return n
}

// Restore rebuilds a neighborhood from a saved snapshot. The snapshot's
// identity and plot sizes win over cfg; cfg supplies the rules and timing.
func Restore(cfg Config, s *Snapshot) (*Neighborhood, error) {
	cfg.defaults()
	n := newNeighborhood(cfg, s.ID, s.StreetName, s.PlotWidth, s.PlotHeight)
	now := cfg.Now()
	for i, ps := range s.Plots {
		if ps.ID != i+1 {
			return nil, fmt.Errorf("plot %d is stored at position %d; plot IDs must run 1..n", ps.ID, i+1)
		}
		p := NewPlot(s.PlotWidth, s.PlotHeight, cfg.GrowTimes)
		p.ID, p.Number, p.OwnerID, p.OwnerName = ps.ID, ps.Number, ps.OwnerID, ps.OwnerName
		for _, c := range ps.Crops {
			t, err := p.Tile(c.X, c.Y)
			if err != nil {
				return nil, fmt.Errorf("plot %d crop at %d,%d: %w", ps.ID, c.X, c.Y, err)
			}
			t.Crop = &Crop{Kind: c.Kind, PlantedAt: c.PlantedAt, RipeAt: c.RipeAt}
			t.reported = t.Crop.StageAt(now)
		}
		n.plots = append(n.plots, p)
	}
	for _, rs := range s.Residents {
		if n.homeOf(rs.PlayerID) == nil {
			continue // no longer lives here
		}
		n.residents[rs.PlayerID] = &Resident{PlayerID: rs.PlayerID, X: rs.X, Z: rs.Z, Heading: rs.Heading}
	}
	return n, nil
}

func newNeighborhood(cfg Config, id, street string, w, h int) *Neighborhood {
	return &Neighborhood{
		id:         id,
		streetName: street,
		plotWidth:  w,
		plotHeight: h,
		tick:       cfg.Tick,
		saveEvery:  cfg.SaveEvery,
		save:       cfg.Save,
		now:        cfg.Now,
		log:        cfg.Log,
		joins:      make(chan *Session),
		leaves:     make(chan *Session),
		intents:    make(chan intent, 64),
		done:       make(chan struct{}),
		sessions:   make(map[*Session]struct{}),
		online:     make(map[string]*Session),
		residents:  make(map[string]*Resident),
	}
}

// Run ticks the simulation until ctx is cancelled, then saves a final snapshot.
func (n *Neighborhood) Run(ctx context.Context) {
	defer close(n.done)
	ticker := time.NewTicker(n.tick)
	defer ticker.Stop()

	var saveTick <-chan time.Time
	saves := make(chan *Snapshot, 1)
	saverDone := make(chan struct{})
	if n.save != nil {
		t := time.NewTicker(n.saveEvery)
		defer t.Stop()
		saveTick = t.C
		go n.saver(saves, saverDone)
	} else {
		close(saverDone)
	}

	defer func() {
		for s := range n.sessions {
			n.drop(s)
		}
		close(saves)
		<-saverDone
		if n.save != nil && (n.dirty || n.saveFailed.Load()) {
			sctx, cancel := context.WithTimeout(context.Background(), finalSaveTimeout)
			defer cancel()
			if err := n.save(sctx, n.snapshot()); err != nil {
				n.log.Error("final save failed", "neighborhood", n.id, "err", err)
			} else {
				n.log.Info("saved neighborhood", "neighborhood", n.id)
			}
		}
	}()

	for {
		select {
		case <-ctx.Done():
			return
		case s := <-n.joins:
			n.join(s)
		case s := <-n.leaves:
			if _, ok := n.sessions[s]; ok {
				n.drop(s)
			}
		case in := <-n.intents:
			if _, ok := n.sessions[in.session]; ok {
				n.handle(in)
			}
		case <-ticker.C:
			now := n.now()
			for _, p := range n.plots {
				for _, t := range p.Advance(now) {
					n.broadcastTile(p, t, now)
				}
			}
		case <-saveTick:
			if n.saveFailed.Swap(false) {
				n.dirty = true
			}
			if !n.dirty {
				continue
			}
			select {
			case saves <- n.snapshot():
				n.dirty = false
			default:
				// The saver is still writing the last one; try next interval.
			}
		}
	}
}

func (n *Neighborhood) saver(saves <-chan *Snapshot, done chan<- struct{}) {
	defer close(done)
	for s := range saves {
		ctx, cancel := context.WithTimeout(context.Background(), finalSaveTimeout)
		err := n.save(ctx, s)
		cancel()
		if err != nil {
			n.log.Error("save failed", "neighborhood", n.id, "err", err)
			n.saveFailed.Store(true)
		}
	}
}

func (n *Neighborhood) join(s *Session) {
	// One session per player: a new sign-in replaces the old one.
	if old := n.online[s.Player.ID]; old != nil {
		n.sendError(old, "you signed in from somewhere else")
		n.drop(old)
	}

	home := n.homeOf(s.Player.ID)
	switch {
	case home == nil:
		home = n.vacantPlot()
		if home == nil {
			n.sendError(s, "this neighborhood is full")
			close(s.out)
			return
		}
		home.OwnerID, home.OwnerName = s.Player.ID, s.Player.Name
		n.dirty = true
		n.log.Info("assigned plot", "player", s.Player.Name, "plot", home.ID, "address", n.address(home))
		n.broadcastPlot(home)
	case home.OwnerName != s.Player.Name:
		home.OwnerName = s.Player.Name
		n.broadcastPlot(home)
	}

	n.resident(s.Player.ID, home)
	n.sessions[s] = struct{}{}
	n.online[s.Player.ID] = s
	n.broadcastExcept(s, &pb.ServerMessage{Msg: &pb.ServerMessage_PlayerJoined{PlayerJoined: &pb.PlayerJoined{
		Player: n.playerToProto(s),
	}}})

	now := n.now()
	w := &pb.Welcome{
		ServerTimeMs: now.UnixMilli(),
		PlayerId:     s.Player.ID,
		HomePlotId:   int32(home.ID),
		StreetName:   n.streetName,
		Plots:        make([]*pb.Plot, len(n.plots)),
		Street:       rectToProto(n.Street()),
		Bounds:       rectToProto(n.Bounds()),
	}
	for i, p := range n.plots {
		w.Plots[i] = n.plotToProto(p, now)
	}
	for _, o := range n.online {
		w.Players = append(w.Players, n.playerToProto(o))
	}
	n.send(s, &pb.ServerMessage{Msg: &pb.ServerMessage_Welcome{Welcome: w}})
	n.log.Info("player joined", "player", s.Player.Name, "address", n.address(home), "players", len(n.sessions))
}

func (n *Neighborhood) homeOf(playerID string) *Plot {
	for _, p := range n.plots {
		if p.OwnerID == playerID {
			return p
		}
	}
	return nil
}

func (n *Neighborhood) vacantPlot() *Plot {
	for _, p := range n.plots {
		if p.OwnerID == "" {
			return p
		}
	}
	return nil
}

func (n *Neighborhood) plot(id int32) *Plot {
	if id < 1 || int(id) > len(n.plots) {
		return nil
	}
	return n.plots[id-1]
}

func (n *Neighborhood) address(p *Plot) string {
	return fmt.Sprintf("%d %s", p.Number, n.streetName)
}

// Join registers a new session for a signed-in player. It returns nil if
// the neighborhood has stopped.
func (n *Neighborhood) Join(ctx context.Context, player Player) *Session {
	out := make(chan *pb.ServerMessage, sessionBuffer)
	s := &Session{Player: player, Out: out, out: out}
	select {
	case n.joins <- s:
		return s
	case <-ctx.Done():
		return nil
	case <-n.done:
		return nil
	}
}

// Leave ends a session. Safe to call more than once.
func (n *Neighborhood) Leave(s *Session) {
	select {
	case n.leaves <- s:
	case <-n.done:
	}
}

// Submit queues a client intent.
func (n *Neighborhood) Submit(ctx context.Context, s *Session, msg *pb.ClientMessage) {
	select {
	case n.intents <- intent{session: s, msg: msg}:
	case <-ctx.Done():
	case <-n.done:
	}
}

func (n *Neighborhood) handle(in intent) {
	now := n.now()
	var (
		p   *Plot
		t   *Tile
		err error
	)
	switch m := in.msg.Msg.(type) {
	case *pb.ClientMessage_PlantSeed:
		if p, err = n.ownPlot(in.session, m.PlantSeed.PlotId); err == nil {
			t, err = p.Plant(int(m.PlantSeed.X), int(m.PlantSeed.Y), m.PlantSeed.CropKind, now)
		}
		if err == nil {
			n.log.Info("planted", "player", in.session.Player.Name, "plot", p.ID, "x", t.X, "y", t.Y, "kind", t.Crop.Kind)
		}
	case *pb.ClientMessage_Harvest:
		var c Crop
		if p, err = n.ownPlot(in.session, m.Harvest.PlotId); err == nil {
			t, c, err = p.Harvest(int(m.Harvest.X), int(m.Harvest.Y), now)
		}
		if err == nil {
			n.log.Info("harvested", "player", in.session.Player.Name, "plot", p.ID, "x", t.X, "y", t.Y, "kind", c.Kind)
		}
	case *pb.ClientMessage_Move:
		r := n.residents[in.session.Player.ID]
		if r == nil {
			return
		}
		if n.move(r, m.Move, now) {
			n.dirty = true
			n.broadcastExcept(in.session, movedToProto(r))
		} else {
			n.send(in.session, movedToProto(r)) // snap the client back
		}
		return
	case *pb.ClientMessage_Join:
		return // already joined; ignore repeats
	default:
		return
	}
	if err != nil {
		n.sendError(in.session, err.Error())
		return
	}
	n.dirty = true
	n.broadcastTile(p, t, now)
}

// ownPlot returns the plot if the session's player lives there.
func (n *Neighborhood) ownPlot(s *Session, id int32) (*Plot, error) {
	p := n.plot(id)
	if p == nil {
		return nil, ErrNoSuchPlot
	}
	if p.OwnerID != s.Player.ID {
		return nil, ErrNotYourPlot
	}
	return p, nil
}

func (n *Neighborhood) broadcastTile(p *Plot, t *Tile, now time.Time) {
	n.broadcast(&pb.ServerMessage{Msg: &pb.ServerMessage_TileUpdate{TileUpdate: &pb.TileUpdate{
		ServerTimeMs: now.UnixMilli(),
		PlotId:       int32(p.ID),
		Tile:         tileToProto(t, now),
	}}})
}

func (n *Neighborhood) broadcastPlot(p *Plot) {
	n.broadcast(&pb.ServerMessage{Msg: &pb.ServerMessage_PlotUpdate{PlotUpdate: &pb.PlotUpdate{
		ServerTimeMs: n.now().UnixMilli(),
		Plot:         n.plotToProto(p, n.now()),
	}}})
}

func (n *Neighborhood) broadcast(msg *pb.ServerMessage) {
	n.broadcastExcept(nil, msg)
}

func (n *Neighborhood) broadcastExcept(skip *Session, msg *pb.ServerMessage) {
	for s := range n.sessions {
		if s != skip {
			n.send(s, msg)
		}
	}
}

func (n *Neighborhood) sendError(s *Session, message string) {
	n.send(s, &pb.ServerMessage{Msg: &pb.ServerMessage_Error{Error: &pb.Error{Message: message}}})
}

// send queues a message without blocking the simulation. A client that
// can't keep up is dropped; it can reconnect and get a fresh Welcome.
func (n *Neighborhood) send(s *Session, msg *pb.ServerMessage) {
	select {
	case s.out <- msg:
	default:
		if _, ok := n.sessions[s]; ok {
			n.log.Warn("dropping slow client", "player", s.Player.Name)
			n.drop(s)
		}
	}
}

func (n *Neighborhood) drop(s *Session) {
	if _, ok := n.sessions[s]; !ok {
		return
	}
	delete(n.sessions, s)
	close(s.out)
	if n.online[s.Player.ID] != s {
		return
	}
	delete(n.online, s.Player.ID)
	n.log.Info("player left", "player", s.Player.Name, "players", len(n.sessions))
	n.broadcast(&pb.ServerMessage{Msg: &pb.ServerMessage_PlayerLeft{PlayerLeft: &pb.PlayerLeft{PlayerId: s.Player.ID}}})
}
