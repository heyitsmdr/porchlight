package sim

import "math"

// The street layout, in world units where one unit is one garden tile.
// The street runs along x, centred on z = 0. Odd house numbers are on the
// north side (+z) and even ones on the south side (-z), facing each other
// in pairs: 1 across from 2, 3 across from 4, and so on.
//
// Each lot, from the street outward: front yard, house, a gap, the garden,
// then a strip at the back.
const (
	streetWidth = 4.0
	frontYard   = 2.0
	houseWidth  = 4.0
	houseDepth  = 3.0
	houseGap    = 1.5
	backStrip   = 1.0
	lotSidePad  = 2.0 // added to the garden width on each side
	boundsPad   = 2.0 // walkable margin beyond the lots
)

// Side is which side of the street a plot is on.
type Side int

const (
	North Side = iota + 1
	South
)

// Rect is an axis-aligned area on the ground. X and Z are its minimum corner.
type Rect struct {
	X, Z, Width, Depth float64
}

func (r Rect) maxX() float64 { return r.X + r.Width }
func (r Rect) maxZ() float64 { return r.Z + r.Depth }

// Clamp moves a point to the nearest point inside r.
func (r Rect) Clamp(x, z float64) (float64, float64) {
	return math.Min(math.Max(x, r.X), r.maxX()), math.Min(math.Max(z, r.Z), r.maxZ())
}

// Layout is where one plot's parts sit in the world.
type Layout struct {
	Side             Side
	Lot, House       Rect
	GardenX, GardenZ float64 // minimum corner of tile (0, 0)
	// Door is the spot on the front path where the owner appears.
	DoorX, DoorZ, DoorHeading float64
}

func (n *Neighborhood) lotWidth() float64 { return float64(n.plotWidth) + 2*lotSidePad }

func (n *Neighborhood) lotDepth() float64 {
	return frontYard + houseDepth + houseGap + float64(n.plotHeight) + backStrip
}

// slots is how many lots fit along each side of the street.
func (n *Neighborhood) slots() int { return (len(n.plots) + 1) / 2 }

// LayoutOf works out a plot's position from its house number.
func (n *Neighborhood) LayoutOf(p *Plot) Layout {
	slot := (p.Number - 1) / 2
	lw, ld := n.lotWidth(), n.lotDepth()
	cx := (float64(slot) - float64(n.slots()-1)/2) * lw
	edge := streetWidth / 2 // distance from the street's centre to its edge

	l := Layout{Side: North}
	if p.Number%2 == 0 {
		l.Side = South
	}
	// Work in "distance from the street" and mirror for the south side.
	place := func(from, depth float64) (z float64) {
		if l.Side == North {
			return edge + from
		}
		return -(edge + from + depth)
	}
	l.Lot = Rect{X: cx - lw/2, Z: place(0, ld), Width: lw, Depth: ld}
	l.House = Rect{X: cx - houseWidth/2, Z: place(frontYard, houseDepth), Width: houseWidth, Depth: houseDepth}
	l.GardenX = cx - float64(n.plotWidth)/2
	l.GardenZ = place(frontYard+houseDepth+houseGap, float64(n.plotHeight))

	l.DoorX = cx
	l.DoorZ = place(frontYard/2, 0)
	if l.Side == North {
		l.DoorHeading = 180 // facing the street, towards -z
	}
	return l
}

// Street is the street's area.
func (n *Neighborhood) Street() Rect {
	w := float64(n.slots()) * n.lotWidth()
	return Rect{X: -w / 2, Z: -streetWidth / 2, Width: w, Depth: streetWidth}
}

// Bounds is the area players can walk in: every lot plus a margin, and
// room for the produce stand past the east end of the street.
func (n *Neighborhood) Bounds() Rect {
	s := n.Street()
	d := streetWidth/2 + n.lotDepth() + boundsPad
	return Rect{X: s.X - boundsPad, Z: -d, Width: s.Width + 2*boundsPad + standArea, Depth: 2 * d}
}
