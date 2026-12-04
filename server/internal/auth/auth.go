// Package auth signs players in from the credential in their Join message.
//
// Only development tokens exist so far. Username/password and Steam
// (Steamworks session tickets) are expected later as new credential cases.
package auth

import (
	"context"
	"errors"
	"strings"
	"unicode"
	"unicode/utf8"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
	"github.com/heyitsmdr/porchlight/server/internal/sim"
)

const (
	minDevToken = 32
	maxDevToken = 128
	maxName     = 24
	defaultName = "Neighbor"
)

// Errors shown to the player when sign-in fails.
var (
	ErrNoCredential = errors.New("sign-in needs a credential")
	ErrBadToken     = errors.New("that development token isn't valid")
)

// DevAccounts is the account storage dev sign-in needs.
type DevAccounts interface {
	DevSignIn(ctx context.Context, token, name string) (sim.Player, error)
}

// Dev signs players in with development tokens: whoever holds a token is
// that player. It is for local development only and must not be offered on
// a public server.
type Dev struct {
	Accounts DevAccounts
}

// SignIn checks the Join's credential and returns the player.
func (d Dev) SignIn(ctx context.Context, join *pb.Join) (sim.Player, error) {
	name := CleanName(join.PlayerName)
	switch c := join.Credential.(type) {
	case *pb.Join_DevToken:
		if n := len(c.DevToken); n < minDevToken || n > maxDevToken {
			return sim.Player{}, ErrBadToken
		}
		return d.Accounts.DevSignIn(ctx, c.DevToken, name)
	default:
		return sim.Player{}, ErrNoCredential
	}
}

// CleanName trims a display name, collapses inner whitespace, drops control
// characters and limits its length.
func CleanName(name string) string {
	name = strings.Join(strings.FieldsFunc(name, func(r rune) bool {
		return unicode.IsSpace(r) || unicode.IsControl(r)
	}), " ")
	if utf8.RuneCountInString(name) > maxName {
		name = strings.TrimSpace(string([]rune(name)[:maxName]))
	}
	if name == "" {
		return defaultName
	}
	return name
}
