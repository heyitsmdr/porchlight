package store

import (
	"context"
	"errors"
	"path/filepath"
	"testing"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/maps"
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

func TestSteamSignIn(t *testing.T) {
	ctx := context.Background()
	s, _ := openTest(t)

	a, err := s.SteamSignIn(ctx, "76561197960287930", "Alice")
	if err != nil || a.ID == "" || a.Name != "Alice" {
		t.Fatalf("first sign-in: %v, %v", a, err)
	}
	again, err := s.SteamSignIn(ctx, "76561197960287930", "Alice B")
	if err != nil || again.ID != a.ID || again.Name != "Alice B" {
		t.Fatalf("same Steam ID should reach the same account with the new name: %v, %v", again, err)
	}
	b, err := s.SteamSignIn(ctx, "76561197960287931", "Bob")
	if err != nil || b.ID == a.ID {
		t.Fatalf("a different Steam ID should get a new account: %v, %v", b, err)
	}
	dev, err := s.DevSignIn(ctx, "76561197960287930", "Mallory")
	if err != nil || dev.ID == a.ID {
		t.Fatalf("a dev token equal to a Steam ID must not reach the Steam account: %v, %v", dev, err)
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
		ID: "dev", Map: "ElmStreet", Streets: map[int]string{1: "Elm Street", 2: "Oak Lane"},
		Plots: []sim.PlotSnapshot{
			{ID: 1, Street: 1, Number: 1, OwnerID: alice.ID, Grid: true, Boxes: []sim.Cell{{X: 2, Y: 1}, {X: 0, Y: 5}}, Crops: []sim.CropSnapshot{
				{X: 2, Y: 1, Kind: "tomato", PlantedAt: planted, RipeAt: planted.Add(time.Minute)},
			}},
			{ID: 2, Street: 2, Number: 4, HouseSize: maps.HouseL},
		},
		Residents: []sim.ResidentSnapshot{{PlayerID: alice.ID, X: 1.5, Z: -2.25, Heading: 90, Inside: 1, InBuilding: "post-office"}},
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
	if got.Map != "ElmStreet" || got.Streets[2] != "Oak Lane" || len(got.Streets) != 2 || len(got.Plots) != 2 ||
		got.Plots[1].Street != 2 || got.Plots[1].Number != 4 ||
		got.Plots[1].HouseSize != maps.HouseL || got.Plots[0].HouseSize != maps.HouseS {
		t.Fatalf("bad neighborhood: %+v", got)
	}
	p := got.Plots[0]
	if p.OwnerID != alice.ID || p.OwnerName != "Alice" || len(p.Crops) != 1 {
		t.Fatalf("bad plot: %+v", p)
	}
	// Garden boxes come back row by row; a plot saved without the grid stays marked so.
	if !p.Grid || len(p.Boxes) != 2 || p.Boxes[0] != (sim.Cell{X: 2, Y: 1}) || p.Boxes[1] != (sim.Cell{X: 0, Y: 5}) || got.Plots[1].Grid {
		t.Fatalf("bad boxes: %+v, plot 2 grid %v", p.Boxes, got.Plots[1].Grid)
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

func TestHoldingsAndJournal(t *testing.T) {
	ctx := context.Background()
	s, _ := openTest(t)
	alice, _ := s.DevSignIn(ctx, "token-a", "Alice")
	bob, _ := s.DevSignIn(ctx, "token-b", "Bob")
	at := time.UnixMilli(1_800_000_000_000)

	entry := func(id, amount, balance int64) sim.JournalEntry {
		return sim.JournalEntry{ID: id, PlayerID: alice.ID, Time: at.Add(time.Duration(id) * time.Second),
			Kind: sim.EntrySale, Amount: amount, Balance: balance, Description: "Sold", Counterparty: "Stand",
			TypeID: "tomato", Quantity: 1, UnitPrice: amount}
	}
	snap := &sim.Snapshot{
		ID: "dev", Map: "ElmStreet", Streets: map[int]string{1: "Elm Street"},
		Plots:    []sim.PlotSnapshot{{ID: 1, Number: 1, OwnerID: alice.ID}, {ID: 2, Number: 2}},
		Treasury: 40,
		Wallets:  []sim.Wallet{{PlayerID: alice.ID, Balance: 15, RentOwed: 3, NextRentAt: at}},
		Containers: []sim.Container{
			{ID: 1, OwnerID: alice.ID, Kind: sim.Backpack},
			{ID: 2, OwnerID: alice.ID, Kind: sim.HouseStorage},
		},
		Items:         []sim.Item{{ID: 3, TypeID: "tomato", Quantity: 7, ContainerID: 2}},
		Journal:       []sim.JournalEntry{entry(1, 5, 5), entry(2, 5, 10)},
		LastObjectID:  3,
		LastJournalID: 2,
	}
	if err := s.SaveNeighborhood(ctx, snap); err != nil {
		t.Fatalf("save: %v", err)
	}
	// The next save resends entry 2 (not yet confirmed) and adds 3, and
	// the item moved to the backpack.
	snap.Journal = []sim.JournalEntry{entry(2, 5, 10), entry(3, 5, 15)}
	snap.Items[0].ContainerID = 1
	if err := s.SaveNeighborhood(ctx, snap); err != nil {
		t.Fatalf("second save: %v", err)
	}

	got, err := s.LoadNeighborhood(ctx, "dev")
	if err != nil {
		t.Fatalf("load: %v", err)
	}
	if got.Treasury != 40 || len(got.Wallets) != 1 || got.Wallets[0].Balance != 15 || got.Wallets[0].RentOwed != 3 ||
		!got.Wallets[0].NextRentAt.Equal(at) {
		t.Fatalf("bad wallets: treasury %d, %+v", got.Treasury, got.Wallets)
	}
	if len(got.Containers) != 2 || got.Containers[1].Kind != sim.HouseStorage {
		t.Fatalf("bad containers: %+v", got.Containers)
	}
	if len(got.Items) != 1 || got.Items[0] != (sim.Item{ID: 3, TypeID: "tomato", Quantity: 7, ContainerID: 1}) {
		t.Fatalf("bad items: %+v", got.Items)
	}
	if got.LastObjectID != 3 || got.LastJournalID != 3 {
		t.Fatalf("last IDs %d, %d; want 3, 3", got.LastObjectID, got.LastJournalID)
	}

	page, err := s.Journal(ctx, alice.ID, 0, 2)
	if err != nil || len(page) != 2 || page[0].ID != 3 || page[1].ID != 2 {
		t.Fatalf("first page: %+v, %v", page, err)
	}
	if e := page[0]; e.Kind != sim.EntrySale || e.Balance != 15 || !e.Time.Equal(at.Add(3*time.Second)) || e.TypeID != "tomato" {
		t.Fatalf("bad entry: %+v", e)
	}
	page, err = s.Journal(ctx, alice.ID, 2, 10)
	if err != nil || len(page) != 1 || page[0].ID != 1 {
		t.Fatalf("second page: %+v, %v", page, err)
	}
	if page, _ := s.Journal(ctx, bob.ID, 0, 10); len(page) != 0 {
		t.Fatalf("Bob has no entries, got %+v", page)
	}
}

func TestMailRoundTrip(t *testing.T) {
	ctx := context.Background()
	s, _ := openTest(t)
	alice, _ := s.DevSignIn(ctx, "token-a", "Alice")
	bob, _ := s.DevSignIn(ctx, "token-b", "Bob")
	at := time.UnixMilli(1_800_000_000_000)

	snap := &sim.Snapshot{
		ID: "dev", Map: "ElmStreet", Streets: map[int]string{1: "Elm Street"},
		Plots: []sim.PlotSnapshot{{ID: 1, Number: 1, OwnerID: alice.ID}, {ID: 2, Number: 2, OwnerID: bob.ID}},
		Letters: []sim.Letter{
			{ID: 5, Kind: sim.LetterWelcome, FromName: "Elm Street town hall", ToID: bob.ID,
				Body: "Welcome!", SentAt: at, DeliverAt: at, Read: true},
			{ID: 9, Kind: sim.LetterPersonal, FromID: alice.ID, FromName: "Alice", FromAddress: "1 Elm Street",
				ToID: bob.ID, Body: "Seeds", SentAt: at, DeliverAt: at.Add(time.Minute),
				Items: []sim.LetterItem{{TypeID: "tomato_seed", Quantity: 2}, {TypeID: "tomato", Quantity: 1}}},
		},
		LastObjectID: 9,
	}
	if err := s.SaveNeighborhood(ctx, snap); err != nil {
		t.Fatalf("save: %v", err)
	}
	// Saving again with a letter thrown away removes it.
	snap.Letters = snap.Letters[1:]
	if err := s.SaveNeighborhood(ctx, snap); err != nil {
		t.Fatalf("second save: %v", err)
	}

	got, err := s.LoadNeighborhood(ctx, "dev")
	if err != nil {
		t.Fatalf("load: %v", err)
	}
	if len(got.Letters) != 1 {
		t.Fatalf("want one letter, got %+v", got.Letters)
	}
	l := got.Letters[0]
	if l.ID != 9 || l.Kind != sim.LetterPersonal || l.FromID != alice.ID || l.FromAddress != "1 Elm Street" ||
		l.ToID != bob.ID || l.Read || !l.DeliverAt.Equal(at.Add(time.Minute)) {
		t.Fatalf("bad letter: %+v", l)
	}
	if len(l.Items) != 2 || l.Items[0] != (sim.LetterItem{TypeID: "tomato_seed", Quantity: 2}) || l.Items[1].TypeID != "tomato" {
		t.Fatalf("bad attachments: %+v", l.Items)
	}
	if got.LastObjectID != 9 {
		t.Fatalf("last object ID %d, want 9 (letters share the sequence)", got.LastObjectID)
	}
}
