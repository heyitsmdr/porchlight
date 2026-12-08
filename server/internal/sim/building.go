package sim

import (
	"errors"

	"github.com/heyitsmdr/porchlight/server/internal/maps"
	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

// Building is a town building that anyone can walk into, such as the post
// office. The map places it; the server names it and decides what happens
// inside.
type Building struct {
	ID   string
	Name string
	Site maps.Building
}

const postOfficeID = "post-office"

// ErrNoSuchBuilding is returned for a building the neighborhood doesn't have.
var ErrNoSuchBuilding = errors.New("there is no such building")

// placeBuildings opens the buildings the map places.
func (n *Neighborhood) placeBuildings() {
	n.buildings = nil
	for _, mb := range n.mapData.Buildings {
		switch mb.ID {
		case postOfficeID:
			n.buildings = append(n.buildings, &Building{ID: mb.ID, Name: n.townName() + " Post Office", Site: mb})
		default:
			n.log.Warn("the map places a building the server doesn't know", "map", n.mapData.Name, "building", mb.ID)
		}
	}
	n.solids = nil
}

func (n *Neighborhood) building(id string) *Building {
	for _, b := range n.buildings {
		if b.ID == id {
			return b
		}
	}
	return nil
}

// enterBuilding takes the player's character in through a town building's
// door. Anyone may go in. Inside, it stands at the door spot and can't
// move until it leaves, as in a house.
func (n *Neighborhood) enterBuilding(s *Session, id string) error {
	r := n.residents[s.Player.ID]
	if r == nil {
		return nil
	}
	b := n.building(id)
	if b == nil {
		return ErrNoSuchBuilding
	}
	if r.InBuilding == b.ID {
		n.broadcast(insideToProto(r)) // already in: answer again so the client settles
		return nil
	}
	if r.isInside() || !near(r, b.Site.Door.X, b.Site.Door.Z, doorReach) {
		return ErrDoorOutOfReach
	}
	r.InBuilding = b.ID
	r.X, r.Z = b.Site.Door.X, b.Site.Door.Z
	n.dirty = true
	n.broadcast(insideToProto(r))
	return nil
}

// buildingObstacle is the building's footprint, back from its front wall.
func buildingObstacle(b *Building) Obstacle {
	f := b.Site.Front
	fx, fz := forward(f.Heading)
	return Obstacle{
		X: f.X - fx*b.Site.Depth/2, Z: f.Z - fz*b.Site.Depth/2,
		HalfWidth: b.Site.Width / 2, HalfDepth: b.Site.Depth / 2, Heading: f.Heading,
	}
}

func buildingToProto(b *Building) *pb.Building {
	return &pb.Building{
		Id: b.ID, Name: b.Name,
		DoorX: float32(b.Site.Door.X), DoorZ: float32(b.Site.Door.Z), Heading: float32(b.Site.Front.Heading),
	}
}
