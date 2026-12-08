package maps

import (
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestLoadAndVersion(t *testing.T) {
	dir := t.TempDir()
	path := filepath.Join(dir, "Test.json")
	data := `{"format":5,"name":"Test","bounds":{"x":0,"z":0,"width":10,"depth":10},
		"streets":[{"id":1,"name":"Elm Street"}],
		"plots":[{"street":1,"house":1,"door":{"x":1,"z":2,"heading":180},"lot":{"width":14,"depth":20},"frontYard":2,"soil":{"x":3,"y":10,"width":8,"depth":6},"maxHouse":"XL"}],
		"shops":[{"id":"produce-stand","x":5,"z":5}],
		"buildings":[{"id":"post-office","front":{"x":8,"z":2,"heading":270},"door":{"x":7,"z":2,"heading":270},"width":10,"depth":8}]}`
	if err := os.WriteFile(path, []byte(data), 0o644); err != nil {
		t.Fatal(err)
	}
	m, err := LoadNamed(dir, "Test")
	if err != nil {
		t.Fatal(err)
	}
	if m.Plots[0].Door.Heading != 180 || m.Plots[0].Soil.Width != 8 || m.Plots[0].Lot.Depth != 20 || m.Plots[0].MaxHouse != HouseXL || len(m.Version) != 12 ||
		len(m.Buildings) != 1 || m.Buildings[0].Door.X != 7 || m.Buildings[0].Width != 10 {
		t.Fatalf("bad map: %+v", m)
	}
}

func TestValidate(t *testing.T) {
	cases := map[string]func(*Map){
		"format":          func(m *Map) { m.Format = 99 },
		"no plots":        func(m *Map) { m.Plots = nil },
		"two plots":       func(m *Map) { m.Plots[1].House = m.Plots[0].House },
		"doesn't have":    func(m *Map) { m.Plots[0].Street = 7 },
		"even width":      func(m *Map) { m.Plots[0].Lot.Width = 11 },
		"doesn't fit":     func(m *Map) { m.Plots[0].Lot.Depth = 5 },
		"front yard":      func(m *Map) { m.Plots[0].FrontYard = 0 },
		"off the lot":     func(m *Map) { m.Plots[0].Soil.X = 10 },
		"under the house": func(m *Map) { m.Plots[0].Soil.Y = 4 },
		"walkable":        func(m *Map) { m.Bounds.Width = 0 },
		"start at 1":      func(m *Map) { m.Plots[0].House = 0 },
		"listed twice":    func(m *Map) { m.Streets = append(m.Streets, m.Streets[0]) },
		"house size":      func(m *Map) { m.Plots[0].MaxHouse = "XXL" },
		"has no size":     func(m *Map) { m.Buildings = []Building{{ID: "post-office"}} },
		"placed twice": func(m *Map) {
			b := Building{ID: "post-office", Width: 1, Depth: 1}
			m.Buildings = []Building{b, b}
		},
	}
	if err := OneStreet("Elm Street", 4, 0, 0).Validate(); err != nil {
		t.Fatalf("a plot with no starting soil should be valid: %v", err)
	}
	if err := OneStreet("Elm Street", 4, 8, 6).Validate(); err != nil {
		t.Fatalf("OneStreet should be valid: %v", err)
	}
	for want, breakIt := range cases {
		m := OneStreet("Elm Street", 4, 8, 6)
		breakIt(m)
		if err := m.Validate(); err == nil || !strings.Contains(err.Error(), want) {
			t.Errorf("%s: got %v", want, err)
		}
	}
}

func TestHouseSizeFits(t *testing.T) {
	cases := []struct {
		h, max HouseSize
		want   bool
	}{
		{HouseS, HouseM, true},
		{HouseM, HouseM, true},
		{HouseL, HouseM, false},
		{HouseXL, HouseXL, true},
		{"", HouseXL, false},
		{"XXL", HouseXL, false},
	}
	for _, c := range cases {
		if got := c.h.Fits(c.max); got != c.want {
			t.Errorf("%q fits %q: got %v, want %v", c.h, c.max, got, c.want)
		}
	}
}

func TestPlotCells(t *testing.T) {
	p := OneStreet("Elm Street", 1, 8, 6).Plots[0]
	if got := p.HouseCells(HouseS); got != (Cells{X: 4, Y: 2, Width: 4, Depth: 3}) {
		t.Errorf("S house cells %+v", got)
	}
	if got := p.HouseCells(HouseM); got != (Cells{X: 3, Y: 2, Width: 6, Depth: 4}) {
		t.Errorf("M house cells %+v", got)
	}
	if got := p.WalkCells(); got != (Cells{X: 5, Y: 0, Width: 2, Depth: 2}) {
		t.Errorf("walk cells %+v", got)
	}
	if !p.Soil.Contains(2, 7) || p.Soil.Contains(1, 7) || p.Soil.Contains(2, 13) {
		t.Errorf("soil %+v", p.Soil)
	}
}
