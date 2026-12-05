package sim

import "math"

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

// Bounds is the area players can walk in, from the map.
func (n *Neighborhood) Bounds() Rect {
	b := n.mapData.Bounds
	return Rect{X: b.X, Z: b.Z, Width: b.Width, Depth: b.Depth}
}
