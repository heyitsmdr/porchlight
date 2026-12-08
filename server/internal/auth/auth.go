// Package auth signs players in from the credential in their Join message:
// a Steam Web API ticket, or a development token on servers that allow
// them.
package auth

import (
	"context"
	"errors"
	"log/slog"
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

// Errors shown to the player when sign-in fails. The gateway sends the
// error's text to the client, so details go to the log instead.
var (
	ErrNoCredential = errors.New("sign-in needs a credential")
	ErrBadToken     = errors.New("that development token isn't valid")
	ErrDevOff       = errors.New("this server only takes Steam sign-in")
	ErrSteamOff     = errors.New("this server doesn't take Steam sign-in yet")
	ErrSteamRefused = errors.New("Steam couldn't confirm who you are. Try restarting Steam")
	ErrSteamDown    = errors.New("couldn't reach Steam to sign you in. Try again in a moment")
)

// Accounts is the account storage sign-in needs.
type Accounts interface {
	DevSignIn(ctx context.Context, token, name string) (sim.Player, error)
	SteamSignIn(ctx context.Context, steamID, name string) (sim.Player, error)
}

// Service signs players in.
type Service struct {
	Accounts Accounts

	// AllowDev lets development tokens sign in: whoever holds a token is
	// that player. Only for local development; never on a public server.
	AllowDev bool

	// Steam checks Steam tickets; nil turns Steam sign-in off.
	Steam *Steam

	Log *slog.Logger // nil means slog.Default()
}

// SignIn checks the Join's credential and returns the player.
func (s Service) SignIn(ctx context.Context, join *pb.Join) (sim.Player, error) {
	switch c := join.Credential.(type) {
	case *pb.Join_DevToken:
		if !s.AllowDev {
			return sim.Player{}, ErrDevOff
		}
		if n := len(c.DevToken); n < minDevToken || n > maxDevToken {
			return sim.Player{}, ErrBadToken
		}
		return s.Accounts.DevSignIn(ctx, c.DevToken, CleanName(join.PlayerName))
	case *pb.Join_SteamTicket:
		return s.steamSignIn(ctx, c.SteamTicket, join.PlayerName)
	default:
		return sim.Player{}, ErrNoCredential
	}
}

// steamSignIn checks a ticket with Steam. The player's name is their Steam
// name; the one the client sent (also read from Steam, on their machine)
// is only used if Steam's Web API couldn't be asked for it.
func (s Service) steamSignIn(ctx context.Context, ticket, clientName string) (sim.Player, error) {
	if s.Steam == nil {
		return sim.Player{}, ErrSteamOff
	}
	log := s.Log
	if log == nil {
		log = slog.Default()
	}
	user, err := s.Steam.Verify(ctx, ticket)
	switch {
	case user.SteamID == "" && errors.Is(err, errSteamTicket):
		log.Info("steam ticket refused", "err", err)
		return sim.Player{}, ErrSteamRefused
	case user.SteamID == "":
		log.Warn("steam sign-in failed", "err", err)
		return sim.Player{}, ErrSteamDown
	case err != nil:
		log.Warn("steam name lookup failed; using the client's", "steam_id", user.SteamID, "err", err)
	}
	name := user.Name
	if strings.TrimSpace(name) == "" {
		name = clientName
	}
	return s.Accounts.SteamSignIn(ctx, user.SteamID, CleanName(name))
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
