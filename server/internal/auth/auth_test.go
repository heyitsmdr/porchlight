package auth

import "testing"

func TestCleanName(t *testing.T) {
	cases := map[string]string{
		"  Alice  ":                    "Alice",
		"Mary\t\n  Jane":               "Mary Jane",
		"":                             defaultName,
		"\x00\x01":                     defaultName,
		"abcdefghijklmnopqrstuvwxyz12": "abcdefghijklmnopqrstuvwx",
	}
	for in, want := range cases {
		if got := CleanName(in); got != want {
			t.Errorf("CleanName(%q) = %q, want %q", in, got, want)
		}
	}
}
