package sim

import (
	"context"
	"errors"
	"fmt"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

// Starting kit for a new resident.
const (
	startingCoins = 50
	startingSeeds = 5
	startingBoxes = 4 // garden boxes, to place
)

// EntryKind is what a wallet journal entry was for.
type EntryKind int

const (
	EntryStartingFunds EntryKind = iota + 1
	EntryPurchase
	EntrySale
	EntryRent
)

var entryKindNames = map[EntryKind]string{
	EntryStartingFunds: "starting_funds",
	EntryPurchase:      "purchase",
	EntrySale:          "sale",
	EntryRent:          "rent",
}

func (k EntryKind) String() string {
	if s, ok := entryKindNames[k]; ok {
		return s
	}
	return fmt.Sprintf("EntryKind(%d)", int(k))
}

// ParseEntryKind is the inverse of EntryKind.String.
func ParseEntryKind(s string) (EntryKind, error) {
	for k, name := range entryKindNames {
		if name == s {
			return k, nil
		}
	}
	return 0, fmt.Errorf("unknown wallet entry kind %q", s)
}

// JournalEntry is one movement of coins in or out of a wallet. Entries are
// never changed once posted.
type JournalEntry struct {
	ID           int64 // increases over time
	PlayerID     string
	Time         time.Time
	Kind         EntryKind
	Amount       int64 // positive in, negative out
	Balance      int64 // after this entry
	Description  string
	Counterparty string
	// For purchases and sales.
	TypeID    string
	Quantity  int64
	UnitPrice int64
}

// JournalFunc reads a player's saved journal entries older than beforeID
// (all of them if beforeID is zero), newest first, at most limit.
type JournalFunc func(ctx context.Context, playerID string, beforeID int64, limit int) ([]JournalEntry, error)

// Wallet is a player's coins and rent account.
type Wallet struct {
	PlayerID   string
	Balance    int64
	RentOwed   int64     // rent that came due and couldn't be paid
	NextRentAt time.Time // when the next rent is due
}

// ErrNotEnoughCoins is returned when a wallet can't cover a payment.
var ErrNotEnoughCoins = errors.New("you don't have enough coins")

// post records an entry against a wallet and tells the owner. A payment
// the wallet can't cover is refused.
func (n *Neighborhood) post(w *Wallet, e JournalEntry) (JournalEntry, error) {
	if w.Balance+e.Amount < 0 {
		return JournalEntry{}, ErrNotEnoughCoins
	}
	n.nextJournalID++
	e.ID = n.nextJournalID
	e.PlayerID = w.PlayerID
	e.Time = n.now()
	w.Balance += e.Amount
	e.Balance = w.Balance
	n.unsaved = append(n.unsaved, e)
	n.dirty = true
	n.sendWallet(w, &e)
	return e, nil
}

func (n *Neighborhood) sendWallet(w *Wallet, e *JournalEntry) {
	s := n.online[w.PlayerID]
	if s == nil {
		return
	}
	u := &pb.WalletUpdate{Wallet: n.walletToProto(w)}
	if e != nil {
		u.Entry = entryToProto(e)
	}
	n.send(s, &pb.ServerMessage{Msg: &pb.ServerMessage_WalletUpdate{WalletUpdate: u}})
}

func (n *Neighborhood) treasuryName() string { return n.townName() + " town treasury" }

// chargeRent collects rent that has come due. It runs every tick, for
// every resident whether or not they are online.
func (n *Neighborhood) chargeRent(now time.Time) {
	for _, w := range n.wallets {
		if now.Before(w.NextRentAt) {
			continue
		}
		home := n.homeOf(w.PlayerID)
		if home == nil {
			continue
		}
		// Rent covers one period at a time. If the server was down for
		// longer, the missed periods aren't charged.
		w.NextRentAt = w.NextRentAt.Add(n.rentEvery)
		if !w.NextRentAt.After(now) {
			w.NextRentAt = now.Add(n.rentEvery)
		}
		w.RentOwed += n.rentAmount
		n.dirty = true
		n.collectRent(w, fmt.Sprintf("Rent for %s", n.address(home)))
		if w.RentOwed > 0 {
			n.townLetter(w.PlayerID, LetterRentDue, fmt.Sprintf(
				"Dear resident of %s,\n\nYou couldn't cover this period's rent. You owe %d coins, "+
					"which will be collected when you have them.\n\n%s",
				n.address(home), w.RentOwed, n.townHallName()))
		}
		n.sendWallet(w, nil) // the next due time changed
	}
}

// collectRent pays as much owed rent as the wallet can cover.
func (n *Neighborhood) collectRent(w *Wallet, description string) {
	pay := min(w.Balance, w.RentOwed)
	if pay <= 0 {
		return
	}
	w.RentOwed -= pay
	n.post(w, JournalEntry{Kind: EntryRent, Amount: -pay, Description: description, Counterparty: n.treasuryName()})
	n.treasury += pay
}

// settle up holdings for a player who lives here: a new resident gets a
// wallet, a backpack, house storage and a starting kit.
func (n *Neighborhood) settle(p Player) {
	if _, ok := n.wallets[p.ID]; ok {
		return
	}
	w := &Wallet{PlayerID: p.ID, NextRentAt: n.now().Add(n.rentEvery)}
	n.wallets[p.ID] = w
	inv := newInventory(p.ID, n.newObjectID)
	n.inventories[p.ID] = inv
	backpack := inv.addContainer(Backpack)
	inv.addContainer(HouseStorage)
	inv.Add(backpack, seedOf("tomato"), startingSeeds)
	inv.Add(backpack, gardenBox, startingBoxes)
	n.post(w, JournalEntry{
		Kind: EntryStartingFunds, Amount: startingCoins,
		Description: "Welcome to " + n.townName(), Counterparty: n.townName() + " welcome committee",
	})
	if home := n.homeOf(p.ID); home != nil {
		n.townLetter(p.ID, LetterWelcome, fmt.Sprintf(
			"Welcome to %s!\n\nYour mailbox is by your front door. Stand there to send letters "+
				"to your neighbors, with things from your backpack if you like, and to take out "+
				"anything they send you. Letters can be read from anywhere.\n\n%s",
			n.address(home), n.townHallName()))
	}
	n.dirty = true
}

func (n *Neighborhood) newObjectID() int64 {
	n.nextObjectID++
	return n.nextObjectID
}
