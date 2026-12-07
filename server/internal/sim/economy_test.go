package sim

import (
	"github.com/heyitsmdr/porchlight/server/internal/maps"
	"io"
	"log/slog"
	"strings"
	"testing"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

// econ drives a neighborhood directly, without Run, on a fake clock.
type econ struct {
	t   *testing.T
	n   *Neighborhood
	now time.Time
}

func newEcon(t *testing.T) *econ {
	e := &econ{t: t, now: time.UnixMilli(1_800_000_000_000)}
	e.n = NewNeighborhood(Config{
		Map:        maps.OneStreet("Elm Street", 2, 3, 2),
		GrowTimes:  map[string]time.Duration{"tomato": time.Minute},
		Tick:       time.Second,
		RentAmount: 20, RentEvery: time.Hour,
		Now: func() time.Time { return e.now },
		Log: slog.New(slog.NewTextHandler(io.Discard, nil)),
	})
	return e
}

func (e *econ) join(name string) *Session {
	out := make(chan *pb.ServerMessage, sessionBuffer)
	s := &Session{Player: Player{ID: "id-" + name, Name: name}, Out: out, out: out}
	e.n.join(s)
	if w := e.recv(s).GetWelcome(); w == nil {
		e.t.Fatal("want Welcome")
	}
	return s
}

func (e *econ) do(s *Session, m *pb.ClientMessage) {
	e.n.handle(intent{session: s, msg: m})
	e.n.sendInventoryChanges(s.Player.ID)
}

func (e *econ) recv(s *Session) *pb.ServerMessage {
	select {
	case m := <-s.Out:
		return m
	default:
		e.t.Helper()
		e.t.Fatal("no message waiting")
		return nil
	}
}

// drain returns every waiting message.
func (e *econ) drain(s *Session) []*pb.ServerMessage {
	var all []*pb.ServerMessage
	for {
		select {
		case m := <-s.Out:
			all = append(all, m)
		default:
			return all
		}
	}
}

func (e *econ) lastError(s *Session) string {
	var msg string
	for _, m := range e.drain(s) {
		if err := m.GetError(); err != nil {
			msg = err.Message
		}
	}
	return msg
}

func (e *econ) standAt(s *Session, x, z float64) {
	r := e.n.residents[s.Player.ID]
	r.X, r.Z = x, z
}

func buyMsg(typeID string, qty int64) *pb.ClientMessage {
	return &pb.ClientMessage{Msg: &pb.ClientMessage_BuyItem{BuyItem: &pb.BuyItem{ShopId: standID, TypeId: typeID, Quantity: qty}}}
}

func sellMsg(itemID, qty int64) *pb.ClientMessage {
	return &pb.ClientMessage{Msg: &pb.ClientMessage_SellItem{SellItem: &pb.SellItem{ShopId: standID, ItemId: itemID, Quantity: qty}}}
}

func TestStartingKitAndMoneyLoop(t *testing.T) {
	e := newEcon(t)
	s := e.join("Alice")
	id := s.Player.ID
	w, inv := e.n.wallets[id], e.n.inventories[id]
	bp := inv.OfKind(Backpack)
	if w.Balance != startingCoins || inv.Count(bp, "tomato_seed") != startingSeeds || inv.OfKind(HouseStorage) == nil {
		t.Fatalf("bad starting kit: wallet %+v, items %+v", w, inv.Items)
	}
	if len(e.n.unsaved) != 1 || e.n.unsaved[0].Kind != EntryStartingFunds || e.n.unsaved[0].Balance != startingCoins {
		t.Fatalf("want a starting funds entry, got %+v", e.n.unsaved)
	}

	// Trading needs the player at the stand.
	e.do(s, buyMsg("tomato_seed", 3))
	if msg := e.lastError(s); !strings.Contains(msg, "walk up to") {
		t.Fatalf("want a too-far error, got %q", msg)
	}
	stand := e.n.shop(standID)
	e.standAt(s, stand.X+1, stand.Z)
	e.do(s, buyMsg("tomato_seed", 3))
	msgs := e.drain(s)
	var gotWallet, gotItems bool
	for _, m := range msgs {
		if u := m.GetWalletUpdate(); u != nil && u.Entry.Kind == pb.WalletEntryKind_WALLET_ENTRY_KIND_PURCHASE &&
			u.Entry.Amount == -3*seedPrice && u.Wallet.Balance == startingCoins-3*seedPrice {
			gotWallet = true
		}
		if u := m.GetInventoryUpdate(); u != nil && len(u.Items) == 1 && u.Items[0].Quantity == startingSeeds+3 {
			gotItems = true
		}
	}
	if !gotWallet || !gotItems {
		t.Fatalf("want wallet and inventory updates for the purchase, got %v", msgs)
	}
	e.do(s, buyMsg("tomato", 1))
	if msg := e.lastError(s); msg != ErrNotForSale.Error() {
		t.Fatalf("want not-for-sale, got %q", msg)
	}
	e.do(s, buyMsg("tomato_seed", 1000))
	if msg := e.lastError(s); msg != ErrNotEnoughCoins.Error() {
		t.Fatalf("want not-enough-coins, got %q", msg)
	}

	// Plant, grow, harvest: the seed is used and the tomato lands in the backpack.
	plot := int32(e.n.homeOf(id).ID)
	e.do(s, &pb.ClientMessage{Msg: &pb.ClientMessage_PlantSeed{PlantSeed: &pb.PlantSeed{PlotId: plot, X: 4, Y: 7, CropKind: "tomato"}}})
	if inv.Count(bp, "tomato_seed") != startingSeeds+2 {
		t.Fatalf("planting should use a seed, have %d", inv.Count(bp, "tomato_seed"))
	}
	e.now = e.now.Add(time.Minute)
	e.do(s, &pb.ClientMessage{Msg: &pb.ClientMessage_Harvest{Harvest: &pb.Harvest{PlotId: plot, X: 4, Y: 7}}})
	if inv.Count(bp, "tomato") != 1 {
		t.Fatal("harvest should put a tomato in the backpack")
	}
	e.drain(s)

	// Sell it.
	var tomato *Item
	for _, it := range inv.Items {
		if it.TypeID == "tomato" {
			tomato = it
		}
	}
	before := w.Balance
	e.do(s, sellMsg(tomato.ID, 0))
	if w.Balance != before+tomatoPrice || inv.Count(bp, "tomato") != 0 {
		t.Fatalf("after sale: balance %d (was %d), tomatoes %d", w.Balance, before, inv.Count(bp, "tomato"))
	}
	last := e.n.unsaved[len(e.n.unsaved)-1]
	if last.Kind != EntrySale || last.Counterparty != stand.Name || last.Quantity != 1 || last.UnitPrice != tomatoPrice {
		t.Fatalf("bad sale entry: %+v", last)
	}
}

func TestHouseStorageOnlyAtHome(t *testing.T) {
	e := newEcon(t)
	s := e.join("Alice")
	inv := e.n.inventories[s.Player.ID]
	seeds := inv.In(inv.OfKind(Backpack))[0]
	move := &pb.ClientMessage{Msg: &pb.ClientMessage_MoveItem{MoveItem: &pb.MoveItem{
		ItemId: seeds.ID, Quantity: 2, ToContainerId: inv.OfKind(HouseStorage).ID,
	}}}

	stand := e.n.shop(standID)
	e.standAt(s, stand.X, stand.Z)
	e.do(s, move)
	if msg := e.lastError(s); msg != ErrStorageOutOfReach.Error() {
		t.Fatalf("want out-of-reach, got %q", msg)
	}

	e.atDoor(s)
	e.do(s, move)
	if msg := e.lastError(s); msg != "" {
		t.Fatalf("move at home failed: %q", msg)
	}
	if inv.Count(inv.OfKind(HouseStorage), "tomato_seed") != 2 {
		t.Fatal("want 2 seeds in storage")
	}
}

func TestRentIsChargedAndOwedRentCollected(t *testing.T) {
	e := newEcon(t)
	s := e.join("Alice")
	w := e.n.wallets[s.Player.ID]

	e.n.chargeRent(e.now.Add(59 * time.Minute))
	if w.Balance != startingCoins {
		t.Fatal("rent charged early")
	}
	e.now = e.now.Add(time.Hour)
	e.n.chargeRent(e.now)
	if w.Balance != startingCoins-20 || e.n.treasury != 20 || w.RentOwed != 0 {
		t.Fatalf("after first rent: balance %d, treasury %d, owed %d", w.Balance, e.n.treasury, w.RentOwed)
	}

	// Two more periods: the second can only be part paid.
	e.now = e.now.Add(time.Hour)
	e.n.chargeRent(e.now)
	e.drain(s)
	e.now = e.now.Add(time.Hour)
	e.n.chargeRent(e.now)
	if w.Balance != 0 || w.RentOwed != 10 || e.n.treasury != 50 {
		t.Fatalf("after part payment: balance %d, owed %d, treasury %d", w.Balance, w.RentOwed, e.n.treasury)
	}
	var warned bool
	for _, m := range e.drain(s) {
		if u := m.GetMailUpdate(); u != nil && u.Arrived && strings.Contains(u.Letters[0].Body, "owe 10") {
			warned = true
		}
	}
	if !warned {
		t.Fatal("want a letter about owed rent")
	}

	// A sale pays off what's owed.
	inv := e.n.inventories[s.Player.ID]
	inv.Add(inv.OfKind(Backpack), "tomato", 3)
	stand := e.n.shop(standID)
	e.standAt(s, stand.X, stand.Z)
	var tomato int64
	for _, it := range inv.Items {
		if it.TypeID == "tomato" {
			tomato = it.ID
		}
	}
	e.do(s, sellMsg(tomato, 0))
	if w.Balance != 3*tomatoPrice-10 || w.RentOwed != 0 || e.n.treasury != 60 {
		t.Fatalf("after sale: balance %d, owed %d, treasury %d", w.Balance, w.RentOwed, e.n.treasury)
	}

	// A long outage charges only one period.
	e.now = e.now.Add(10 * time.Hour)
	e.n.chargeRent(e.now)
	if w.RentOwed != 15 || !w.NextRentAt.Equal(e.now.Add(time.Hour)) {
		t.Fatalf("after outage: owed %d, next %v", w.RentOwed, w.NextRentAt)
	}
}

func TestJournalPagesNewestFirst(t *testing.T) {
	e := newEcon(t)
	s := e.join("Alice")
	stand := e.n.shop(standID)
	e.standAt(s, stand.X, stand.Z)
	for i := 0; i < 4; i++ {
		e.do(s, buyMsg("tomato_seed", 1))
	}
	e.drain(s)

	page := func(before int64, limit int32) *pb.WalletJournal {
		e.do(s, &pb.ClientMessage{Msg: &pb.ClientMessage_GetWalletJournal{GetWalletJournal: &pb.GetWalletJournal{BeforeId: before, Limit: limit}}})
		return e.recv(s).GetWalletJournal()
	}
	first := page(0, 3)
	if len(first.Entries) != 3 || !first.More || first.Entries[0].Id <= first.Entries[1].Id {
		t.Fatalf("bad first page: %v", first)
	}
	second := page(first.Entries[2].Id, 3)
	if len(second.Entries) != 2 || second.More || second.Entries[1].Kind != pb.WalletEntryKind_WALLET_ENTRY_KIND_STARTING_FUNDS {
		t.Fatalf("bad second page: %v", second)
	}

	// Another player only sees their own.
	b := e.join("Bob")
	if j := func() *pb.WalletJournal {
		e.do(b, &pb.ClientMessage{Msg: &pb.ClientMessage_GetWalletJournal{GetWalletJournal: &pb.GetWalletJournal{}}})
		for _, m := range e.drain(b) {
			if j := m.GetWalletJournal(); j != nil {
				return j
			}
		}
		return nil
	}(); j == nil || len(j.Entries) != 1 {
		t.Fatalf("Bob should see just his starting funds, got %v", j)
	}
}

func TestFullBackpackLeavesCropGrowing(t *testing.T) {
	e := newEcon(t)
	s := e.join("Alice")
	inv := e.n.inventories[s.Player.ID]
	plot := int32(e.n.homeOf(s.Player.ID).ID)
	e.do(s, &pb.ClientMessage{Msg: &pb.ClientMessage_PlantSeed{PlantSeed: &pb.PlantSeed{PlotId: plot, X: 4, Y: 7, CropKind: "tomato"}}})
	bp := inv.OfKind(Backpack)
	free := (bp.Kind.CapacityG() - inv.Used(bp)) / ounces(6)
	inv.Add(bp, "tomato", free)
	e.now = e.now.Add(time.Minute)
	e.drain(s)
	e.do(s, &pb.ClientMessage{Msg: &pb.ClientMessage_Harvest{Harvest: &pb.Harvest{PlotId: plot, X: 4, Y: 7}}})
	if msg := e.lastError(s); !strings.Contains(msg, "not enough room in your backpack") {
		t.Fatalf("want a full-backpack error, got %q", msg)
	}
	if tile, _ := e.n.plot(plot).Tile(4, 7); tile.Crop == nil {
		t.Fatal("the crop should still be there")
	}
}

func TestGardenBoxIntents(t *testing.T) {
	e := newEcon(t)
	ann, bo := e.join("Ann"), e.join("Bo")
	e.drain(ann)
	e.drain(bo)
	plot := int32(e.n.homeOf(ann.Player.ID).ID)
	inv := e.n.inventories[ann.Player.ID]
	bp := inv.OfKind(Backpack)
	if got := inv.Count(bp, gardenBox); got != startingBoxes {
		t.Fatalf("want %d starting kits, got %d", startingBoxes, got)
	}
	place := func(s *Session, x, y int32) {
		e.do(s, &pb.ClientMessage{Msg: &pb.ClientMessage_PlaceGardenBox{PlaceGardenBox: &pb.PlaceGardenBox{PlotId: plot, X: x, Y: y}}})
	}
	pickUp := func(s *Session, x, y int32) {
		e.do(s, &pb.ClientMessage{Msg: &pb.ClientMessage_PickUpGardenBox{PickUpGardenBox: &pb.PickUpGardenBox{PlotId: plot, X: x, Y: y}}})
	}

	place(ann, 0, 3) // beside the house
	if u := e.recv(bo).GetTileUpdate(); u == nil || u.PlotId != plot || u.Tile.X != 0 || u.Tile.Y != 3 || !u.Tile.GardenBox {
		t.Fatalf("neighbors should see the new box, got %v", u)
	}
	if got := inv.Count(bp, gardenBox); got != startingBoxes-1 {
		t.Fatalf("placing should use a garden box from the backpack: have %d", got)
	}
	e.drain(ann)
	place(bo, 1, 3)
	if m := e.recv(bo).GetError(); m == nil {
		t.Fatal("placing on someone else's plot should fail")
	}

	// Something growing keeps the box down until it's harvested.
	e.do(ann, &pb.ClientMessage{Msg: &pb.ClientMessage_PlantSeed{PlantSeed: &pb.PlantSeed{PlotId: plot, X: 0, Y: 3, CropKind: "tomato"}}})
	e.drain(bo)
	e.now = e.now.Add(time.Minute) // ripe, but not harvested
	pickUp(ann, 0, 3)
	if msg := e.lastError(ann); !strings.Contains(msg, "harvest it") {
		t.Fatalf("want a still-growing error, got %q", msg)
	}
	e.do(ann, &pb.ClientMessage{Msg: &pb.ClientMessage_Harvest{Harvest: &pb.Harvest{PlotId: plot, X: 0, Y: 3}}})
	e.drain(ann)
	e.drain(bo)
	pickUp(ann, 0, 3)
	if u := e.recv(bo).GetTileUpdate(); u == nil || u.Tile.GardenBox {
		t.Fatalf("neighbors should see the box go, got %v", u)
	}
	if got := inv.Count(bp, gardenBox); got != startingBoxes {
		t.Fatalf("picking up should put the box back in the backpack: have %d", got)
	}

	// With none in the backpack, nothing is placed.
	inv.Take(bp, gardenBox, startingBoxes)
	e.drain(ann)
	place(ann, 0, 3)
	if msg := e.lastError(ann); !strings.Contains(msg, "no garden boxes in your backpack") {
		t.Fatalf("want a no-boxes error, got %q", msg)
	}
	if tile, _ := e.n.plot(plot).Tile(0, 3); tile.Box {
		t.Fatal("no box should be placed without one in the backpack")
	}
}

func TestPickUpNeedsRoomInTheBackpack(t *testing.T) {
	e := newEcon(t)
	s := e.join("Ann")
	home := e.n.homeOf(s.Player.ID)
	inv := e.n.inventories[s.Player.ID]
	bp := inv.OfKind(Backpack)
	x, y := home.Site.Soil.X, home.Site.Soil.Y // the starting box, empty
	inv.Add(bp, "tomato", (bp.Kind.CapacityG()-inv.Used(bp))/ounces(6))
	e.drain(s)
	e.do(s, &pb.ClientMessage{Msg: &pb.ClientMessage_PickUpGardenBox{PickUpGardenBox: &pb.PickUpGardenBox{PlotId: int32(home.ID), X: int32(x), Y: int32(y)}}})
	if msg := e.lastError(s); !strings.Contains(msg, "not enough room in your backpack") {
		t.Fatalf("want a full-backpack error, got %q", msg)
	}
	if tile, _ := home.Tile(x, y); !tile.Box {
		t.Fatal("the box should still be there")
	}
}
