package sim

import (
	"context"
	"fmt"
	"sort"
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

	// Holdings of everyone who lives here. Treasury is the town's coins.
	Treasury   int64
	Wallets    []Wallet
	Containers []Container
	Items      []Item
	// Journal holds entries that may not have been saved yet, oldest
	// first. They are appended to storage; saving one twice is harmless.
	Journal []JournalEntry

	// The last item and journal IDs handed out.
	LastObjectID, LastJournalID int64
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

	s.Treasury, s.LastObjectID, s.LastJournalID = n.treasury, n.nextObjectID, n.nextJournalID
	for _, w := range n.wallets {
		s.Wallets = append(s.Wallets, *w)
	}
	sort.Slice(s.Wallets, func(i, j int) bool { return s.Wallets[i].PlayerID < s.Wallets[j].PlayerID })
	for _, inv := range n.inventories {
		for _, c := range inv.Containers {
			s.Containers = append(s.Containers, *c)
		}
		for _, it := range inv.Items {
			s.Items = append(s.Items, *it)
		}
	}
	sort.Slice(s.Containers, func(i, j int) bool { return s.Containers[i].ID < s.Containers[j].ID })
	sort.Slice(s.Items, func(i, j int) bool { return s.Items[i].ID < s.Items[j].ID })

	saved := n.savedJournalID.Load()
	keep := n.unsaved[:0]
	for _, e := range n.unsaved {
		if e.ID > saved {
			keep = append(keep, e)
		}
	}
	n.unsaved = keep
	s.Journal = append([]JournalEntry(nil), n.unsaved...)
	return s
}

// restoreHoldings loads wallets and inventories from a snapshot, for
// players who still live here.
func (n *Neighborhood) restoreHoldings(s *Snapshot) error {
	n.treasury, n.nextObjectID, n.nextJournalID = s.Treasury, s.LastObjectID, s.LastJournalID
	for _, w := range s.Wallets {
		if n.homeOf(w.PlayerID) == nil {
			continue
		}
		w := w
		n.wallets[w.PlayerID] = &w
		n.inventories[w.PlayerID] = newInventory(w.PlayerID, n.newObjectID)
	}
	for _, c := range s.Containers {
		inv := n.inventories[c.OwnerID]
		if inv == nil {
			continue
		}
		c := c
		inv.Containers = append(inv.Containers, &c)
	}
	for _, inv := range n.inventories {
		sort.Slice(inv.Containers, func(i, j int) bool { return inv.Containers[i].ID < inv.Containers[j].ID })
		if inv.OfKind(Backpack) == nil || inv.OfKind(HouseStorage) == nil {
			return fmt.Errorf("player %s is missing a backpack or house storage", inv.OwnerID)
		}
	}
	owner := map[int64]*Inventory{}
	for _, inv := range n.inventories {
		for _, c := range inv.Containers {
			owner[c.ID] = inv
		}
	}
	for _, it := range s.Items {
		inv := owner[it.ContainerID]
		if inv == nil {
			continue // its owner moved away
		}
		if _, ok := itemType(it.TypeID); !ok {
			return fmt.Errorf("item %d has unknown type %q", it.ID, it.TypeID)
		}
		it := it
		inv.Items[it.ID] = &it
	}
	return nil
}
