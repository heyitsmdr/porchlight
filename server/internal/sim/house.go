package sim

import (
	"errors"
	"math"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

// doorReach is how close to a house's door spot a player must be to walk in.
// The client sends EnterHouse as the character steps into the doorway, a
// little under a metre from the spot, so this leaves room for lag.
const doorReach = 2.0

var (
	// ErrNotYourHouse is returned when a player tries a house they may not enter.
	ErrNotYourHouse = errors.New("you can't go into that house")
	// ErrDoorOutOfReach is returned when a player tries to go in from away from the door.
	ErrDoorOutOfReach = errors.New("you need to be at the front door")
)

// mayEnter reports whether a player may go into the house on a plot: their
// own, for now. Houses shared by permission will be allowed here too.
func (n *Neighborhood) mayEnter(playerID string, p *Plot) bool {
	return p != nil && p.OwnerID != "" && p.OwnerID == playerID
}

// enterHouse takes the player's character in through a house's front door.
// Inside, it stands at the door spot, so storage and mail reach work as
// they do on the doorstep, and it can't move until it leaves.
func (n *Neighborhood) enterHouse(s *Session, plotID int32) error {
	r := n.residents[s.Player.ID]
	if r == nil {
		return nil
	}
	p := n.plot(plotID)
	if p == nil {
		return ErrNoSuchPlot
	}
	if !n.mayEnter(s.Player.ID, p) {
		return ErrNotYourHouse
	}
	if r.Inside == p.ID {
		n.broadcast(insideToProto(r)) // already in: answer again so the client settles
		return nil
	}
	if r.isInside() || !near(r, p.Door.X, p.Door.Z, doorReach) {
		return ErrDoorOutOfReach
	}
	r.Inside = p.ID
	r.X, r.Z = p.Door.X, p.Door.Z
	n.dirty = true
	n.broadcast(insideToProto(r))
	return nil
}

// leaveHouse puts the player's character back outside at the door spot of
// the house or town building it was in, facing heading. It can move again
// at once: its next move is measured from the door spot.
func (n *Neighborhood) leaveHouse(s *Session, heading float64, now time.Time) {
	r := n.residents[s.Player.ID]
	if r == nil || !r.isInside() {
		return
	}
	n.putOutside(r, heading, now)
	n.broadcastExcept(s, movedToProto(r))
	n.broadcast(insideToProto(r))
}

// putOutside moves a resident out of the house or building they are in,
// onto its door spot.
func (n *Neighborhood) putOutside(r *Resident, heading float64, now time.Time) {
	if b := n.building(r.InBuilding); b != nil {
		r.X, r.Z = b.Site.Door.X, b.Site.Door.Z
	} else if p := n.plot(int32(r.Inside)); p != nil {
		r.X, r.Z = p.Door.X, p.Door.Z
	}
	if !finite(heading) {
		heading = r.Heading
	}
	r.Heading = math.Mod(heading, 360)
	r.Inside, r.InBuilding = 0, ""
	r.allowance, r.allowanceSince = maxAllowance, now
	n.dirty = true
}

func insideToProto(r *Resident) *pb.ServerMessage {
	return &pb.ServerMessage{Msg: &pb.ServerMessage_PlayerInside{PlayerInside: &pb.PlayerInside{
		PlayerId: r.PlayerID, PlotId: int32(r.Inside), BuildingId: r.InBuilding,
	}}}
}
