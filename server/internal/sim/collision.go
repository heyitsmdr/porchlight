package sim

import (
	"math"

	"github.com/heyitsmdr/porchlight/server/internal/maps"
	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

// CharacterRadius is how far a character's centre keeps from anything
// solid, in metres. The client gets it in Welcome.
const CharacterRadius = 0.3

// Collision tuning.
const (
	// pathSlack is how far a move's straight line may cut into an obstacle
	// before the move is refused. The client slides around corners between
	// its moves, so the line between two of them clips the corner a little.
	pathSlack = 0.12
	pathStep  = 0.1 // metres between the points checked along a move
	// The mailbox model's box, from its spot: art/blender/models/mailbox.py.
	mailboxForward   = 0.06
	mailboxHalfWidth = 0.22
	mailboxHalfDepth = 0.32
)

// Obstacle is a solid shape on the ground: a circle when Radius is set,
// otherwise a box HalfWidth across and HalfDepth along its Heading
// (degrees clockwise from +Z).
type Obstacle = maps.Obstacle

// obstacles is everything characters can't walk through: the map's props,
// the town's buildings, and each plot's house and mailbox. It is worked out again after a plot
// is added or a house changes size, which clear n.solids.
func (n *Neighborhood) obstacles() []Obstacle {
	if n.solids != nil {
		return n.solids
	}
	out := append([]Obstacle{}, n.mapData.Obstacles...)
	for _, p := range n.plots {
		out = append(out, houseObstacle(p), mailboxObstacle(p))
	}
	for _, b := range n.buildings {
		out = append(out, buildingObstacle(b))
	}
	n.solids = out
	return out
}

// houseObstacle is the house's footprint. The plot's door spot is halfway
// down the front yard, in front of the middle of the front wall, and the
// house runs back from that wall.
func houseObstacle(p *Plot) Obstacle {
	fx, fz := forward(p.Door.Heading)
	f := p.HouseSize.Footprint()
	back := float64(p.Site.FrontYard)/2 + float64(f.Depth)/2
	return Obstacle{
		X: p.Door.X - fx*back, Z: p.Door.Z - fz*back,
		HalfWidth: float64(f.Width) / 2, HalfDepth: float64(f.Depth) / 2, Heading: p.Door.Heading,
	}
}

// mailboxObstacle is the mailbox's box, which faces the street like the house.
func mailboxObstacle(p *Plot) Obstacle {
	m := p.Site.Mailbox
	fx, fz := forward(m.Heading)
	return Obstacle{
		X: m.X + fx*mailboxForward, Z: m.Z + fz*mailboxForward,
		HalfWidth: mailboxHalfWidth, HalfDepth: mailboxHalfDepth, Heading: m.Heading,
	}
}

// forward is the unit vector a heading points along.
func forward(heading float64) (x, z float64) {
	h := heading * math.Pi / 180
	return math.Sin(h), math.Cos(h)
}

// push works out how far a character of radius r standing at x, z
// overlaps o, and the nearest point where it doesn't. A depth of zero or
// less means it is clear, and the point is unchanged.
func push(o Obstacle, x, z, r float64) (nx, nz, depth float64) {
	dx, dz := x-o.X, z-o.Z
	if o.Radius > 0 {
		d := math.Hypot(dx, dz)
		need := o.Radius + r
		if d >= need {
			return x, z, need - d
		}
		if d < 1e-9 {
			dx, dz, d = 1, 0, 1
		}
		return o.X + dx/d*need, o.Z + dz/d*need, need - d
	}
	// In the box's own axes: lx across it, lz along its heading.
	fx, fz := forward(o.Heading)
	rx, rz := fz, -fx
	lx, lz := dx*rx+dz*rz, dx*fx+dz*fz
	qx, qz := clamp(lx, o.HalfWidth), clamp(lz, o.HalfDepth)
	ex, ez := lx-qx, lz-qz
	var nlx, nlz float64
	if d := math.Hypot(ex, ez); d > 0 {
		if d >= r {
			return x, z, r - d
		}
		nlx, nlz, depth = qx+ex/d*r, qz+ez/d*r, r-d
	} else {
		// Inside: out through the nearest side.
		px, pz := o.HalfWidth-math.Abs(lx), o.HalfDepth-math.Abs(lz)
		if px < pz {
			nlx, nlz, depth = sign(lx)*(o.HalfWidth+r), lz, px+r
		} else {
			nlx, nlz, depth = lx, sign(lz)*(o.HalfDepth+r), pz+r
		}
	}
	return o.X + nlx*rx + nlz*fx, o.Z + nlx*rz + nlz*fz, depth
}

// collide moves a character at x, z out of every obstacle, so walking
// into one slides along it. A few passes settle a point wedged between two.
func collide(obstacles []Obstacle, x, z float64) (float64, float64) {
	for pass := 0; pass < 4; pass++ {
		moved := false
		for _, o := range obstacles {
			if nx, nz, d := push(o, x, z, CharacterRadius); d > 1e-6 {
				x, z, moved = nx, nz, true
			}
		}
		if !moved {
			break
		}
	}
	return x, z
}

// Collide is collide for other programs that walk characters (the dev bot):
// it moves a point out of the obstacles a Welcome lists.
func Collide(obstacles []*pb.Obstacle, x, z float64) (float64, float64) {
	obs := make([]Obstacle, len(obstacles))
	for i, o := range obstacles {
		obs[i] = Obstacle{X: float64(o.X), Z: float64(o.Z), Radius: float64(o.Radius),
			HalfWidth: float64(o.HalfWidth), HalfDepth: float64(o.HalfDepth), Heading: float64(o.Heading)}
	}
	return collide(obs, x, z)
}

// blocked reports whether the straight walk from one point to another
// passes through an obstacle. Obstacles the walk starts inside are left
// out, so a character a house grew over can still walk out.
func blocked(obstacles []Obstacle, fromX, fromZ, toX, toZ float64) bool {
	steps := int(math.Ceil(math.Hypot(toX-fromX, toZ-fromZ) / pathStep))
	for _, o := range obstacles {
		if _, _, d := push(o, fromX, fromZ, CharacterRadius); d > pathSlack {
			continue
		}
		for i := 1; i < steps; i++ {
			t := float64(i) / float64(steps)
			if _, _, d := push(o, fromX+(toX-fromX)*t, fromZ+(toZ-fromZ)*t, CharacterRadius); d > pathSlack {
				return true
			}
		}
	}
	return false
}

func clamp(v, half float64) float64 { return math.Max(-half, math.Min(half, v)) }

func sign(v float64) float64 {
	if v < 0 {
		return -1
	}
	return 1
}

func obstaclesToProto(obstacles []Obstacle) []*pb.Obstacle {
	out := make([]*pb.Obstacle, len(obstacles))
	for i, o := range obstacles {
		out[i] = &pb.Obstacle{
			X: float32(o.X), Z: float32(o.Z), Radius: float32(o.Radius),
			HalfWidth: float32(o.HalfWidth), HalfDepth: float32(o.HalfDepth), Heading: float32(o.Heading),
		}
	}
	return out
}
