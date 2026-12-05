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
	"os"
	"path/filepath"
)

// Format is the version of the map file layout this package reads.
const Format = 2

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
type Plot struct {
	Street  int    `json:"street"`
	House   int    `json:"house"`
	Door    Spot   `json:"door"`    // where the owner appears, on the front path
	Mailbox Spot   `json:"mailbox"` // the mailbox beside the path
	Garden  Garden `json:"garden"`
	// MaxHouse is the biggest house the plot has room for.
	MaxHouse HouseSize `json:"maxHouse"`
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

// Fits reports whether a house of size h is allowed where houses up to max are.
func (h HouseSize) Fits(max HouseSize) bool { return h.Valid() && h.Rank() <= max.Rank() }

// Spot is a position on the ground and the way it faces, in degrees
// clockwise from +Z (Unity's yaw).
type Spot struct {
	X       float64 `json:"x"`
	Z       float64 `json:"z"`
	Heading float64 `json:"heading"`
}

// Garden is the size of a plot's garden in tiles.
type Garden struct {
	Width  int `json:"width"`
	Height int `json:"height"`
}

// Shop is where an NPC shop stands. Its ID says which shop it is; the
// server decides what it sells.
type Shop struct {
	ID string  `json:"id"`
	X  float64 `json:"x"`
	Z  float64 `json:"z"`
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
		if p.Garden.Width <= 0 || p.Garden.Height <= 0 {
			return fmt.Errorf("plot %d on street %d has no garden", p.House, p.Street)
		}
		if !p.MaxHouse.Valid() {
			return fmt.Errorf("plot %d on street %d allows houses up to %q, which isn't a house size", p.House, p.Street, p.MaxHouse)
		}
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
// numbers south, with a produce stand past the east end. Every plot allows houses up to M.
func OneStreet(name string, plots, gardenWidth, gardenHeight int) *Map {
	const lot = 12.0
	m := &Map{Format: Format, Name: "OneStreet", Streets: []Street{{ID: 1, Name: name}}, Version: "test"}
	pairs := (plots + 1) / 2
	for i := 0; i < plots; i++ {
		x := (float64(i/2) - float64(pairs-1)/2) * lot
		door := Spot{X: x, Z: 3, Heading: 180}
		if i%2 == 1 {
			door = Spot{X: x, Z: -3, Heading: 0}
		}
		mailbox := door
		m.Plots = append(m.Plots, Plot{
			Street: 1, House: i + 1, Door: door, Mailbox: mailbox,
			Garden:   Garden{Width: gardenWidth, Height: gardenHeight},
			MaxHouse: HouseM,
		})
	}
	half := float64(pairs) * lot / 2
	m.Shops = []Shop{{ID: "produce-stand", X: half + 4, Z: 0}}
	m.Bounds = Rect{X: -half - 2, Z: -20, Width: 2*half + 10, Depth: 40}
	return m
}
