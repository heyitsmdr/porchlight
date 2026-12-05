// Package sim holds the neighborhood simulation. It is the source of truth
// for game state; clients only send intents and render what it reports.
package sim

import (
	"errors"
	"fmt"
	"github.com/heyitsmdr/porchlight/server/internal/maps"
	"time"
)

// Stage is a crop's growth stage. A crop's stage is derived from the clock,
// so crops keep growing while nobody is connected.
type Stage int

const (
	StageNone Stage = iota
	StageSeed
	StageSprout
	StageGrowing
	StageRipe
)

func (s Stage) String() string {
	switch s {
	case StageNone:
		return "none"
	case StageSeed:
		return "seed"
	case StageSprout:
		return "sprout"
	case StageGrowing:
		return "growing"
	case StageRipe:
		return "ripe"
	}
	return fmt.Sprintf("Stage(%d)", int(s))
}

// Crop is something planted in a tile.
type Crop struct {
	Kind      string
	PlantedAt time.Time
	RipeAt    time.Time
}

// StageAt reports the crop's stage at the given time.
func (c *Crop) StageAt(now time.Time) Stage {
	if !now.Before(c.RipeAt) {
		return StageRipe
	}
	total := c.RipeAt.Sub(c.PlantedAt)
	if total <= 0 {
		return StageRipe
	}
	f := float64(now.Sub(c.PlantedAt)) / float64(total)
	switch {
	case f < 0.15:
		return StageSeed
	case f < 0.5:
		return StageSprout
	default:
		return StageGrowing
	}
}

// Tile is one square of soil on a plot.
type Tile struct {
	X, Y int
	Crop *Crop // nil when empty

	// reported is the stage clients were last told about, so Advance only
	// reports tiles whose stage actually changed.
	reported Stage
}

// Stage reports the tile's stage at the given time, StageNone if empty.
func (t *Tile) Stage(now time.Time) Stage {
	if t.Crop == nil {
		return StageNone
	}
	return t.Crop.StageAt(now)
}

// Errors returned for intents the rules reject.
var (
	ErrOutOfBounds    = errors.New("that tile is outside the plot")
	ErrOccupied       = errors.New("something is already planted there")
	ErrUnknownCrop    = errors.New("unknown crop")
	ErrNothingPlanted = errors.New("nothing is planted there")
	ErrNotRipe        = errors.New("that crop isn't ripe yet")
	ErrNoSuchPlot     = errors.New("there is no such plot")
	ErrNotYourPlot    = errors.New("that isn't your plot")
	ErrHouseTooBig    = errors.New("the plot doesn't have room for a house that size")
)

// Plot is a player's piece of land: a grid of soil tiles.
type Plot struct {
	ID     int // stable within its neighborhood, starting at 1
	Street int // street ID on the map
	Number int // house number on the street

	// Door is where the owner appears and uses their storage and mailbox, from the map.
	Door maps.Spot

	// HouseSize is the size class of the house on the plot. It never goes
	// past MaxHouse, the biggest the map gives the plot room for.
	HouseSize, MaxHouse maps.HouseSize

	// OwnerID is the player who lives here, empty while the plot is vacant.
	OwnerID   string
	OwnerName string

	Width, Height int
	Tiles         []Tile // row-major: index = y*Width + x

	// GrowTimes maps crop kinds to how long they take to ripen.
	GrowTimes map[string]time.Duration

	// How the mailbox looks to everyone, as last reported. Worked out from
	// the owner's mail and whereabouts, so it isn't saved.
	mailFlagUp, mailboxOpen bool
}

// NewPlot makes an empty plot.
func NewPlot(width, height int, growTimes map[string]time.Duration) *Plot {
	p := &Plot{Width: width, Height: height, GrowTimes: growTimes}
	p.Tiles = make([]Tile, width*height)
	for y := 0; y < height; y++ {
		for x := 0; x < width; x++ {
			p.Tiles[y*width+x] = Tile{X: x, Y: y}
		}
	}
	return p
}

// Tile returns the tile at x, y.
func (p *Plot) Tile(x, y int) (*Tile, error) {
	if x < 0 || y < 0 || x >= p.Width || y >= p.Height {
		return nil, ErrOutOfBounds
	}
	return &p.Tiles[y*p.Width+x], nil
}

// Plant puts a crop in an empty tile.
func (p *Plot) Plant(x, y int, kind string, now time.Time) (*Tile, error) {
	t, err := p.Tile(x, y)
	if err != nil {
		return nil, err
	}
	if t.Crop != nil {
		return nil, ErrOccupied
	}
	grow, ok := p.GrowTimes[kind]
	if !ok {
		return nil, fmt.Errorf("%w %q", ErrUnknownCrop, kind)
	}
	t.Crop = &Crop{Kind: kind, PlantedAt: now, RipeAt: now.Add(grow)}
	t.reported = t.Crop.StageAt(now)
	return t, nil
}

// Harvest removes a ripe crop and returns it.
func (p *Plot) Harvest(x, y int, now time.Time) (*Tile, Crop, error) {
	t, err := p.Tile(x, y)
	if err != nil {
		return nil, Crop{}, err
	}
	if t.Crop == nil {
		return nil, Crop{}, ErrNothingPlanted
	}
	if t.Crop.StageAt(now) != StageRipe {
		return nil, Crop{}, ErrNotRipe
	}
	c := *t.Crop
	t.Crop = nil
	t.reported = StageNone
	return t, c, nil
}

// Advance returns the tiles whose stage changed since they were last
// reported, and marks them reported.
func (p *Plot) Advance(now time.Time) []*Tile {
	var changed []*Tile
	for i := range p.Tiles {
		t := &p.Tiles[i]
		if s := t.Stage(now); s != t.reported {
			t.reported = s
			changed = append(changed, t)
		}
	}
	return changed
}
