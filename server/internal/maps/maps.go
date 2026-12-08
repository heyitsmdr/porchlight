// Package maps loads neighborhood maps: the gameplay data exported from a
// neighborhood's Unity scene (see client/Assets/Porchlight/Scripts/Maps and
// the maps/ folder at the top of the repository).
//
// A map is the fixed shape of a kind of neighborhood: where its plots are,
// their addresses, where players can walk and where its shops stand. Many
// neighborhoods can use the same map. What changes (who lives where, crops,
// street names) belongs to each neighborhood, not to the map.
package maps

import (
	"bytes"
	"crypto/sha256"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"math"
	"os"
	"path/filepath"
)

// Format is the version of the map file layout this package reads.
const Format = 5

// Map is one exported neighborhood map.
type Map struct {
	Format int `json:"format"`
	// Name is the Unity scene the map was exported from. Clients load the
	// scene by this name.
	Name    string   `json:"name"`
	Bounds  Rect     `json:"bounds"`
	Streets []Street `json:"streets"`
	Plots   []Plot   `json:"plots"`
	Shops   []Shop   `json:"shops"`
	// Buildings are the town's buildings that anyone can walk into, such
	// as the post office.
	Buildings []Building `json:"buildings"`
	// Obstacles are the solid props the scene places, such as street
	// lamps and shop stands. Houses and mailboxes belong to plots, so the
	// server adds them itself.
	Obstacles []Obstacle `json:"obstacles"`

	// Version is a hash of the file, so a client can tell when its scene
	// and the server's map disagree. Not part of the file.
	Version string `json:"-"`
}

// Rect is an axis-aligned area on the ground. X and Z are its minimum corner.
type Rect struct {
	X     float64 `json:"x"`
	Z     float64 `json:"z"`
	Width float64 `json:"width"`
	Depth float64 `json:"depth"`
}

// Street is one of the map's streets. The map numbers them; Name is only
// the name a new neighborhood starts with.
type Street struct {
	ID   int    `json:"id"`
	Name string `json:"name"`
}

// Plot is one plot on the map. Its address, Street and House, is how a
// neighborhood's saved plots find their place on the map, so the plot can
// move in the scene without losing its residents.
//
// The whole plot is a grid of 1 m cells. Cell x runs across the plot, from
// the house's left as you look out of its front door (so from the right as
// you face it from the street); cell y runs from the street back. The house's front wall is FrontYard rows back, centred
// across the plot.
type Plot struct {
	Street  int  `json:"street"`
	House   int  `json:"house"`
	Door    Spot `json:"door"`    // where the owner appears, on the front walk
	Mailbox Spot `json:"mailbox"` // the mailbox beside the walk
	// Lot is the plot's grid in cells. Its width is even, so the house and
	// the front walk sit centred on cell edges.
	Lot       Size `json:"lot"`
	FrontYard int  `json:"frontYard"` // rows of cells between the street edge and the house
	// Soil is the garden box a new plot starts with, one box over all its
	// cells. Empty (no width or depth) means the plot starts with none.
	Soil Cells `json:"soil"`
	// MaxHouse is the biggest house the plot has room for.
	MaxHouse HouseSize `json:"maxHouse"`
}

// Size is a width and depth in cells.
type Size struct {
	Width int `json:"width"`
	Depth int `json:"depth"`
}

// Cells is a rectangle of cells on a plot's grid: X and Y are its first
// cell, Width and Depth how many it covers.
type Cells struct {
	X     int `json:"x"`
	Y     int `json:"y"`
	Width int `json:"width"`
	Depth int `json:"depth"`
}

// Contains reports whether the cell x, y is inside c.
func (c Cells) Contains(x, y int) bool {
	return x >= c.X && y >= c.Y && x < c.X+c.Width && y < c.Y+c.Depth
}

// Overlaps reports whether c and o share a cell.
func (c Cells) Overlaps(o Cells) bool {
	return c.X < o.X+o.Width && o.X < c.X+c.Width && c.Y < o.Y+o.Depth && o.Y < c.Y+c.Depth
}

// Empty reports whether c covers no cells.
func (c Cells) Empty() bool { return c.Width <= 0 || c.Depth <= 0 }

// Inside reports whether every cell of c is within a grid of size s.
func (c Cells) Inside(s Size) bool {
	return c.X >= 0 && c.Y >= 0 && c.Width > 0 && c.Depth > 0 && c.X+c.Width <= s.Width && c.Y+c.Depth <= s.Depth
}

// HouseCells are the cells a house of the given size covers on the plot.
func (p Plot) HouseCells(size HouseSize) Cells {
	f := size.Footprint()
	return Cells{X: (p.Lot.Width - f.Width) / 2, Y: p.FrontYard, Width: f.Width, Depth: f.Depth}
}

// WalkCells are the front walk from the street to the door: two cells
// wide, centred, through the front yard. They stay clear.
func (p Plot) WalkCells() Cells {
	return Cells{X: p.Lot.Width/2 - 1, Y: 0, Width: 2, Depth: p.FrontYard}
}

// HouseSize is a house's size class. Each plot allows houses up to one.
type HouseSize string

// The house size classes, smallest first. New players start in a small house.
const (
	HouseS  HouseSize = "S"
	HouseM  HouseSize = "M"
	HouseL  HouseSize = "L"
	HouseXL HouseSize = "XL" // a mansion
)

// HouseSizes lists the size classes, smallest first.
var HouseSizes = []HouseSize{HouseS, HouseM, HouseL, HouseXL}

// Rank is the size class's place in HouseSizes, or -1 if it isn't one.
func (h HouseSize) Rank() int {
	for i, s := range HouseSizes {
		if s == h {
			return i
		}
	}
	return -1
}

// Valid reports whether h is a known size class.
func (h HouseSize) Valid() bool { return h.Rank() >= 0 }

// Footprint is the room a house of this size takes, in cells: width
// across the front and depth back from the front wall. Widths are even so
// houses centre on the plot's grid. Keep in step with HouseSizes.Footprint
// in the client.
func (h HouseSize) Footprint() Size {
	switch h {
	case HouseS:
		return Size{4, 3}
	case HouseM:
		return Size{6, 4}
	case HouseL:
		return Size{8, 5}
	}
	return Size{12, 7}
}

// Fits reports whether a house of size h is allowed where houses up to max are.
func (h HouseSize) Fits(max HouseSize) bool { return h.Valid() && h.Rank() <= max.Rank() }

// Spot is a position on the ground and the way it faces, in degrees
// clockwise from +Z (Unity's yaw).
type Spot struct {
	X       float64 `json:"x"`
	Z       float64 `json:"z"`
	Heading float64 `json:"heading"`
}

// Shop is where an NPC shop stands. Its ID says which shop it is; the
// server decides what it sells.
type Shop struct {
	ID string  `json:"id"`
	X  float64 `json:"x"`
	Z  float64 `json:"z"`
}

// Building is a town building on the map that anyone can walk into, such
// as the post office. Its ID says which building it is; the server names
// it and decides what happens inside.
type Building struct {
	ID string `json:"id"`
	// Front is the middle of the front wall, facing out of the front door.
	Front Spot `json:"front"`
	// Door is where players stand to go in, and come back out.
	Door Spot `json:"door"`
	// Width is across the front and Depth back from the front wall, in metres.
	Width float64 `json:"width"`
	Depth float64 `json:"depth"`
}

// Obstacle is a solid shape on the ground that characters can't walk
// through: a circle when Radius is set, otherwise a box HalfWidth across
// and HalfDepth along its Heading (degrees clockwise from +Z).
type Obstacle struct {
	X         float64 `json:"x"`
	Z         float64 `json:"z"`
	Radius    float64 `json:"radius"`
	HalfWidth float64 `json:"halfWidth"`
	HalfDepth float64 `json:"halfDepth"`
	Heading   float64 `json:"heading"`
}

// Load reads a map file.
func Load(path string) (*Map, error) {
	data, err := os.ReadFile(path)
	if err != nil {
		return nil, err
	}
	var m Map
	if err := json.Unmarshal(data, &m); err != nil {
		return nil, fmt.Errorf("map %s: %w", path, err)
	}
	// Hash with Unix line endings, as the client does, so a checkout that
	// turned them into CRLF still matches.
	sum := sha256.Sum256(bytes.ReplaceAll(data, []byte("\r\n"), []byte("\n")))
	m.Version = hex.EncodeToString(sum[:])[:12]
	if err := m.Validate(); err != nil {
		return nil, fmt.Errorf("map %s: %w", path, err)
	}
	return &m, nil
}

// LoadNamed reads the map called name from dir (dir/<name>.json).
func LoadNamed(dir, name string) (*Map, error) {
	return Load(filepath.Join(dir, name+".json"))
}

// Validate checks the map is usable: it has plots, every address is
// unique and on a known street, and every garden has room.
func (m *Map) Validate() error {
	if m.Format != Format {
		return fmt.Errorf("format %d, want %d; re-export the map", m.Format, Format)
	}
	if m.Name == "" {
		return errors.New("no name")
	}
	if m.Bounds.Width <= 0 || m.Bounds.Depth <= 0 {
		return errors.New("no walkable area")
	}
	streets := map[int]bool{}
	for _, s := range m.Streets {
		if s.ID <= 0 {
			return fmt.Errorf("street IDs start at 1, got %d", s.ID)
		}
		if streets[s.ID] {
			return fmt.Errorf("street %d is listed twice", s.ID)
		}
		streets[s.ID] = true
	}
	if len(m.Plots) == 0 {
		return errors.New("no plots")
	}
	for i, o := range m.Obstacles {
		if o.Radius <= 0 && (o.HalfWidth <= 0 || o.HalfDepth <= 0) {
			return fmt.Errorf("obstacle %d at %.2f, %.2f has no size", i+1, o.X, o.Z)
		}
	}
	buildings := map[string]bool{}
	for _, b := range m.Buildings {
		if b.ID == "" {
			return errors.New("a building has no ID")
		}
		if buildings[b.ID] {
			return fmt.Errorf("building %q is placed twice", b.ID)
		}
		buildings[b.ID] = true
		if b.Width <= 0 || b.Depth <= 0 {
			return fmt.Errorf("building %q has no size", b.ID)
		}
	}
	seen := map[[2]int]bool{}
	for _, p := range m.Plots {
		if !streets[p.Street] {
			return fmt.Errorf("plot %d is on street %d, which the map doesn't have", p.House, p.Street)
		}
		if p.House <= 0 {
			return fmt.Errorf("street %d has a plot numbered %d; house numbers start at 1", p.Street, p.House)
		}
		key := [2]int{p.Street, p.House}
		if seen[key] {
			return fmt.Errorf("two plots are numbered %d on street %d", p.House, p.Street)
		}
		seen[key] = true
		if err := p.validateGrid(); err != nil {
			return fmt.Errorf("plot %d on street %d: %w", p.House, p.Street, err)
		}
	}
	return nil
}

func (p Plot) validateGrid() error {
	if !p.MaxHouse.Valid() {
		return fmt.Errorf("allows houses up to %q, which isn't a house size", p.MaxHouse)
	}
	if p.Lot.Width <= 0 || p.Lot.Depth <= 0 || p.Lot.Width%2 != 0 {
		return fmt.Errorf("the lot is %d by %d cells; it needs an even width", p.Lot.Width, p.Lot.Depth)
	}
	if p.FrontYard < 1 {
		return errors.New("the front yard needs at least one row")
	}
	if !p.HouseCells(p.MaxHouse).Inside(p.Lot) {
		return fmt.Errorf("a size %s house doesn't fit on the lot", p.MaxHouse)
	}
	if p.Soil.Empty() {
		return nil // the plot starts bare
	}
	if !p.Soil.Inside(p.Lot) {
		return errors.New("the starting soil bed is off the lot")
	}
	if p.Soil.Overlaps(p.HouseCells(p.MaxHouse)) || p.Soil.Overlaps(p.WalkCells()) {
		return errors.New("the starting soil bed is under the house or the front walk")
	}
	return nil
}

// Street returns the street with an ID, or nil.
func (m *Map) Street(id int) *Street {
	for i := range m.Streets {
		if m.Streets[i].ID == id {
			return &m.Streets[i]
		}
	}
	return nil
}

// OneStreet makes a plain map of one straight street, for tests and tools:
// plots alternate sides in pairs along x, odd numbers north (+z) and even
// numbers south, with a produce stand past the east end. Every plot is 12
// cells wide, allows houses up to M, and starts with a soilWidth by
// soilDepth bed one row behind the biggest house (none when either is 0).
func OneStreet(name string, plots, soilWidth, soilDepth int) *Map {
	const lot = 12.0
	m := &Map{Format: Format, Name: "OneStreet", Streets: []Street{{ID: 1, Name: name}}, Version: "test"}
	pairs := (plots + 1) / 2
	for i := 0; i < plots; i++ {
		x := (float64(i/2) - float64(pairs-1)/2) * lot
		door := Spot{X: x, Z: 3, Heading: 180}
		if i%2 == 1 {
			door = Spot{X: x, Z: -3, Heading: 0}
		}
		// The mailbox stands beside the walk, as PlotMarker.MailboxLocal puts it.
		fx, fz := math.Sin(door.Heading*math.Pi/180), math.Cos(door.Heading*math.Pi/180)
		mailbox := Spot{X: door.X - 0.9*fz + 0.2*fx, Z: door.Z + 0.9*fx + 0.2*fz, Heading: door.Heading}
		m.Plots = append(m.Plots, Plot{
			Street: 1, House: i + 1, Door: door, Mailbox: mailbox,
			Lot:       Size{Width: 12, Depth: 8 + soilDepth},
			FrontYard: 2,
			Soil:      Cells{X: (12 - soilWidth) / 2, Y: 7, Width: soilWidth, Depth: soilDepth},
			MaxHouse:  HouseM,
		})
	}
	half := float64(pairs) * lot / 2
	m.Shops = []Shop{{ID: "produce-stand", X: half + 4, Z: 0}}
	m.Bounds = Rect{X: -half - 2, Z: -20, Width: 2*half + 10, Depth: 40}
	return m
}
