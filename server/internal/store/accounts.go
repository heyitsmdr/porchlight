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
	hash := hex.EncodeToString(sum[:])

	var p sim.Player
	err := s.tx(ctx, func(tx *sql.Tx) error {
		var stored string
		err := tx.QueryRowContext(ctx,
			`SELECT id, name FROM players WHERE dev_token_hash = ?`, hash).Scan(&p.ID, &stored)
		switch {
		case errors.Is(err, sql.ErrNoRows):
			p = sim.Player{ID: newID(), Name: name}
			_, err = tx.ExecContext(ctx,
				`INSERT INTO players (id, name, dev_token_hash, created_at_ms) VALUES (?, ?, ?, ?)`,
				p.ID, p.Name, hash, time.Now().UnixMilli())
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
