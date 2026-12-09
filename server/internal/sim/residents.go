package sim

import (
	"math"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

// Movement limits. The client walks at 4 units a second and runs at 7;
// the server allows a little more, and lets distance build up briefly so
// uneven network timing doesn't trip the check.
const (
	maxSpeed     = 9.0 // units per second
	maxAllowance = 3.0 // units of movement that can be saved up
)

// Emotes are cosmetic animations the server passes on to everyone else on
// the street. It only checks the name and how often they come.
var emotes = map[string]bool{"jump": true}

// minEmoteGap is the shortest time between two emotes from one player.
// The client lets a jump start again 0.53 s into the last one, as it lands,
// so this passes every jump on while stopping a flood.
const minEmoteGap = 300 * time.Millisecond

// Resident is a player who lives in the neighborhood, online or not.
type Resident struct {
	PlayerID      string
	X, Z, Heading float64
	// Inside is the ID of the plot whose house the resident is in, or 0
	// when they are out. Inside, the character stands at that house's door
	// spot and doesn't move.
	Inside int
	// InBuilding is the ID of the town building the resident is in, or
	// empty. Like a house, the character stands at its door spot.
	InBuilding     string
	allowance      float64
	allowanceSince time.Time
	lastEmote      time.Time
}

// resident returns the player's resident record, creating it at their
// front door if they have never been here.
func (n *Neighborhood) resident(playerID string, home *Plot) *Resident {
	if r := n.residents[playerID]; r != nil {
		return r
	}
	r := &Resident{PlayerID: playerID, X: home.Door.X, Z: home.Door.Z, Heading: home.Door.Heading}
	n.residents[playerID] = r
	n.dirty = true
	return r
}

// move applies a Move intent. It returns false if the move was refused, in
// which case the resident is unchanged.
func (n *Neighborhood) move(r *Resident, m *pb.Move, now time.Time) bool {
	x, z, h := float64(m.X), float64(m.Z), float64(m.Heading)
	if r.isInside() {
		return false // walk out with LeaveHouse first
	}
	if !finite(x) || !finite(z) || !finite(h) {
		return false
	}
	// Slide the move out of anything solid, as the client does, and refuse
	// one that passes through something on the way.
	b := n.Bounds()
	x, z = b.Clamp(x, z)
	x, z = b.Clamp(collide(n.obstacles(), x, z))

	// Top up the allowance for the time since it was last used.
	if !r.allowanceSince.IsZero() {
		r.allowance += now.Sub(r.allowanceSince).Seconds() * maxSpeed
	} else {
		r.allowance = maxAllowance
	}
	r.allowance = math.Min(r.allowance, maxAllowance)
	r.allowanceSince = now

	d := math.Hypot(x-r.X, z-r.Z)
	if d > r.allowance || blocked(n.obstacles(), r.X, r.Z, x, z) {
		return false
	}
	r.allowance -= d
	r.X, r.Z, r.Heading = x, z, math.Mod(h, 360)
	return true
}

// emote checks an Emote intent. It returns false, and changes nothing, if
// the name is unknown or the player sent one too recently.
func (r *Resident) emote(name string, now time.Time) bool {
	if r.isInside() || !emotes[name] || (!r.lastEmote.IsZero() && now.Sub(r.lastEmote) < minEmoteGap) {
		return false
	}
	r.lastEmote = now
	return true
}

// isInside reports whether the resident is in a house or a town building.
func (r *Resident) isInside() bool { return r.Inside != 0 || r.InBuilding != "" }

func finite(f float64) bool { return !math.IsNaN(f) && !math.IsInf(f, 0) }

func (n *Neighborhood) playerToProto(s *Session) *pb.Player {
	r := n.residents[s.Player.ID]
	out := &pb.Player{Id: s.Player.ID, Name: s.Player.Name}
	if home := n.homeOf(s.Player.ID); home != nil {
		out.HomePlotId = int32(home.ID)
	}
	if r != nil {
		out.X, out.Z, out.Heading = float32(r.X), float32(r.Z), float32(r.Heading)
		out.InsidePlotId = int32(r.Inside)
		out.InsideBuildingId = r.InBuilding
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
