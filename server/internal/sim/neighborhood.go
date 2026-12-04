package sim

import (
	"context"
	"log/slog"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

// sessionBuffer is how many outgoing messages a session may have queued
// before the neighborhood treats the client as stuck and drops it.
const sessionBuffer = 256

// Session is one connected client. The neighborhood writes to Out and
// closes it when the session ends, for any reason.
type Session struct {
	Name string
	Out  <-chan *pb.ServerMessage

	out chan *pb.ServerMessage
}

type intent struct {
	session *Session
	msg     *pb.ClientMessage
}

// Neighborhood runs one neighborhood's simulation. All state is owned by
// the Run goroutine; everything else talks to it through channels.
type Neighborhood struct {
	plot *Plot
	tick time.Duration
	now  func() time.Time
	log  *slog.Logger

	joins   chan *Session
	leaves  chan *Session
	intents chan intent
	done    chan struct{}

	sessions map[*Session]struct{}
}

// Config sets up a neighborhood.
type Config struct {
	PlotWidth, PlotHeight int
	GrowTimes             map[string]time.Duration
	Tick                  time.Duration
	Now                   func() time.Time // defaults to time.Now
	Log                   *slog.Logger     // defaults to slog.Default()
}

// NewNeighborhood makes a neighborhood. Call Run to start it.
func NewNeighborhood(cfg Config) *Neighborhood {
	if cfg.Now == nil {
		cfg.Now = time.Now
	}
	if cfg.Log == nil {
		cfg.Log = slog.Default()
	}
	return &Neighborhood{
		plot:     NewPlot(cfg.PlotWidth, cfg.PlotHeight, cfg.GrowTimes),
		tick:     cfg.Tick,
		now:      cfg.Now,
		log:      cfg.Log,
		joins:    make(chan *Session),
		leaves:   make(chan *Session),
		intents:  make(chan intent, 64),
		done:     make(chan struct{}),
		sessions: make(map[*Session]struct{}),
	}
}

// Run ticks the simulation until ctx is cancelled.
func (n *Neighborhood) Run(ctx context.Context) {
	defer close(n.done)
	ticker := time.NewTicker(n.tick)
	defer ticker.Stop()
	defer func() {
		for s := range n.sessions {
			n.drop(s)
		}
	}()

	for {
		select {
		case <-ctx.Done():
			return
		case s := <-n.joins:
			n.sessions[s] = struct{}{}
			now := n.now()
			n.send(s, &pb.ServerMessage{Msg: &pb.ServerMessage_Welcome{Welcome: &pb.Welcome{
				ServerTimeMs: now.UnixMilli(),
				Plot:         plotToProto(n.plot, now),
			}}})
			n.log.Info("player joined", "name", s.Name, "players", len(n.sessions))
		case s := <-n.leaves:
			if _, ok := n.sessions[s]; ok {
				n.drop(s)
				n.log.Info("player left", "name", s.Name, "players", len(n.sessions))
			}
		case in := <-n.intents:
			if _, ok := n.sessions[in.session]; ok {
				n.handle(in)
			}
		case <-ticker.C:
			now := n.now()
			for _, t := range n.plot.Advance(now) {
				n.broadcastTile(t, now)
			}
		}
	}
}

// Join registers a new session. It returns nil if the neighborhood has stopped.
func (n *Neighborhood) Join(ctx context.Context, name string) *Session {
	out := make(chan *pb.ServerMessage, sessionBuffer)
	s := &Session{Name: name, Out: out, out: out}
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
		t   *Tile
		err error
	)
	switch m := in.msg.Msg.(type) {
	case *pb.ClientMessage_PlantSeed:
		t, err = n.plot.Plant(int(m.PlantSeed.X), int(m.PlantSeed.Y), m.PlantSeed.CropKind, now)
		if err == nil {
			n.log.Info("planted", "name", in.session.Name, "x", t.X, "y", t.Y, "kind", t.Crop.Kind)
		}
	case *pb.ClientMessage_Harvest:
		var c Crop
		t, c, err = n.plot.Harvest(int(m.Harvest.X), int(m.Harvest.Y), now)
		if err == nil {
			n.log.Info("harvested", "name", in.session.Name, "x", t.X, "y", t.Y, "kind", c.Kind)
		}
	case *pb.ClientMessage_Join:
		return // already joined; ignore repeats
	default:
		return
	}
	if err != nil {
		n.send(in.session, &pb.ServerMessage{Msg: &pb.ServerMessage_Error{Error: &pb.Error{Message: err.Error()}}})
		return
	}
	n.broadcastTile(t, now)
}

func (n *Neighborhood) broadcastTile(t *Tile, now time.Time) {
	msg := &pb.ServerMessage{Msg: &pb.ServerMessage_TileUpdate{TileUpdate: &pb.TileUpdate{
		ServerTimeMs: now.UnixMilli(),
		Tile:         tileToProto(t, now),
	}}}
	for s := range n.sessions {
		n.send(s, msg)
	}
}

// send queues a message without blocking the simulation. A client that
// can't keep up is dropped; it can reconnect and get a fresh Welcome.
func (n *Neighborhood) send(s *Session, msg *pb.ServerMessage) {
	select {
	case s.out <- msg:
	default:
		n.log.Warn("dropping slow client", "name", s.Name)
		n.drop(s)
	}
}

func (n *Neighborhood) drop(s *Session) {
	delete(n.sessions, s)
	close(s.out)
}
