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
	data := `{"format":2,"name":"Test","bounds":{"x":0,"z":0,"width":10,"depth":10},
		"streets":[{"id":1,"name":"Elm Street"}],
		"plots":[{"street":1,"house":1,"door":{"x":1,"z":2,"heading":180},"garden":{"width":8,"height":6},"maxHouse":"XL"}],
		"shops":[{"id":"produce-stand","x":5,"z":5}]}`
	if err := os.WriteFile(path, []byte(data), 0o644); err != nil {
		t.Fatal(err)
	}
	m, err := LoadNamed(dir, "Test")
	if err != nil {
		t.Fatal(err)
	}
	if m.Plots[0].Door.Heading != 180 || m.Plots[0].Garden.Width != 8 || m.Plots[0].MaxHouse != HouseXL || len(m.Version) != 12 {
		t.Fatalf("bad map: %+v", m)
	}
}

func TestValidate(t *testing.T) {
	cases := map[string]func(*Map){
		"format":       func(m *Map) { m.Format = 99 },
		"no plots":     func(m *Map) { m.Plots = nil },
		"two plots":    func(m *Map) { m.Plots[1].House = m.Plots[0].House },
		"doesn't have": func(m *Map) { m.Plots[0].Street = 7 },
		"no garden":    func(m *Map) { m.Plots[0].Garden.Width = 0 },
		"walkable":     func(m *Map) { m.Bounds.Width = 0 },
		"start at 1":   func(m *Map) { m.Plots[0].House = 0 },
		"listed twice": func(m *Map) { m.Streets = append(m.Streets, m.Streets[0]) },
		"house size":   func(m *Map) { m.Plots[0].MaxHouse = "XXL" },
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
