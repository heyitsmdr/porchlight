package sim

import (
	"math"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

// Movement limits. The client walks at 4 units a second; the server allows
// a little more, and lets distance build up briefly so uneven network
// timing doesn't trip the check.
const (
	maxSpeed     = 6.0 // units per second
	maxAllowance = 3.0 // units of movement that can be saved up
)

// Resident is a player who lives in the neighborhood, online or not.
type Resident struct {
	PlayerID       string
	X, Z, Heading  float64
	allowance      float64
	allowanceSince time.Time
}

// resident returns the player's resident record, creating it at their
// front door if they have never been here.
func (n *Neighborhood) resident(playerID string, home *Plot) *Resident {
	if r := n.residents[playerID]; r != nil {
		return r
	}
	l := n.LayoutOf(home)
	r := &Resident{PlayerID: playerID, X: l.DoorX, Z: l.DoorZ, Heading: l.DoorHeading}
	n.residents[playerID] = r
	n.dirty = true
	return r
}

// move applies a Move intent. It returns false if the move was refused, in
// which case the resident is unchanged.
func (n *Neighborhood) move(r *Resident, m *pb.Move, now time.Time) bool {
	x, z, h := float64(m.X), float64(m.Z), float64(m.Heading)
	if !finite(x) || !finite(z) || !finite(h) {
		return false
	}
	x, z = n.Bounds().Clamp(x, z)

	// Top up the allowance for the time since it was last used.
	if !r.allowanceSince.IsZero() {
		r.allowance += now.Sub(r.allowanceSince).Seconds() * maxSpeed
	} else {
		r.allowance = maxAllowance
	}
	r.allowance = math.Min(r.allowance, maxAllowance)
	r.allowanceSince = now

	d := math.Hypot(x-r.X, z-r.Z)
	if d > r.allowance {
		return false
	}
	r.allowance -= d
	r.X, r.Z, r.Heading = x, z, math.Mod(h, 360)
	return true
}

func finite(f float64) bool { return !math.IsNaN(f) && !math.IsInf(f, 0) }

func (n *Neighborhood) playerToProto(s *Session) *pb.Player {
	r := n.residents[s.Player.ID]
	out := &pb.Player{Id: s.Player.ID, Name: s.Player.Name}
	if home := n.homeOf(s.Player.ID); home != nil {
		out.HomePlotId = int32(home.ID)
	}
	if r != nil {
		out.X, out.Z, out.Heading = float32(r.X), float32(r.Z), float32(r.Heading)
	}
	return out
}

func movedToProto(r *Resident) *pb.ServerMessage {
	return &pb.ServerMessage{Msg: &pb.ServerMessage_PlayerMoved{PlayerMoved: &pb.PlayerMoved{
		PlayerId: r.PlayerID, X: float32(r.X), Z: float32(r.Z), Heading: float32(r.Heading),
	}}}
}

func rectToProto(r Rect) *pb.Rect {
	return &pb.Rect{X: float32(r.X), Z: float32(r.Z), Width: float32(r.Width), Depth: float32(r.Depth)}
}
