package sim

import (
	"context"
	"errors"
	"io"
	"log/slog"
	"strings"
	"sync"
	"testing"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/maps"
)

func quiet() *slog.Logger { return slog.New(slog.NewTextHandler(io.Discard, nil)) }

// TestSavesOnlyWhenChanged checks the periodic saver: one save for a new
// neighborhood, none while nothing changes, and a final save on stop only
// if something changed since the last one.
func TestSavesOnlyWhenChanged(t *testing.T) {
	var (
		mu    sync.Mutex
		saves []*Snapshot
	)
	n := NewNeighborhood(Config{
		Map:       maps.OneStreet("Elm Street", 2, 2, 2),
		Tick:      time.Hour,
		SaveEvery: 10 * time.Millisecond,
		Save: func(_ context.Context, s *Snapshot) error {
			mu.Lock()
			saves = append(saves, s)
			mu.Unlock()
			return nil
		},
		Log: quiet(),
	})
	ctx, cancel := context.WithCancel(context.Background())
	done := make(chan struct{})
	go func() { n.Run(ctx); close(done) }()

	time.Sleep(100 * time.Millisecond)
	cancel()
	<-done

	if len(saves) != 1 {
		t.Fatalf("got %d saves, want exactly 1 for the new neighborhood", len(saves))
	}
	if s := saves[0]; s.ID != "dev" || s.Map != "OneStreet" || s.Streets[1] != "Elm Street" ||
		len(s.Plots) != 2 || s.Plots[1].Number != 2 || s.Plots[1].Street != 1 {
		t.Fatalf("bad snapshot: %+v", s)
	}
}

// TestRestoreFollowsAddresses checks that saved plots find their place on
// the map by address: a plot moved in the scene keeps its owner and crops,
// a plot new to the map is added vacant, and saved street names win.
func TestRestoreFollowsAddresses(t *testing.T) {
	m := maps.OneStreet("Elm Street", 3, 2, 2)
	m.Plots[0], m.Plots[1] = m.Plots[1], m.Plots[0] // reorder the map
	m.Plots[1].Door.X += 50                         // and move house 1
	snap := &Snapshot{
		ID: "dev", Map: m.Name, Streets: map[int]string{1: "Oak Lane"},
		Plots: []PlotSnapshot{
			{ID: 1, Street: 1, Number: 1, OwnerID: "ann", Crops: []CropSnapshot{{X: 1, Y: 1, Kind: "tomato"}}},
			{ID: 2, Street: 1, Number: 2},
		},
	}
	n, err := Restore(Config{Map: m, Log: quiet()}, snap)
	if err != nil {
		t.Fatal(err)
	}
	ann := n.plots[0]
	if ann.ID != 1 || ann.Number != 1 || ann.OwnerID != "ann" || ann.Door.X != m.Plots[1].Door.X {
		t.Fatalf("house 1 didn't follow its address: %+v", ann)
	}
	// Saved before the grid: garden tile 1, 1 moves to the soil bed's cell 5+1, 7+1.
	if tile, _ := ann.Tile(6, 8); tile.Crop == nil || !tile.Box {
		t.Fatal("house 1 lost its crop")
	}
	if len(n.plots) != 3 || n.plots[2].Number != 3 || n.plots[2].OwnerID != "" {
		t.Fatalf("want house 3 added as plot 3, got %d plots", len(n.plots))
	}
	if got := n.address(ann); got != "1 Oak Lane" {
		t.Fatalf("address %q, want the saved street name", got)
	}
}

func TestRestoreRefusesMissingAddress(t *testing.T) {
	m := maps.OneStreet("Elm Street", 1, 2, 2)
	_, err := Restore(Config{Map: m, Log: quiet()}, &Snapshot{
		ID: "dev", Map: m.Name,
		Plots: []PlotSnapshot{{ID: 1, Street: 1, Number: 1}, {ID: 2, Street: 1, Number: 2, OwnerID: "bo"}},
	})
	if err == nil || !strings.Contains(err.Error(), "house 2") {
		t.Fatalf("want an error naming house 2, got %v", err)
	}
}

func TestHouseSizes(t *testing.T) {
	m := maps.OneStreet("Elm Street", 2, 2, 2) // plots allow houses up to M
	n, err := Restore(Config{Map: m, Log: quiet()}, &Snapshot{
		ID: "dev", Map: m.Name,
		Plots: []PlotSnapshot{{ID: 1, Street: 1, Number: 1, HouseSize: maps.HouseM}},
	})
	if err != nil {
		t.Fatal(err)
	}
	if got := n.plots[0].HouseSize; got != maps.HouseM {
		t.Fatalf("house 1 restored as size %s, want M", got)
	}
	if got := n.plots[1].HouseSize; got != maps.HouseS {
		t.Fatalf("new plot has a size %s house, want S", got)
	}
	if err := n.setHouseSize(n.plots[1], maps.HouseL); !errors.Is(err, ErrHouseTooBig) {
		t.Fatalf("want ErrHouseTooBig for an L house on an M plot, got %v", err)
	}
	// An M house covers cells 3-8 across; a box at cell 3, 2 is in its way.
	if _, err := n.plots[1].PlaceBox(3, 2); err != nil {
		t.Fatal(err)
	}
	if err := n.setHouseSize(n.plots[1], maps.HouseM); !errors.Is(err, ErrHouseBlocked) {
		t.Fatalf("want ErrHouseBlocked with a box where the house would go, got %v", err)
	}
	if _, err := n.plots[1].RemoveBox(3, 2); err != nil {
		t.Fatal(err)
	}
	if err := n.setHouseSize(n.plots[1], maps.HouseM); err != nil || n.plots[1].HouseSize != maps.HouseM {
		t.Fatalf("an M house should fit an M plot: %v", err)
	}
	if p := n.plotToProto(n.plots[1], time.Now()); p.HouseSize != "M" || p.MaxHouseSize != "M" {
		t.Fatalf("proto sizes %q up to %q", p.HouseSize, p.MaxHouseSize)
	}
}

func TestRestoreRefusesHouseTooBig(t *testing.T) {
	m := maps.OneStreet("Elm Street", 1, 2, 2)
	_, err := Restore(Config{Map: m, Log: quiet()}, &Snapshot{
		ID: "dev", Map: m.Name,
		Plots: []PlotSnapshot{{ID: 1, Street: 1, Number: 1, HouseSize: maps.HouseXL}},
	})
	if err == nil || !strings.Contains(err.Error(), "size XL") {
		t.Fatalf("want an error for an XL house on an M plot, got %v", err)
	}
}

func TestRestoreRefusesOtherMap(t *testing.T) {
	m := maps.OneStreet("Elm Street", 1, 2, 2)
	if _, err := Restore(Config{Map: m, Log: quiet()}, &Snapshot{ID: "dev", Map: "Elsewhere"}); err == nil {
		t.Fatal("want an error for a snapshot of another map")
	}
}

func TestRestoreDropsCropOutsideOldGarden(t *testing.T) {
	m := maps.OneStreet("Elm Street", 1, 2, 2)
	n, err := Restore(Config{Map: m, Log: quiet()}, &Snapshot{
		ID: "dev", Map: m.Name,
		Plots: []PlotSnapshot{{ID: 1, Street: 1, Number: 1, Crops: []CropSnapshot{{X: 5, Y: 0, Kind: "tomato"}, {X: 1, Y: 0, Kind: "tomato"}}}},
	})
	if err != nil {
		t.Fatal(err)
	}
	if tile, _ := n.plots[0].Tile(6, 7); tile.Crop == nil || !n.dirty {
		t.Fatal("want the crop inside kept and the neighborhood marked to save")
	}
	crops := 0
	for _, tile := range n.plots[0].Tiles {
		if tile.Crop != nil {
			crops++
		}
	}
	if crops != 1 {
		t.Fatalf("want the crop outside the old garden dropped, have %d crops", crops)
	}
}

func TestNewPlotsStartWithGardenBox(t *testing.T) {
	m := maps.OneStreet("Elm Street", 1, 8, 6)
	n := NewNeighborhood(Config{ID: "dev", Map: m, Log: quiet()})
	p := n.plots[0]
	soil := 0
	for _, tile := range p.Tiles {
		if tile.Box {
			soil++
			if !m.Plots[0].Soil.Contains(tile.X, tile.Y) {
				t.Fatalf("a box at %d, %d is outside the starting bed", tile.X, tile.Y)
			}
		}
	}
	if soil != 48 || p.Width != 12 || p.Height != 14 {
		t.Fatalf("want an 8 x 6 bed on a 12 x 14 grid, got %d box cells on %d x %d", soil, p.Width, p.Height)
	}
}

func TestNewPlotsCanStartBare(t *testing.T) {
	m := maps.OneStreet("Elm Street", 1, 0, 0)
	n := NewNeighborhood(Config{ID: "dev", Map: m, Log: quiet()})
	for _, tile := range n.plots[0].Tiles {
		if tile.Box {
			t.Fatalf("a plot with no starting bed has a box at %d, %d", tile.X, tile.Y)
		}
	}
}

func TestRestoreResetsVacantPlotsToTheMap(t *testing.T) {
	m := maps.OneStreet("Elm Street", 2, 2, 2)
	bed, _ := gardenOnGrid(m.Plots[0].Soil, nil)
	for i := range m.Plots {
		m.Plots[i].Soil = maps.Cells{} // the map's starting bed was taken away
	}
	n, err := Restore(Config{Map: m, Log: quiet()}, &Snapshot{
		ID: "dev", Map: m.Name,
		Plots: []PlotSnapshot{
			{ID: 1, Street: 1, Number: 1, Grid: true, OwnerID: "ann", OwnerName: "Ann", Boxes: bed},
			{ID: 2, Street: 1, Number: 2, Grid: true, Boxes: bed},
		},
	})
	if err != nil {
		t.Fatal(err)
	}
	count := func(p *Plot) (boxes int) {
		for _, tile := range p.Tiles {
			if tile.Box {
				boxes++
			}
		}
		return
	}
	if got := count(n.plots[0]); got != len(bed) {
		t.Errorf("Ann's boxes should stay: have %d, want %d", got, len(bed))
	}
	if got := count(n.plots[1]); got != 0 {
		t.Errorf("the vacant plot should start bare, as the map now says: has %d boxes", got)
	}
	if !n.dirty {
		t.Error("resetting a vacant plot should mark the neighborhood to save")
	}
}

func TestRestoreGridPlot(t *testing.T) {
	m := maps.OneStreet("Elm Street", 1, 2, 2)
	n, err := Restore(Config{Map: m, Log: quiet()}, &Snapshot{
		ID: "dev", Map: m.Name,
		Plots: []PlotSnapshot{{ID: 1, Street: 1, Number: 1, Grid: true, OwnerID: "ann", OwnerName: "Ann",
			Boxes: []Cell{{0, 3}, {11, 0}, {5, 3}, {5, 1}}, // beside the house, a front corner, under the house, on the walk
			Crops: []CropSnapshot{{X: 0, Y: 3, Kind: "tomato"}, {X: 5, Y: 3, Kind: "tomato"}},
		}},
	})
	if err != nil {
		t.Fatal(err)
	}
	p := n.plots[0]
	for _, c := range []Cell{{0, 3}, {11, 0}} {
		if tile, _ := p.Tile(c.X, c.Y); !tile.Box {
			t.Errorf("lost the box at %v", c)
		}
	}
	for _, c := range []Cell{{5, 3}, {5, 1}, {5, 7}} {
		if tile, _ := p.Tile(c.X, c.Y); tile.Box || tile.Crop != nil {
			t.Errorf("want no box at %v (under the house, on the walk, or the starting bed of an already-saved plot)", c)
		}
	}
	if tile, _ := p.Tile(0, 3); tile.Crop == nil {
		t.Error("lost the crop beside the house")
	}
	if !n.dirty {
		t.Error("dropping a box should mark the neighborhood to save")
	}
}
