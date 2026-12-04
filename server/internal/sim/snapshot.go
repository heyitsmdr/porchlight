package sim

import (
	"context"
	"time"
)

// Snapshot is a neighborhood's persistent state, copied out of the
// simulation so it can be saved without holding up the tick loop. Values
// that are derived from the clock, such as crop stages, are not stored.
type Snapshot struct {
	ID         string
	StreetName string

	// The plot grid size every plot in the neighborhood shares.
	PlotWidth, PlotHeight int

	Plots     []PlotSnapshot
	Residents []ResidentSnapshot
}

// ResidentSnapshot is where a resident's character was last.
type ResidentSnapshot struct {
	PlayerID      string
	X, Z, Heading float64
}

// PlotSnapshot is one plot's saved state.
type PlotSnapshot struct {
	ID, Number int
	OwnerID    string
	// OwnerName is filled in on load from the owner's account. It is not
	// saved with the neighborhood.
	OwnerName string
	Crops     []CropSnapshot
}

// CropSnapshot is one planted tile.
type CropSnapshot struct {
	X, Y      int
	Kind      string
	PlantedAt time.Time
	RipeAt    time.Time
}

// SaveFunc writes a snapshot to storage.
type SaveFunc func(ctx context.Context, s *Snapshot) error

func (n *Neighborhood) snapshot() *Snapshot {
	s := &Snapshot{
		ID:         n.id,
		StreetName: n.streetName,
		PlotWidth:  n.plotWidth,
		PlotHeight: n.plotHeight,
		Plots:      make([]PlotSnapshot, len(n.plots)),
	}
	for i, p := range n.plots {
		ps := PlotSnapshot{ID: p.ID, Number: p.Number, OwnerID: p.OwnerID, OwnerName: p.OwnerName}
		for _, t := range p.Tiles {
			if t.Crop != nil {
				ps.Crops = append(ps.Crops, CropSnapshot{
					X: t.X, Y: t.Y, Kind: t.Crop.Kind,
					PlantedAt: t.Crop.PlantedAt, RipeAt: t.Crop.RipeAt,
				})
			}
		}
		s.Plots[i] = ps
	}
	for _, r := range n.residents {
		s.Residents = append(s.Residents, ResidentSnapshot{PlayerID: r.PlayerID, X: r.X, Z: r.Z, Heading: r.Heading})
	}
	return s
}
