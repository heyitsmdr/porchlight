package sim

import (
	"testing"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/maps"
	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

func enterMsg(plotID int) *pb.ClientMessage {
	return &pb.ClientMessage{Msg: &pb.ClientMessage_EnterHouse{EnterHouse: &pb.EnterHouse{PlotId: int32(plotID)}}}
}

func leaveMsg(heading float32) *pb.ClientMessage {
	return &pb.ClientMessage{Msg: &pb.ClientMessage_LeaveHouse{LeaveHouse: &pb.LeaveHouse{Heading: heading}}}
}

func moveMsg(x, z float64) *pb.ClientMessage {
	return &pb.ClientMessage{Msg: &pb.ClientMessage_Move{Move: &pb.Move{X: float32(x), Z: float32(z)}}}
}

// inside returns the last PlayerInside among waiting messages, or nil.
func (e *econ) inside(s *Session) *pb.PlayerInside {
	var last *pb.PlayerInside
	for _, m := range e.drain(s) {
		if pi := m.GetPlayerInside(); pi != nil {
			last = pi
		}
	}
	return last
}

func TestEnterAndLeaveHouse(t *testing.T) {
	e := newEcon(t)
	alice, bob := e.join("Alice"), e.join("Bob")
	e.drain(alice)
	home := e.n.homeOf(alice.Player.ID)
	bobHome := e.n.homeOf(bob.Player.ID)

	// Away from the door, and at someone else's door, the house stays shut.
	e.standAt(alice, home.Door.X+10, home.Door.Z)
	e.do(alice, enterMsg(home.ID))
	if got := e.lastError(alice); got != ErrDoorOutOfReach.Error() {
		t.Fatalf("far from the door: got %q", got)
	}
	e.standAt(alice, bobHome.Door.X, bobHome.Door.Z)
	e.do(alice, enterMsg(bobHome.ID))
	if got := e.lastError(alice); got != ErrNotYourHouse.Error() {
		t.Fatalf("someone else's house: got %q", got)
	}

	// At the door, in she goes, and the whole street hears about it.
	e.standAt(alice, home.Door.X+0.5, home.Door.Z)
	e.drain(bob)
	e.do(alice, enterMsg(home.ID))
	if pi := e.inside(alice); pi == nil || pi.PlotId != int32(home.ID) {
		t.Fatalf("alice wasn't told she is inside: %v", pi)
	}
	if pi := e.inside(bob); pi == nil || pi.PlayerId != alice.Player.ID || pi.PlotId != int32(home.ID) {
		t.Fatalf("bob wasn't told alice is inside: %v", pi)
	}
	r := e.n.residents[alice.Player.ID]
	if r.X != home.Door.X || r.Z != home.Door.Z {
		t.Fatal("inside, the character should stand at the door spot")
	}

	// Inside, she can't walk around or jump, but she can use her storage.
	e.do(alice, moveMsg(home.Door.X+1, home.Door.Z))
	if m := e.drain(alice); len(m) != 1 || m[0].GetPlayerMoved() == nil {
		t.Fatalf("a move from inside should be snapped back, got %v", m)
	}
	if err := e.n.reach(alice.Player.ID, e.n.inventories[alice.Player.ID].OfKind(HouseStorage)); err != nil {
		t.Fatalf("storage from inside: %v", err)
	}

	// Walking out puts her at the door, facing the way she walks, and she can move at once.
	e.drain(bob)
	e.do(alice, leaveMsg(90))
	if pi := e.inside(alice); pi == nil || pi.PlotId != 0 {
		t.Fatalf("alice wasn't told she is out: %v", pi)
	}
	var moved bool
	for _, m := range e.drain(bob) {
		if pm := m.GetPlayerMoved(); pm != nil && pm.PlayerId == alice.Player.ID && pm.Heading == 90 {
			moved = true
		}
		if pi := m.GetPlayerInside(); pi != nil && pi.PlotId != 0 {
			t.Fatal("bob still thinks alice is inside")
		}
	}
	if !moved || r.Inside != 0 {
		t.Fatal("bob should see alice appear at her door")
	}
	e.do(alice, moveMsg(home.Door.X+0.3, home.Door.Z))
	if r.X == home.Door.X {
		t.Fatalf("a move after leaving was refused: %v", e.drain(alice))
	}
}

func TestInsideSurvivesSigningOut(t *testing.T) {
	e := newEcon(t)
	alice := e.join("Alice")
	home := e.n.homeOf(alice.Player.ID)
	e.standAt(alice, home.Door.X, home.Door.Z)
	e.do(alice, enterMsg(home.ID))
	e.n.drop(alice)

	snap := e.n.snapshot()
	n, err := Restore(Config{Map: e.n.mapData, Log: quiet(), Now: func() time.Time { return e.now }}, snap)
	if err != nil {
		t.Fatal(err)
	}
	e.n = n
	out := make(chan *pb.ServerMessage, sessionBuffer)
	s := &Session{Player: alice.Player, Out: out, out: out}
	e.n.join(s)
	w := e.recv(s).GetWelcome()
	if w == nil || len(w.Players) != 1 || w.Players[0].InsidePlotId != int32(home.ID) {
		t.Fatalf("alice should sign back in inside her house: %v", w.GetPlayers())
	}
}

func TestEnterAndLeavePostOffice(t *testing.T) {
	e := newEcon(t)
	// A post office past the east end of the street, its front facing west.
	e.n.mapData.Buildings = []maps.Building{{
		ID:    postOfficeID,
		Front: maps.Spot{X: 30, Z: 0, Heading: 270},
		Door:  maps.Spot{X: 29, Z: 0, Heading: 270},
		Width: 8, Depth: 6,
	}}
	e.n.mapData.Bounds = maps.Rect{X: -40, Z: -40, Width: 80, Depth: 80}
	e.n.placeBuildings()
	alice, bob := e.join("Alice"), e.join("Bob")
	e.drain(alice)
	enter := &pb.ClientMessage{Msg: &pb.ClientMessage_EnterBuilding{EnterBuilding: &pb.EnterBuilding{BuildingId: postOfficeID}}}

	// Its footprint is solid.
	if x, _ := collide(e.n.obstacles(), 33, 0); x > 30-CharacterRadius+1e-6 && x < 36+CharacterRadius-1e-6 {
		t.Fatalf("the post office should be solid, got x %.2f", x)
	}

	// Away from the door it stays shut; at the door anyone may go in.
	e.standAt(alice, 20, 0)
	e.do(alice, enter)
	if got := e.lastError(alice); got != ErrDoorOutOfReach.Error() {
		t.Fatalf("far from the door: got %q", got)
	}
	e.standAt(alice, 28.5, 0)
	e.drain(bob)
	e.do(alice, enter)
	if pi := e.inside(alice); pi == nil || pi.BuildingId != postOfficeID || pi.PlotId != 0 {
		t.Fatalf("alice wasn't told she is in the post office: %v", pi)
	}
	if pi := e.inside(bob); pi == nil || pi.PlayerId != alice.Player.ID || pi.BuildingId != postOfficeID {
		t.Fatalf("bob wasn't told alice is in the post office: %v", pi)
	}
	r := e.n.residents[alice.Player.ID]
	if r.X != 29 || r.Z != 0 {
		t.Fatal("inside, the character should stand at the door spot")
	}

	// She can't go into her house from in here, or move.
	home := e.n.homeOf(alice.Player.ID)
	e.do(alice, enterMsg(home.ID))
	if got := e.lastError(alice); got != ErrDoorOutOfReach.Error() {
		t.Fatalf("a house from inside the post office: got %q", got)
	}
	e.do(alice, moveMsg(28, 0))
	if r.X != 29 {
		t.Fatal("a move from inside should be refused")
	}

	// It is saved, so she signs back in inside.
	snap := e.n.snapshot()
	if snap.Residents[0].InBuilding != postOfficeID && snap.Residents[1].InBuilding != postOfficeID {
		t.Fatalf("the snapshot should say she is in the post office: %+v", snap.Residents)
	}

	// Walking out puts her at the door.
	e.do(alice, leaveMsg(270))
	if pi := e.inside(alice); pi == nil || pi.BuildingId != "" || pi.PlotId != 0 {
		t.Fatalf("alice wasn't told she is out: %v", pi)
	}
	e.do(alice, moveMsg(28.7, 0))
	if r.X == 29 || r.InBuilding != "" {
		t.Fatalf("a move after leaving was refused: %v", e.drain(alice))
	}
}
