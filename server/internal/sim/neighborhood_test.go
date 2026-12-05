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
	if tile, _ := ann.Tile(1, 1); tile.Crop == nil {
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

func TestRestoreDropsCropOutsideGarden(t *testing.T) {
	m := maps.OneStreet("Elm Street", 1, 2, 2)
	n, err := Restore(Config{Map: m, Log: quiet()}, &Snapshot{
		ID: "dev", Map: m.Name,
		Plots: []PlotSnapshot{{ID: 1, Street: 1, Number: 1, Crops: []CropSnapshot{{X: 5, Y: 0, Kind: "tomato"}, {X: 1, Y: 0, Kind: "tomato"}}}},
	})
	if err != nil {
		t.Fatal(err)
	}
	if tile, _ := n.plots[0].Tile(1, 0); tile.Crop == nil || !n.dirty {
		t.Fatal("want the crop inside kept and the neighborhood marked to save")
	}
}
