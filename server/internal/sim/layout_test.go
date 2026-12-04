package sim

import "testing"

func inside(outer, inner Rect) bool {
	return inner.X >= outer.X && inner.Z >= outer.Z && inner.maxX() <= outer.maxX() && inner.maxZ() <= outer.maxZ()
}

func overlap(a, b Rect) bool {
	return a.X < b.maxX() && b.X < a.maxX() && a.Z < b.maxZ() && b.Z < a.maxZ()
}

func TestLayoutFitsTogether(t *testing.T) {
	n := NewNeighborhood(Config{PlotCount: 7, PlotWidth: 8, PlotHeight: 6})
	street, bounds := n.Street(), n.Bounds()
	var lots []Rect
	for _, p := range n.plots {
		l := n.LayoutOf(p)
		garden := Rect{X: l.GardenX, Z: l.GardenZ, Width: float64(p.Width), Depth: float64(p.Height)}
		if want := map[bool]Side{true: North, false: South}[p.Number%2 == 1]; l.Side != want {
			t.Errorf("house %d on side %v, want %v", p.Number, l.Side, want)
		}
		if !inside(l.Lot, l.House) || !inside(l.Lot, garden) {
			t.Errorf("house %d: house or garden spills out of its lot: %+v", p.Number, l)
		}
		if overlap(l.House, garden) || overlap(l.Lot, street) {
			t.Errorf("house %d: parts overlap: %+v", p.Number, l)
		}
		if !inside(bounds, l.Lot) {
			t.Errorf("house %d: lot outside the walkable bounds", p.Number)
		}
		if x, z := bounds.Clamp(l.DoorX, l.DoorZ); x != l.DoorX || z != l.DoorZ || overlap(Rect{X: l.DoorX, Z: l.DoorZ}, l.House) {
			t.Errorf("house %d: door spot %v,%v is out of bounds or inside the house", p.Number, l.DoorX, l.DoorZ)
		}
		for _, o := range lots {
			if overlap(o, l.Lot) {
				t.Errorf("house %d's lot overlaps another", p.Number)
			}
		}
		lots = append(lots, l.Lot)
	}
	// 1 and 2 face each other across the street.
	if a, b := n.LayoutOf(n.plots[0]), n.LayoutOf(n.plots[1]); a.DoorX != b.DoorX {
		t.Errorf("houses 1 and 2 should face each other: %v vs %v", a.DoorX, b.DoorX)
	}
}
