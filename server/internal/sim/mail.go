package sim

import (
	"errors"
	"fmt"
	"sort"
	"strings"
	"time"
	"unicode/utf8"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

// Mail limits.
const (
	maxLetterRunes   = 500 // longest letter body
	maxAttachments   = 4   // stacks per letter
	mailboxCapacity  = 50  // letters a mailbox holds, counting those on the way
	defaultMailDelay = time.Minute
	mailboxReach     = storageReach // the mailbox stands by the front door
)

// LetterKind is why a letter was sent. Town letters of some kinds are
// sent at most once while an unread one is waiting.
type LetterKind int

const (
	LetterPersonal LetterKind = iota + 1 // from a neighbor
	LetterWelcome                        // from the town, to a new resident
	LetterRentDue                        // from the town, when rent couldn't be paid
)

var letterKindNames = map[LetterKind]string{
	LetterPersonal: "personal",
	LetterWelcome:  "welcome",
	LetterRentDue:  "rent_due",
}

func (k LetterKind) String() string {
	if s, ok := letterKindNames[k]; ok {
		return s
	}
	return fmt.Sprintf("LetterKind(%d)", int(k))
}

// ParseLetterKind is the inverse of LetterKind.String.
func ParseLetterKind(s string) (LetterKind, error) {
	for k, name := range letterKindNames {
		if name == s {
			return k, nil
		}
	}
	return 0, fmt.Errorf("unknown letter kind %q", s)
}

// LetterItem is an item attached to a letter. Attachments are carried as
// a type and quantity; they become items again when the recipient takes them.
type LetterItem struct {
	TypeID   string
	Quantity int64
}

// Letter is a piece of mail, on its way or in a mailbox.
type Letter struct {
	ID          int64
	Kind        LetterKind
	FromID      string // empty for letters from the town
	FromName    string
	FromAddress string // empty for letters from the town
	ToID        string
	Body        string
	SentAt      time.Time
	DeliverAt   time.Time
	Read        bool
	Items       []LetterItem

	delivered bool // the recipient has been told it arrived
}

// Errors returned for mail intents the rules reject.
var (
	ErrMailboxOutOfReach = errors.New("you need to be at your mailbox")
	ErrNoSuchLetter      = errors.New("that letter isn't in your mailbox")
	ErrNoSuchAddress     = errors.New("nobody lives at that address")
	ErrMailToSelf        = errors.New("you can't mail yourself")
	ErrEmptyLetter       = errors.New("write something or attach an item")
	ErrLetterTooLong     = fmt.Errorf("letters can be at most %d characters", maxLetterRunes)
	ErrTooManyItems      = fmt.Errorf("you can attach at most %d stacks", maxAttachments)
	ErrMailboxFull       = errors.New("their mailbox is full")
	ErrLetterHasItems    = errors.New("take the items out before throwing the letter away")
	ErrNothingAttached   = errors.New("there's nothing attached to that letter")
)

// atMailbox checks the player is standing at their own mailbox.
func (n *Neighborhood) atMailbox(playerID string) error {
	home, r := n.homeOf(playerID), n.residents[playerID]
	if home == nil || r == nil {
		return ErrMailboxOutOfReach
	}
	if !near(r, home.Door.X, home.Door.Z, mailboxReach) {
		return ErrMailboxOutOfReach
	}
	return nil
}

func (n *Neighborhood) townHallName() string { return n.townName() + " town hall" }

// plotAt returns the plot at an address.
func (n *Neighborhood) plotAt(street, number int) *Plot {
	for _, p := range n.plots {
		if p.Street == street && p.Number == number {
			return p
		}
	}
	return nil
}

// mailboxOf lists the letters addressed to a player, delivered or not,
// ordered by ID.
func (n *Neighborhood) mailboxOf(playerID string) []*Letter {
	var out []*Letter
	for _, l := range n.letters {
		if l.ToID == playerID {
			out = append(out, l)
		}
	}
	sort.Slice(out, func(i, j int) bool { return out[i].ID < out[j].ID })
	return out
}

// letterFor returns a delivered letter in the player's mailbox.
func (n *Neighborhood) letterFor(playerID string, id int64) *Letter {
	l := n.letters[id]
	if l == nil || l.ToID != playerID || !l.delivered {
		return nil
	}
	return l
}

func (n *Neighborhood) sendMail(p Player, m *pb.SendMail, now time.Time) error {
	if err := n.atMailbox(p.ID); err != nil {
		return err
	}
	street := int(m.ToStreetId)
	if street == 0 {
		street = n.homeOf(p.ID).Street // atMailbox checked they have a home
	}
	to := n.plotAt(street, int(m.ToHouseNumber))
	if to == nil || to.OwnerID == "" {
		return ErrNoSuchAddress
	}
	if to.OwnerID == p.ID {
		return ErrMailToSelf
	}
	body := strings.TrimSpace(m.Body)
	if utf8.RuneCountInString(body) > maxLetterRunes {
		return ErrLetterTooLong
	}
	if body == "" && len(m.Items) == 0 {
		return ErrEmptyLetter
	}
	if len(m.Items) > maxAttachments {
		return ErrTooManyItems
	}
	if len(n.mailboxOf(to.OwnerID)) >= mailboxCapacity {
		return ErrMailboxFull
	}

	// Check every attachment before taking any, so a bad one leaves the
	// backpack untouched.
	inv := n.inventories[p.ID]
	backpack := inv.OfKind(Backpack)
	want := map[int64]int64{}
	for _, a := range m.Items {
		it := inv.Items[a.ItemId]
		if it == nil || it.ContainerID != backpack.ID {
			return fmt.Errorf("%w in your backpack", ErrNoSuchItem)
		}
		q := a.Quantity
		if q == 0 {
			q = it.Quantity
		}
		if q < 0 {
			return ErrBadQuantity
		}
		want[it.ID] += q
		if want[it.ID] > it.Quantity {
			return ErrNotEnoughItems
		}
	}
	var items []LetterItem
	for _, a := range m.Items {
		taken, err := inv.Remove(a.ItemId, a.Quantity)
		if err != nil {
			return err // can't happen after the checks above
		}
		items = append(items, LetterItem{TypeID: taken.TypeID, Quantity: taken.Quantity})
	}

	home := n.homeOf(p.ID)
	l := n.postLetter(&Letter{
		Kind: LetterPersonal, FromID: p.ID, FromName: p.Name, FromAddress: n.address(home),
		ToID: to.OwnerID, Body: body, Items: mergeLetterItems(items),
	}, now, n.mailDelay)
	n.log.Info("mail sent", "from", p.Name, "to", n.address(to), "letter", l.ID, "items", len(l.Items))
	n.notice(p.ID, fmt.Sprintf("Your letter to %s is on its way. It arrives in about %s.",
		n.address(to), roughDuration(n.mailDelay)))
	return nil
}

// mergeLetterItems combines attachments of the same type.
func mergeLetterItems(items []LetterItem) []LetterItem {
	var out []LetterItem
	idx := map[string]int{}
	for _, it := range items {
		if i, ok := idx[it.TypeID]; ok {
			out[i].Quantity += it.Quantity
			continue
		}
		idx[it.TypeID] = len(out)
		out = append(out, it)
	}
	return out
}

// postLetter puts a letter in the post, to arrive after delay. A zero delay
// delivers it straight away.
func (n *Neighborhood) postLetter(l *Letter, now time.Time, delay time.Duration) *Letter {
	l.ID = n.newObjectID()
	l.SentAt, l.DeliverAt = now, now.Add(delay)
	n.letters[l.ID] = l
	n.dirty = true
	if delay <= 0 {
		n.deliver(l)
	}
	return l
}

// townLetter sends a letter from the town hall, delivered at once. For
// kinds other than personal, nothing is sent while an unread letter of the
// same kind is already waiting.
func (n *Neighborhood) townLetter(playerID string, kind LetterKind, body string) {
	for _, l := range n.mailboxOf(playerID) {
		if l.Kind == kind && !l.Read {
			return
		}
	}
	n.postLetter(&Letter{Kind: kind, FromName: n.townHallName(), ToID: playerID, Body: body}, n.now(), 0)
}

// deliverMail delivers letters whose time has come. It runs every tick.
func (n *Neighborhood) deliverMail(now time.Time) {
	var due []*Letter
	for _, l := range n.letters {
		if !l.delivered && !now.Before(l.DeliverAt) {
			due = append(due, l)
		}
	}
	sort.Slice(due, func(i, j int) bool { return due[i].ID < due[j].ID })
	for _, l := range due {
		n.deliver(l)
	}
}

func (n *Neighborhood) deliver(l *Letter) {
	l.delivered = true
	n.log.Info("mail delivered", "letter", l.ID, "from", l.FromName)
	n.sendMailUpdate(l.ToID, &pb.MailUpdate{Letters: []*pb.Letter{letterToProto(l)}, Arrived: true})
	n.refreshMailbox(n.homeOf(l.ToID))
}

// useMailbox records whether the player has their mail window open.
func (n *Neighborhood) useMailbox(p Player, open bool) {
	if open {
		n.usingMail[p.ID] = true
	} else {
		delete(n.usingMail, p.ID)
	}
}

// mailboxLook works out how a plot's mailbox looks to everyone: the flag
// is up while the owner has unread mail, and the door is open while they
// are online, have their mail open and stand at the mailbox.
func (n *Neighborhood) mailboxLook(p *Plot) (flagUp, open bool) {
	if p.OwnerID == "" {
		return false, false
	}
	for _, l := range n.letters {
		if l.ToID == p.OwnerID && l.delivered && !l.Read {
			flagUp = true
			break
		}
	}
	open = n.usingMail[p.OwnerID] && n.online[p.OwnerID] != nil && n.atMailbox(p.OwnerID) == nil
	return flagUp, open
}

// refreshMailbox tells everyone when a plot's mailbox changes how it looks.
func (n *Neighborhood) refreshMailbox(p *Plot) {
	if p == nil {
		return
	}
	flagUp, open := n.mailboxLook(p)
	if flagUp == p.mailFlagUp && open == p.mailboxOpen {
		return
	}
	p.mailFlagUp, p.mailboxOpen = flagUp, open
	n.broadcastPlot(p)
}

func (n *Neighborhood) openLetter(p Player, id int64) error {
	l := n.letterFor(p.ID, id)
	if l == nil {
		return ErrNoSuchLetter
	}
	if l.Read {
		return nil
	}
	l.Read = true
	n.dirty = true
	n.sendMailUpdate(p.ID, &pb.MailUpdate{Letters: []*pb.Letter{letterToProto(l)}})
	return nil
}

func (n *Neighborhood) takeLetterItems(p Player, id int64) error {
	l := n.letterFor(p.ID, id)
	if l == nil {
		return ErrNoSuchLetter
	}
	if len(l.Items) == 0 {
		return ErrNothingAttached
	}
	if err := n.atMailbox(p.ID); err != nil {
		return err
	}
	inv := n.inventories[p.ID]
	backpack := inv.OfKind(Backpack)
	var weight int64
	for _, it := range l.Items {
		t, ok := itemType(it.TypeID)
		if !ok {
			return fmt.Errorf("%w %q", ErrUnknownItem, it.TypeID)
		}
		weight += t.WeightG * it.Quantity
	}
	if inv.Used(backpack)+weight > backpack.Kind.CapacityG() {
		return fmt.Errorf("%w in your backpack", ErrNoRoom)
	}
	for _, it := range l.Items {
		if err := inv.Add(backpack, it.TypeID, it.Quantity); err != nil {
			return err // can't happen after the room check
		}
	}
	l.Items, l.Read = nil, true
	n.dirty = true
	n.sendMailUpdate(p.ID, &pb.MailUpdate{Letters: []*pb.Letter{letterToProto(l)}})
	return nil
}

func (n *Neighborhood) deleteLetter(p Player, id int64) error {
	l := n.letterFor(p.ID, id)
	if l == nil {
		return ErrNoSuchLetter
	}
	if len(l.Items) > 0 {
		return ErrLetterHasItems
	}
	delete(n.letters, id)
	n.dirty = true
	n.sendMailUpdate(p.ID, &pb.MailUpdate{RemovedLetterIds: []int64{id}})
	return nil
}

func (n *Neighborhood) sendMailUpdate(playerID string, u *pb.MailUpdate) {
	if s := n.online[playerID]; s != nil {
		n.send(s, &pb.ServerMessage{Msg: &pb.ServerMessage_MailUpdate{MailUpdate: u}})
	}
}

// deliveredMail lists a player's delivered letters for the Welcome.
func (n *Neighborhood) deliveredMail(playerID string) []*pb.Letter {
	var out []*pb.Letter
	for _, l := range n.mailboxOf(playerID) {
		if l.delivered {
			out = append(out, letterToProto(l))
		}
	}
	return out
}

func letterToProto(l *Letter) *pb.Letter {
	pl := &pb.Letter{
		Id: l.ID, FromName: l.FromName, FromAddress: l.FromAddress, Body: l.Body,
		SentAtMs: l.SentAt.UnixMilli(), DeliveredAtMs: l.DeliverAt.UnixMilli(), Read: l.Read,
	}
	for _, it := range l.Items {
		pl.Items = append(pl.Items, &pb.LetterItem{TypeId: it.TypeID, Quantity: it.Quantity})
	}
	return pl
}

// roughDuration says how long something takes in words a player reads.
func roughDuration(d time.Duration) string {
	switch {
	case d < 90*time.Second:
		if s := int(d.Round(time.Second).Seconds()); s < 60 {
			return fmt.Sprintf("%d seconds", s)
		}
		return "a minute"
	case d < 90*time.Minute:
		return fmt.Sprintf("%d minutes", int(d.Round(time.Minute).Minutes()))
	default:
		return fmt.Sprintf("%d hours", int(d.Round(time.Hour).Hours()))
	}
}
