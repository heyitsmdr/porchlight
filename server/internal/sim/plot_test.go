package sim

import (
	"errors"
	"testing"
	"time"
)

var t0 = time.Date(2026, 12, 4, 12, 0, 0, 0, time.UTC)

func newTestPlot() *Plot {
	return NewPlot(4, 3, map[string]time.Duration{"tomato": 100 * time.Second})
}

func TestCropStages(t *testing.T) {
	c := Crop{Kind: "tomato", PlantedAt: t0, RipeAt: t0.Add(100 * time.Second)}
	cases := []struct {
		after time.Duration
		want  Stage
	}{
		{0, StageSeed},
		{14 * time.Second, StageSeed},
		{15 * time.Second, StageSprout},
		{49 * time.Second, StageSprout},
		{50 * time.Second, StageGrowing},
		{99 * time.Second, StageGrowing},
		{100 * time.Second, StageRipe},
		{time.Hour, StageRipe},
	}
	for _, tc := range cases {
		if got := c.StageAt(t0.Add(tc.after)); got != tc.want {
			t.Errorf("after %v: got %v, want %v", tc.after, got, tc.want)
		}
	}
}

func TestPlantAndHarvest(t *testing.T) {
	p := newTestPlot()

	if _, err := p.Plant(1, 2, "tomato", t0); err != nil {
		t.Fatalf("plant: %v", err)
	}
	if _, err := p.Plant(1, 2, "tomato", t0); !errors.Is(err, ErrOccupied) {
		t.Errorf("planting twice: got %v, want ErrOccupied", err)
	}
	if _, _, err := p.Harvest(1, 2, t0.Add(50*time.Second)); !errors.Is(err, ErrNotRipe) {
		t.Errorf("early harvest: got %v, want ErrNotRipe", err)
	}
	_, c, err := p.Harvest(1, 2, t0.Add(100*time.Second))
	if err != nil {
		t.Fatalf("harvest: %v", err)
	}
	if c.Kind != "tomato" {
		t.Errorf("harvested %q, want tomato", c.Kind)
	}
	if _, _, err := p.Harvest(1, 2, t0.Add(101*time.Second)); !errors.Is(err, ErrNothingPlanted) {
		t.Errorf("harvest empty: got %v, want ErrNothingPlanted", err)
	}
}

func TestPlantRejectsBadInput(t *testing.T) {
	p := newTestPlot()
	if _, err := p.Plant(4, 0, "tomato", t0); !errors.Is(err, ErrOutOfBounds) {
		t.Errorf("x out of bounds: got %v", err)
	}
	if _, err := p.Plant(0, -1, "tomato", t0); !errors.Is(err, ErrOutOfBounds) {
		t.Errorf("y out of bounds: got %v", err)
	}
	if _, err := p.Plant(0, 0, "durian", t0); !errors.Is(err, ErrUnknownCrop) {
		t.Errorf("unknown crop: got %v", err)
	}
}

func TestAdvanceReportsOnlyStageChanges(t *testing.T) {
	p := newTestPlot()
	p.Plant(0, 0, "tomato", t0)

	if got := p.Advance(t0.Add(time.Second)); len(got) != 0 {
		t.Fatalf("no stage change yet, got %d tiles", len(got))
	}
	got := p.Advance(t0.Add(20 * time.Second))
	if len(got) != 1 || got[0].X != 0 || got[0].Y != 0 {
		t.Fatalf("want tile (0,0) reported once, got %v", got)
	}
	if got := p.Advance(t0.Add(21 * time.Second)); len(got) != 0 {
		t.Fatalf("already reported, got %d tiles", len(got))
	}
	// A long gap (nobody watching) jumps straight to ripe in one report.
	got = p.Advance(t0.Add(time.Hour))
	if len(got) != 1 || got[0].Stage(t0.Add(time.Hour)) != StageRipe {
		t.Fatalf("want one ripe report, got %v", got)
	}
}
