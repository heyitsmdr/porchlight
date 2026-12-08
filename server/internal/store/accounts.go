package store

import (
	"context"
	"crypto/rand"
	"crypto/sha256"
	"database/sql"
	"encoding/hex"
	"errors"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/sim"
)

// DevSignIn finds the account for a development token, creating one the
// first time a token is seen, and records the player's current name. Only
// a hash of the token is stored.
func (s *Store) DevSignIn(ctx context.Context, token, name string) (sim.Player, error) {
	sum := sha256.Sum256([]byte(token))
	return s.signIn(ctx, "dev_token_hash", hex.EncodeToString(sum[:]), name)
}

// SteamSignIn finds the account for a Steam ID (64-bit, in decimal) that
// Steam has already vouched for, creating one the first time, and records
// the player's current Steam name.
func (s *Store) SteamSignIn(ctx context.Context, steamID, name string) (sim.Player, error) {
	return s.signIn(ctx, "steam_id", steamID, name)
}

// signIn finds the player whose column (a fixed, unique column name) holds
// key, or creates one, and saves their name if it changed.
func (s *Store) signIn(ctx context.Context, column, key, name string) (sim.Player, error) {
	var p sim.Player
	err := s.tx(ctx, func(tx *sql.Tx) error {
		var stored string
		err := tx.QueryRowContext(ctx,
			`SELECT id, name FROM players WHERE `+column+` = ?`, key).Scan(&p.ID, &stored)
		switch {
		case errors.Is(err, sql.ErrNoRows):
			p = sim.Player{ID: newID(), Name: name}
			_, err = tx.ExecContext(ctx,
				`INSERT INTO players (id, name, `+column+`, created_at_ms) VALUES (?, ?, ?, ?)`,
				p.ID, p.Name, key, time.Now().UnixMilli())
			return err
		case err != nil:
			return err
		}
		p.Name = name
		if stored != name {
			_, err = tx.ExecContext(ctx, `UPDATE players SET name = ? WHERE id = ?`, name, p.ID)
		}
		return err
	})
	return p, err
}

// newID makes a random account ID.
func newID() string {
	var b [16]byte
	rand.Read(b[:])
	return hex.EncodeToString(b[:])
}
