package sim

import (
	"context"
	"io"
	"log/slog"
	"sync"
	"testing"
	"time"
)

// TestSavesOnlyWhenChanged checks the periodic saver: one save for a new
// neighborhood, none while nothing changes, and a final save on stop only
// if something changed since the last one.
func TestSavesOnlyWhenChanged(t *testing.T) {
	var (
		mu    sync.Mutex
		saves []*Snapshot
	)
	n := NewNeighborhood(Config{
		PlotCount: 2, PlotWidth: 2, PlotHeight: 2,
		Tick:      time.Hour,
		SaveEvery: 10 * time.Millisecond,
		Save: func(_ context.Context, s *Snapshot) error {
			mu.Lock()
			saves = append(saves, s)
			mu.Unlock()
			return nil
		},
		Log: slog.New(slog.NewTextHandler(io.Discard, nil)),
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
	if s := saves[0]; s.ID != "dev" || s.StreetName != "Elm Street" || len(s.Plots) != 2 || s.Plots[1].Number != 2 {
		t.Fatalf("bad snapshot: %+v", s)
	}
}

func TestRestoreRejectsCropOutsidePlot(t *testing.T) {
	_, err := Restore(Config{}, &Snapshot{
		PlotWidth: 2, PlotHeight: 2,
		Plots: []PlotSnapshot{{ID: 1, Number: 1, Crops: []CropSnapshot{{X: 5, Y: 0, Kind: "tomato"}}}},
	})
	if err == nil {
		t.Fatal("want an error for a crop outside the plot")
	}
}
