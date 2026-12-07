package sim

import (
	"math"
	"testing"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/maps"
	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

func approx(a, b float64) bool { return math.Abs(a-b) < 1e-6 }

// TestPushOut checks a character is moved to the nearest clear point:
// out of a circle along the line from its centre, and out of a turned box
// through its nearest side or round its corner.
func TestPushOut(t *testing.T) {
	lamp := Obstacle{X: 1, Z: 1, Radius: 0.3}
	if x, z := collide([]Obstacle{lamp}, 1.2, 1); !approx(x, 1.6) || !approx(z, 1) {
		t.Fatalf("out of a circle: got %.3f, %.3f, want 1.6, 1", x, z)
	}
	// A 4 x 2 box turned to face +X (heading 90): it spans z -2..2 and x -1..1.
	box := Obstacle{HalfWidth: 2, HalfDepth: 1, Heading: 90}
	if x, z := collide([]Obstacle{box}, 0.8, 0); !approx(x, 1.3) || !approx(z, 0) {
		t.Fatalf("inside a box: got %.3f, %.3f, want 1.3, 0", x, z)
	}
	if x, z := collide([]Obstacle{box}, 1.1, 0.5); !approx(x, 1.3) || !approx(z, 0.5) {
		t.Fatalf("beside a box: got %.3f, %.3f, want 1.3, 0.5", x, z)
	}
	x, z := collide([]Obstacle{box}, 1.1, 2.1)
	if d := math.Hypot(x-1, z-2); !approx(d, CharacterRadius) {
		t.Fatalf("round a corner: got %.3f, %.3f, %.3f from the corner", x, z, d)
	}
	if x, z := collide([]Obstacle{box, lamp}, 3, 3); x != 3 || z != 3 {
		t.Fatalf("clear of both: moved to %.3f, %.3f", x, z)
	}
}

// TestBlockedPath checks a move may not pass through an obstacle, but may
// leave one it starts inside.
func TestBlockedPath(t *testing.T) {
	wall := []Obstacle{{X: 0, Z: 0, HalfWidth: 0.1, HalfDepth: 2}}
	if !blocked(wall, -1, 0, 1, 0) {
		t.Fatal("walked through a wall")
	}
	if blocked(wall, -1, 3, 1, 3) {
		t.Fatal("blocked walking past the end of a wall")
	}
	if blocked(wall, 0, 0, 1, 0) {
		t.Fatal("couldn't walk out of a wall")
	}
}

// TestPlotObstacles checks each plot's house and mailbox are solid where
// the client draws them, and that moves into a house slide out of it.
func TestPlotObstacles(t *testing.T) {
	n := NewNeighborhood(Config{Map: maps.OneStreet("Elm Street", 2, 2, 2), Tick: time.Hour, Log: quiet()})
	obs := n.obstacles()
	if len(obs) != 4 {
		t.Fatalf("got %d obstacles, want a house and a mailbox for each of 2 plots", len(obs))
	}
	// Plot 1's door is at (x, 3) facing -Z (heading 180), with a front yard of 2:
	// its front wall is at z = 4 and a small house (4 x 3) runs back to z = 7.
	p := n.plots[0]
	house := obs[0]
	if !approx(house.X, p.Door.X) || !approx(house.Z, 5.5) || house.HalfWidth != 2 || house.HalfDepth != 1.5 {
		t.Fatalf("house obstacle %+v, want centred at %.1f, 5.5, 4 x 3", house, p.Door.X)
	}
	if _, _, d := push(obs[1], p.Site.Mailbox.X, p.Site.Mailbox.Z, 0); d <= 0 {
		t.Fatal("the mailbox's spot isn't inside its obstacle")
	}
	if _, _, d := push(house, p.Door.X, p.Door.Z, CharacterRadius); d > 0 {
		t.Fatal("the door spot is inside the house")
	}

	// Walking from the door spot toward the wall stops short of it.
	now := time.Now()
	r := &Resident{X: p.Door.X, Z: p.Door.Z}
	if !n.move(r, &pb.Move{X: float32(p.Door.X), Z: 4.1}, now) {
		t.Fatal("move toward the house was refused")
	}
	if !approx(r.Z, 4-CharacterRadius) {
		t.Fatalf("stopped at z %.3f, want %.3f", r.Z, 4-CharacterRadius)
	}
	// Jumping right through the house is refused.
	if n.move(r, &pb.Move{X: float32(p.Door.X), Z: 7.5}, now.Add(time.Second)) {
		t.Fatal("walked through the house")
	}
}
