package store

import (
	"context"
	"errors"
	"path/filepath"
	"testing"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/sim"
)

func openTest(t *testing.T) (*Store, string) {
	t.Helper()
	path := filepath.Join(t.TempDir(), "test.db")
	s, err := Open(context.Background(), path)
	if err != nil {
		t.Fatalf("open: %v", err)
	}
	t.Cleanup(func() { s.Close() })
	return s, path
}

func TestDevSignIn(t *testing.T) {
	ctx := context.Background()
	s, _ := openTest(t)

	a, err := s.DevSignIn(ctx, "token-a", "Alice")
	if err != nil || a.ID == "" || a.Name != "Alice" {
		t.Fatalf("first sign-in: %v, %v", a, err)
	}
	again, err := s.DevSignIn(ctx, "token-a", "Ali")
	if err != nil || again.ID != a.ID || again.Name != "Ali" {
		t.Fatalf("same token should reach the same account with the new name: %v, %v", again, err)
	}
	b, err := s.DevSignIn(ctx, "token-b", "Bob")
	if err != nil || b.ID == a.ID {
		t.Fatalf("a different token should get a new account: %v, %v", b, err)
	}
}

func TestNeighborhoodRoundTrip(t *testing.T) {
	ctx := context.Background()
	s, path := openTest(t)

	if _, err := s.LoadNeighborhood(ctx, "dev"); !errors.Is(err, ErrNotFound) {
		t.Fatalf("load before save: got %v, want ErrNotFound", err)
	}

	alice, _ := s.DevSignIn(ctx, "token-a", "Alice")
	planted := time.UnixMilli(1_800_000_000_000)
	snap := &sim.Snapshot{
		ID: "dev", StreetName: "Elm Street", PlotWidth: 4, PlotHeight: 3,
		Plots: []sim.PlotSnapshot{
			{ID: 1, Number: 1, OwnerID: alice.ID, Crops: []sim.CropSnapshot{
				{X: 2, Y: 1, Kind: "tomato", PlantedAt: planted, RipeAt: planted.Add(time.Minute)},
			}},
			{ID: 2, Number: 2},
		},
		Residents: []sim.ResidentSnapshot{{PlayerID: alice.ID, X: 1.5, Z: -2.25, Heading: 90}},
	}
	if err := s.SaveNeighborhood(ctx, snap); err != nil {
		t.Fatalf("save: %v", err)
	}
	// Saving again replaces rather than duplicates.
	if err := s.SaveNeighborhood(ctx, snap); err != nil {
		t.Fatalf("second save: %v", err)
	}
	s.Close()

	// Reopen to make sure it's on disk, and that migrations don't rerun.
	s, err := Open(ctx, path)
	if err != nil {
		t.Fatalf("reopen: %v", err)
	}
	defer s.Close()
	got, err := s.LoadNeighborhood(ctx, "dev")
	if err != nil {
		t.Fatalf("load: %v", err)
	}
	if got.StreetName != "Elm Street" || got.PlotWidth != 4 || len(got.Plots) != 2 {
		t.Fatalf("bad neighborhood: %+v", got)
	}
	p := got.Plots[0]
	if p.OwnerID != alice.ID || p.OwnerName != "Alice" || len(p.Crops) != 1 {
		t.Fatalf("bad plot: %+v", p)
	}
	if c := p.Crops[0]; c.X != 2 || c.Y != 1 || !c.PlantedAt.Equal(planted) || !c.RipeAt.Equal(planted.Add(time.Minute)) {
		t.Fatalf("bad crop: %+v", c)
	}
	if len(got.Residents) != 1 || got.Residents[0] != snap.Residents[0] {
		t.Fatalf("bad residents: %+v", got.Residents)
	}
	if got.Plots[1].OwnerID != "" || len(got.Plots[1].Crops) != 0 {
		t.Fatalf("vacant plot came back changed: %+v", got.Plots[1])
	}
}
