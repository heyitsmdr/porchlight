package sim

import (
	"context"
	"errors"
	"sort"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

// storageReach is how close to their own front door a player must be to
// use their house storage.
const storageReach = 3.5

// Journal page sizes.
const (
	defaultJournalPage = 50
	maxJournalPage     = 200
	journalTimeout     = 5 * time.Second
)

// ErrStorageOutOfReach is returned when a player uses house storage away
// from their house.
var ErrStorageOutOfReach = errors.New("you need to be at your house to use your storage")

// reach checks the player can use a container from where they stand.
func (n *Neighborhood) reach(playerID string, c *Container) error {
	if c.Kind != HouseStorage {
		return nil
	}
	home, r := n.homeOf(playerID), n.residents[playerID]
	if home == nil || r == nil {
		return ErrStorageOutOfReach
	}
	if !near(r, home.Door.X, home.Door.Z, storageReach) {
		return ErrStorageOutOfReach
	}
	return nil
}

func (n *Neighborhood) moveItem(p Player, m *pb.MoveItem) error {
	inv := n.inventories[p.ID]
	it := inv.Items[m.ItemId]
	if it == nil {
		return ErrNoSuchItem
	}
	to := inv.Container(m.ToContainerId)
	if to == nil {
		return ErrNoSuchContainer
	}
	if err := n.reach(p.ID, inv.Container(it.ContainerID)); err != nil {
		return err
	}
	if err := n.reach(p.ID, to); err != nil {
		return err
	}
	return inv.Move(m.ItemId, m.Quantity, m.ToContainerId, m.IntoItemId)
}

func (n *Neighborhood) stackAll(p Player, containerID int64) error {
	inv := n.inventories[p.ID]
	c := inv.Container(containerID)
	if c == nil {
		return ErrNoSuchContainer
	}
	if err := n.reach(p.ID, c); err != nil {
		return err
	}
	inv.StackAll(c)
	return nil
}

// sendInventoryChanges tells a player about their items that changed.
func (n *Neighborhood) sendInventoryChanges(playerID string) {
	inv := n.inventories[playerID]
	if inv == nil {
		return
	}
	changed, removed := inv.takeChanges()
	if len(changed) == 0 && len(removed) == 0 {
		return
	}
	n.dirty = true
	s := n.online[playerID]
	if s == nil {
		return
	}
	u := &pb.InventoryUpdate{RemovedItemIds: removed}
	for _, it := range changed {
		u.Items = append(u.Items, itemToProto(it))
	}
	n.send(s, &pb.ServerMessage{Msg: &pb.ServerMessage_InventoryUpdate{InventoryUpdate: u}})
}

func (n *Neighborhood) notice(playerID, message string) {
	if s := n.online[playerID]; s != nil {
		n.send(s, &pb.ServerMessage{Msg: &pb.ServerMessage_Notice{Notice: &pb.Notice{Message: message}}})
	}
}

// sendJournal answers a request for a page of the wallet journal. Entries
// not yet saved come from memory and the rest from storage, which is read
// off the simulation goroutine.
func (n *Neighborhood) sendJournal(s *Session, m *pb.GetWalletJournal) {
	limit := int(m.Limit)
	if limit <= 0 {
		limit = defaultJournalPage
	}
	limit = min(limit, maxJournalPage)
	before := m.BeforeId

	var recent []JournalEntry
	for _, e := range n.unsaved {
		if e.PlayerID == s.Player.ID && (before == 0 || e.ID < before) {
			recent = append(recent, e)
		}
	}
	finish := func(saved []JournalEntry) {
		entries := mergeJournal(recent, saved)
		more := len(entries) > limit
		if more {
			entries = entries[:limit]
		}
		j := &pb.WalletJournal{More: more, BeforeId: before}
		for i := range entries {
			j.Entries = append(j.Entries, entryToProto(&entries[i]))
		}
		if _, ok := n.sessions[s]; ok {
			n.send(s, &pb.ServerMessage{Msg: &pb.ServerMessage_WalletJournal{WalletJournal: j}})
		}
	}
	if n.journal == nil {
		finish(nil)
		return
	}
	read, player := n.journal, s.Player.ID
	go func() {
		ctx, cancel := context.WithTimeout(context.Background(), journalTimeout)
		defer cancel()
		saved, err := read(ctx, player, before, limit+1)
		if err != nil {
			n.log.Error("read wallet journal", "player", s.Player.Name, "err", err)
		}
		n.later(func() {
			if err != nil {
				if _, ok := n.sessions[s]; ok {
					n.sendError(s, "couldn't load your wallet history; try again")
				}
				return
			}
			finish(saved)
		})
	}()
}

// mergeJournal combines entries from memory and storage, newest first,
// without duplicates.
func mergeJournal(a, b []JournalEntry) []JournalEntry {
	seen := map[int64]bool{}
	var out []JournalEntry
	for _, list := range [][]JournalEntry{a, b} {
		for _, e := range list {
			if !seen[e.ID] {
				seen[e.ID] = true
				out = append(out, e)
			}
		}
	}
	sort.Slice(out, func(i, j int) bool { return out[i].ID > out[j].ID })
	return out
}

// later runs fn on the simulation goroutine. Safe to call from any goroutine.
func (n *Neighborhood) later(fn func()) {
	select {
	case n.calls <- fn:
	case <-n.done:
	}
}

// ---- Protocol conversion ----

func itemToProto(it *Item) *pb.Item {
	return &pb.Item{Id: it.ID, TypeId: it.TypeID, Quantity: it.Quantity, ContainerId: it.ContainerID}
}

func containerToProto(c *Container) *pb.Container {
	kind := pb.ContainerKind_CONTAINER_KIND_UNSPECIFIED
	switch c.Kind {
	case Backpack:
		kind = pb.ContainerKind_CONTAINER_KIND_BACKPACK
	case HouseStorage:
		kind = pb.ContainerKind_CONTAINER_KIND_HOUSE_STORAGE
	}
	return &pb.Container{Id: c.ID, Kind: kind, Name: c.Kind.Name(), CapacityG: c.Kind.CapacityG()}
}

func (n *Neighborhood) walletToProto(w *Wallet) *pb.Wallet {
	return &pb.Wallet{
		Balance:    w.Balance,
		RentOwed:   w.RentOwed,
		NextRentMs: w.NextRentAt.UnixMilli(),
		RentAmount: n.rentAmount,
	}
}

var entryKindToProto = map[EntryKind]pb.WalletEntryKind{
	EntryStartingFunds: pb.WalletEntryKind_WALLET_ENTRY_KIND_STARTING_FUNDS,
	EntryPurchase:      pb.WalletEntryKind_WALLET_ENTRY_KIND_PURCHASE,
	EntrySale:          pb.WalletEntryKind_WALLET_ENTRY_KIND_SALE,
	EntryRent:          pb.WalletEntryKind_WALLET_ENTRY_KIND_RENT,
}

func entryToProto(e *JournalEntry) *pb.WalletEntry {
	return &pb.WalletEntry{
		Id: e.ID, TimeMs: e.Time.UnixMilli(), Kind: entryKindToProto[e.Kind],
		Amount: e.Amount, Balance: e.Balance,
		Description: e.Description, Counterparty: e.Counterparty,
		TypeId: e.TypeID, Quantity: e.Quantity, UnitPrice: e.UnitPrice,
	}
}

func shopToProto(s *Shop) *pb.Shop {
	ps := &pb.Shop{Id: s.ID, Name: s.Name, X: float32(s.X), Z: float32(s.Z), Reach: float32(s.Reach)}
	for _, o := range s.Offers {
		ps.Offers = append(ps.Offers, &pb.ShopOffer{TypeId: o.TypeID, SellPrice: o.SellPrice, BuyPrice: o.BuyPrice})
	}
	return ps
}

func itemTypesToProto() []*pb.ItemType {
	out := make([]*pb.ItemType, len(ItemTypes))
	for i, t := range ItemTypes {
		out[i] = &pb.ItemType{
			Id: t.ID, Name: t.Name, WeightG: t.WeightG,
			Description: t.Description, Stackable: t.Stackable, Placeable: t.Placeable,
		}
	}
	return out
}
