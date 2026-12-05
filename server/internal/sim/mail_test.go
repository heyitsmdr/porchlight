package sim

import (
	"strings"
	"testing"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

func sendMailMsg(to int32, body string, items ...*pb.MailAttachment) *pb.ClientMessage {
	return &pb.ClientMessage{Msg: &pb.ClientMessage_SendMail{SendMail: &pb.SendMail{ToHouseNumber: to, Body: body, Items: items}}}
}

func (e *econ) atDoor(s *Session) {
	d := e.n.homeOf(s.Player.ID).Door
	e.standAt(s, d.X, d.Z)
}

func (e *econ) itemOf(s *Session, typeID string) *Item {
	inv := e.n.inventories[s.Player.ID]
	for _, it := range inv.In(inv.OfKind(Backpack)) {
		if it.TypeID == typeID {
			return it
		}
	}
	return nil
}

// arrivals returns the letters reported as just delivered among waiting messages.
func (e *econ) arrivals(s *Session) []*pb.Letter {
	var out []*pb.Letter
	for _, m := range e.drain(s) {
		if u := m.GetMailUpdate(); u != nil && u.Arrived {
			out = append(out, u.Letters...)
		}
	}
	return out
}

func TestNewResidentGetsWelcomeLetter(t *testing.T) {
	e := newEcon(t)
	out := make(chan *pb.ServerMessage, sessionBuffer)
	s := &Session{Player: Player{ID: "id-alice", Name: "Alice"}, Out: out, out: out}
	e.n.join(s)
	w := e.recv(s).GetWelcome()
	if w == nil || len(w.Mail) != 1 {
		t.Fatalf("want a Welcome with one letter, got %v", w)
	}
	if l := w.Mail[0]; l.FromName != "Elm Street town hall" || l.Read || !strings.Contains(l.Body, "mailbox") {
		t.Fatalf("welcome letter: %v", l)
	}
}

func TestMailWithItemsArrivesAfterDelay(t *testing.T) {
	e := newEcon(t)
	alice, bob := e.join("Alice"), e.join("Bob")
	e.drain(alice)
	e.drain(bob)
	bobHome := e.n.homeOf(bob.Player.ID)

	// Away from the mailbox, nothing is sent.
	seeds := e.itemOf(alice, "tomato_seed")
	e.standAt(alice, 100, 100)
	e.do(alice, sendMailMsg(int32(bobHome.Number), "Hi!", &pb.MailAttachment{ItemId: seeds.ID, Quantity: 2}))
	if msg := e.lastError(alice); msg != ErrMailboxOutOfReach.Error() {
		t.Fatalf("send away from mailbox: got %q", msg)
	}

	e.atDoor(alice)
	e.do(alice, sendMailMsg(int32(bobHome.Number), "  Some seeds for you.  ", &pb.MailAttachment{ItemId: seeds.ID, Quantity: 2}))
	if msg := e.lastError(alice); msg != "" {
		t.Fatalf("send: %s", msg)
	}
	if got := e.n.inventories[alice.Player.ID].Count(e.n.inventories[alice.Player.ID].OfKind(Backpack), "tomato_seed"); got != startingSeeds-2 {
		t.Fatalf("alice has %d seeds after sending 2, want %d", got, startingSeeds-2)
	}

	// Not there yet.
	e.now = e.now.Add(e.n.mailDelay - time.Second)
	e.n.deliverMail(e.now)
	if got := e.arrivals(bob); len(got) != 0 {
		t.Fatalf("delivered early: %v", got)
	}
	e.now = e.now.Add(time.Second)
	e.n.deliverMail(e.now)
	got := e.arrivals(bob)
	if len(got) != 1 {
		t.Fatalf("want one letter delivered, got %v", got)
	}
	l := got[0]
	if l.FromName != "Alice" || l.Body != "Some seeds for you." || len(l.Items) != 1 || l.Items[0].Quantity != 2 {
		t.Fatalf("letter: %v", l)
	}
	e.n.deliverMail(e.now.Add(time.Hour))
	if again := e.arrivals(bob); len(again) != 0 {
		t.Fatalf("delivered twice: %v", again)
	}

	// Reading works anywhere; taking items needs the mailbox.
	e.standAt(bob, 100, 100)
	e.do(bob, &pb.ClientMessage{Msg: &pb.ClientMessage_OpenLetter{OpenLetter: &pb.OpenLetter{LetterId: l.Id}}})
	if msg := e.lastError(bob); msg != "" || !e.n.letters[l.Id].Read {
		t.Fatalf("open: %q, read %v", msg, e.n.letters[l.Id].Read)
	}
	take := &pb.ClientMessage{Msg: &pb.ClientMessage_TakeLetterItems{TakeLetterItems: &pb.TakeLetterItems{LetterId: l.Id}}}
	del := &pb.ClientMessage{Msg: &pb.ClientMessage_DeleteLetter{DeleteLetter: &pb.DeleteLetter{LetterId: l.Id}}}
	e.do(bob, take)
	if msg := e.lastError(bob); msg != ErrMailboxOutOfReach.Error() {
		t.Fatalf("take away from mailbox: got %q", msg)
	}
	e.do(bob, del)
	if msg := e.lastError(bob); msg != ErrLetterHasItems.Error() {
		t.Fatalf("delete with items: got %q", msg)
	}
	e.atDoor(bob)
	e.do(bob, take)
	if msg := e.lastError(bob); msg != "" {
		t.Fatalf("take: %s", msg)
	}
	inv := e.n.inventories[bob.Player.ID]
	if got := inv.Count(inv.OfKind(Backpack), "tomato_seed"); got != startingSeeds+2 {
		t.Fatalf("bob has %d seeds, want %d", got, startingSeeds+2)
	}
	e.do(bob, del)
	if msg := e.lastError(bob); msg != "" || e.n.letters[l.Id] != nil {
		t.Fatalf("delete: %q", msg)
	}

	// Alice can't touch Bob's mail.
	e.do(alice, &pb.ClientMessage{Msg: &pb.ClientMessage_OpenLetter{OpenLetter: &pb.OpenLetter{LetterId: l.Id}}})
	if msg := e.lastError(alice); msg != ErrNoSuchLetter.Error() {
		t.Fatalf("open someone else's letter: got %q", msg)
	}
}

func TestSendMailRefusals(t *testing.T) {
	e := newEcon(t)
	alice, bob := e.join("Alice"), e.join("Bob")
	e.drain(bob)
	e.atDoor(alice)
	own := int32(e.n.homeOf(alice.Player.ID).Number)
	bobs := int32(e.n.homeOf(bob.Player.ID).Number)
	seeds := e.itemOf(alice, "tomato_seed")

	cases := []struct {
		name string
		msg  *pb.ClientMessage
		want error
	}{
		{"no such house", sendMailMsg(99, "hi"), ErrNoSuchAddress},
		{"to self", sendMailMsg(own, "hi"), ErrMailToSelf},
		{"empty", sendMailMsg(bobs, "   "), ErrEmptyLetter},
		{"too long", sendMailMsg(bobs, strings.Repeat("a", maxLetterRunes+1)), ErrLetterTooLong},
		{"more than the stack", sendMailMsg(bobs, "hi",
			&pb.MailAttachment{ItemId: seeds.ID, Quantity: 3},
			&pb.MailAttachment{ItemId: seeds.ID, Quantity: 3}), ErrNotEnoughItems},
	}
	for _, c := range cases {
		e.do(alice, c.msg)
		if msg := e.lastError(alice); msg != c.want.Error() {
			t.Errorf("%s: got %q, want %q", c.name, msg, c.want)
		}
	}
	if got := seeds.Quantity; got != startingSeeds {
		t.Fatalf("refused sends should leave the backpack alone; have %d seeds", got)
	}

	// Fill Bob's mailbox; the next letter is refused.
	for len(e.n.mailboxOf(bob.Player.ID)) < mailboxCapacity {
		e.do(alice, sendMailMsg(bobs, "hi"))
	}
	e.do(alice, sendMailMsg(bobs, "one more"))
	if msg := e.lastError(alice); msg != ErrMailboxFull.Error() {
		t.Fatalf("full mailbox: got %q", msg)
	}
}

func TestRentLetterSentOnceWhileUnread(t *testing.T) {
	e := newEcon(t)
	s := e.join("Alice")
	w := e.n.wallets[s.Player.ID]
	w.Balance = 0
	count := func() int {
		n := 0
		for _, l := range e.n.mailboxOf(s.Player.ID) {
			if l.Kind == LetterRentDue {
				n++
			}
		}
		return n
	}
	for i := 0; i < 3; i++ {
		e.now = e.now.Add(time.Hour)
		e.n.chargeRent(e.now)
	}
	if got := count(); got != 1 {
		t.Fatalf("want one rent letter while it's unread, got %d", got)
	}
	for _, l := range e.n.mailboxOf(s.Player.ID) {
		l.Read = true
	}
	e.now = e.now.Add(time.Hour)
	e.n.chargeRent(e.now)
	if got := count(); got != 2 {
		t.Fatalf("want a new rent letter once the last was read, got %d", got)
	}
}

func TestMailSurvivesSnapshot(t *testing.T) {
	e := newEcon(t)
	alice, bob := e.join("Alice"), e.join("Bob")
	e.atDoor(alice)
	seeds := e.itemOf(alice, "tomato_seed")
	e.do(alice, sendMailMsg(int32(e.n.homeOf(bob.Player.ID).Number), "later", &pb.MailAttachment{ItemId: seeds.ID, Quantity: 1}))
	if msg := e.lastError(alice); msg != "" {
		t.Fatal(msg)
	}
	snap := e.n.snapshot()

	r, err := Restore(Config{Map: e.n.mapData, Now: func() time.Time { return e.now }, Log: e.n.log, MailDelay: e.n.mailDelay}, snap)
	if err != nil {
		t.Fatal(err)
	}
	var inTransit *Letter
	for _, l := range r.mailboxOf(bob.Player.ID) {
		if l.Kind == LetterPersonal {
			inTransit = l
		}
	}
	if inTransit == nil || inTransit.delivered || len(inTransit.Items) != 1 {
		t.Fatalf("restored letter: %+v", inTransit)
	}
	r.deliverMail(e.now.Add(r.mailDelay))
	if !inTransit.delivered {
		t.Fatal("restored letter should still be delivered on time")
	}
}

func useMailboxMsg(open bool) *pb.ClientMessage {
	return &pb.ClientMessage{Msg: &pb.ClientMessage_UseMailbox{UseMailbox: &pb.UseMailbox{Open: open}}}
}

// mailboxSeen returns the last mailbox state reported to s for a plot, and
// whether any was reported.
func (e *econ) mailboxSeen(s *Session, plotID int) (flagUp, open, reported bool) {
	for _, m := range e.drain(s) {
		if u := m.GetPlotUpdate(); u != nil && int(u.Plot.Id) == plotID {
			flagUp, open, reported = u.Plot.MailFlagUp, u.Plot.MailboxOpen, true
		}
	}
	return flagUp, open, reported
}

func TestMailboxFlagIsSeenByNeighbors(t *testing.T) {
	e := newEcon(t)
	alice := e.join("Alice")
	aliceHome := e.n.homeOf(alice.Player.ID)
	if !aliceHome.mailFlagUp {
		t.Fatal("Alice's flag should be up for her unread welcome letter")
	}

	bob := e.join("Bob")
	if p := e.n.plotToProto(aliceHome, e.now); !p.MailFlagUp || p.MailboxOpen {
		t.Fatalf("a newcomer should see Alice's flag up and door shut: %v", p)
	}
	e.drain(bob)

	// Reading her only letter lowers the flag for everyone.
	letter := e.n.mailboxOf(alice.Player.ID)[0]
	e.do(alice, &pb.ClientMessage{Msg: &pb.ClientMessage_OpenLetter{OpenLetter: &pb.OpenLetter{LetterId: letter.ID}}})
	if flag, _, ok := e.mailboxSeen(bob, aliceHome.ID); !ok || flag {
		t.Fatalf("Bob should see Alice's flag go down (reported %v, flag %v)", ok, flag)
	}

	// An intent that changes nothing about the mailbox sends no plot update.
	e.do(alice, useMailboxMsg(false))
	if _, _, ok := e.mailboxSeen(bob, aliceHome.ID); ok {
		t.Fatal("no change should send no plot update")
	}

	// The flag isn't saved; a restored neighborhood works it out from the mail.
	e.n.townLetter(bob.Player.ID, LetterRentDue, "Rent is due.")
	restored, err := Restore(Config{Map: e.n.mapData, Now: func() time.Time { return e.now }, Log: e.n.log}, e.n.snapshot())
	if err != nil {
		t.Fatal(err)
	}
	if restored.homeOf(alice.Player.ID).mailFlagUp {
		t.Fatal("Alice read all her mail; her flag should stay down after a restore")
	}
	if !restored.homeOf(bob.Player.ID).mailFlagUp {
		t.Fatal("Bob has unread mail; his flag should be up after a restore")
	}
}

func TestMailboxDoorOpensOnlyAtTheMailbox(t *testing.T) {
	e := newEcon(t)
	alice, bob := e.join("Alice"), e.join("Bob")
	aliceHome := e.n.homeOf(alice.Player.ID)
	e.drain(bob)

	// Mail open away from the mailbox: the door stays shut.
	e.standAt(alice, 100, 100)
	e.do(alice, useMailboxMsg(true))
	if _, _, ok := e.mailboxSeen(bob, aliceHome.ID); ok || aliceHome.mailboxOpen {
		t.Fatal("the door shouldn't open away from the mailbox")
	}

	// At the mailbox it opens, and Bob sees it.
	e.atDoor(alice)
	e.do(alice, useMailboxMsg(true))
	if _, open, ok := e.mailboxSeen(bob, aliceHome.ID); !ok || !open {
		t.Fatal("Bob should see Alice's mailbox open")
	}

	// Walking away closes it.
	e.standAt(alice, 100, 100)
	e.do(alice, useMailboxMsg(true))
	if _, open, ok := e.mailboxSeen(bob, aliceHome.ID); !ok || open {
		t.Fatal("the door should close when Alice walks away")
	}

	// Closing the mail window closes it.
	e.atDoor(alice)
	e.do(alice, useMailboxMsg(true))
	e.drain(bob)
	e.do(alice, useMailboxMsg(false))
	if _, open, ok := e.mailboxSeen(bob, aliceHome.ID); !ok || open {
		t.Fatal("the door should close with the mail window")
	}

	// So does going offline.
	e.do(alice, useMailboxMsg(true))
	e.drain(bob)
	e.n.drop(alice)
	if _, open, ok := e.mailboxSeen(bob, aliceHome.ID); !ok || open {
		t.Fatal("the door should close when Alice goes offline")
	}
}
