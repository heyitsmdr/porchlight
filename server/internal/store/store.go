// Package store keeps accounts and neighborhood state in SQL storage.
//
// It uses SQLite for now, through database/sql and the pure-Go
// modernc.org/sqlite driver, so no C compiler is needed. The SQL sticks to
// what SQLite and PostgreSQL share (ON CONFLICT upserts, no SQLite-only
// types) so a later move to Postgres is mostly a driver change plus
// switching ? placeholders to $1.
package store

import (
	"context"
	"database/sql"
	"errors"
	"fmt"
	"net/url"

	_ "modernc.org/sqlite"
)

// ErrNotFound is returned when a requested record doesn't exist.
var ErrNotFound = errors.New("not found")

// Store is a handle to the database. It is safe for concurrent use.
type Store struct {
	db *sql.DB
}

// Open opens (creating if needed) the SQLite database at path and brings
// its schema up to date.
func Open(ctx context.Context, path string) (*Store, error) {
	q := url.Values{}
	q.Add("_pragma", "foreign_keys(1)")
	q.Add("_pragma", "journal_mode(WAL)")
	q.Add("_pragma", "busy_timeout(5000)")
	db, err := sql.Open("sqlite", "file:"+path+"?"+q.Encode())
	if err != nil {
		return nil, err
	}
	// SQLite allows one writer at a time. A single connection keeps writes
	// from ever contending, and this server's load is tiny.
	db.SetMaxOpenConns(1)
	s := &Store{db: db}
	if err := s.migrate(ctx); err != nil {
		db.Close()
		return nil, fmt.Errorf("migrate %s: %w", path, err)
	}
	return s, nil
}

// Close closes the database.
func (s *Store) Close() error { return s.db.Close() }

// migrations are applied in order, each once. Never edit one that has
// shipped; add a new one instead.
var migrations = [][]string{
	1: {
		`CREATE TABLE players (
			id             TEXT PRIMARY KEY,
			name           TEXT NOT NULL,
			dev_token_hash TEXT UNIQUE,
			created_at_ms  BIGINT NOT NULL
		)`,
		`CREATE TABLE neighborhoods (
			id            TEXT PRIMARY KEY,
			street_name   TEXT NOT NULL,
			plot_width    INTEGER NOT NULL,
			plot_height   INTEGER NOT NULL,
			created_at_ms BIGINT NOT NULL
		)`,
		`CREATE TABLE plots (
			neighborhood_id TEXT NOT NULL REFERENCES neighborhoods(id),
			id              INTEGER NOT NULL,
			house_number    INTEGER NOT NULL,
			owner_id        TEXT REFERENCES players(id),
			PRIMARY KEY (neighborhood_id, id)
		)`,
		`CREATE TABLE crops (
			neighborhood_id TEXT NOT NULL,
			plot_id         INTEGER NOT NULL,
			x               INTEGER NOT NULL,
			y               INTEGER NOT NULL,
			kind            TEXT NOT NULL,
			planted_at_ms   BIGINT NOT NULL,
			ripe_at_ms      BIGINT NOT NULL,
			PRIMARY KEY (neighborhood_id, plot_id, x, y),
			FOREIGN KEY (neighborhood_id, plot_id) REFERENCES plots(neighborhood_id, id)
		)`,
	},
	2: {
		// Where each resident's character was last, so they come back to it.
		`CREATE TABLE residents (
			neighborhood_id TEXT NOT NULL REFERENCES neighborhoods(id),
			player_id       TEXT NOT NULL REFERENCES players(id),
			x               DOUBLE PRECISION NOT NULL,
			z               DOUBLE PRECISION NOT NULL,
			heading         DOUBLE PRECISION NOT NULL,
			PRIMARY KEY (neighborhood_id, player_id)
		)`,
	},
	3: {
		// Coins, rent, inventories and the town treasury.
		`ALTER TABLE neighborhoods ADD COLUMN treasury BIGINT NOT NULL DEFAULT 0`,
		`CREATE TABLE wallets (
			player_id    TEXT PRIMARY KEY REFERENCES players(id),
			balance      BIGINT NOT NULL,
			rent_owed    BIGINT NOT NULL DEFAULT 0,
			next_rent_ms BIGINT NOT NULL
		)`,
		// Append-only: every coin in or out of a wallet.
		`CREATE TABLE wallet_journal (
			id           BIGINT PRIMARY KEY,
			player_id    TEXT NOT NULL REFERENCES players(id),
			at_ms        BIGINT NOT NULL,
			kind         TEXT NOT NULL,
			amount       BIGINT NOT NULL,
			balance      BIGINT NOT NULL,
			description  TEXT NOT NULL,
			counterparty TEXT NOT NULL,
			type_id      TEXT NOT NULL DEFAULT '',
			quantity     BIGINT NOT NULL DEFAULT 0,
			unit_price   BIGINT NOT NULL DEFAULT 0
		)`,
		`CREATE INDEX wallet_journal_player ON wallet_journal (player_id, id)`,
		`CREATE TABLE containers (
			id       BIGINT PRIMARY KEY,
			owner_id TEXT NOT NULL REFERENCES players(id),
			kind     TEXT NOT NULL
		)`,
		`CREATE TABLE items (
			id           BIGINT PRIMARY KEY,
			owner_id     TEXT NOT NULL REFERENCES players(id),
			container_id BIGINT NOT NULL REFERENCES containers(id),
			type_id      TEXT NOT NULL,
			quantity     BIGINT NOT NULL CHECK (quantity > 0)
		)`,
		`CREATE INDEX items_container ON items (container_id)`,
	},
	4: {
		// Mail on its way or in a mailbox. from_id is NULL for town letters.
		`CREATE TABLE letters (
			id              BIGINT PRIMARY KEY,
			neighborhood_id TEXT NOT NULL REFERENCES neighborhoods(id),
			kind            TEXT NOT NULL,
			from_id         TEXT REFERENCES players(id),
			from_name       TEXT NOT NULL,
			from_address    TEXT NOT NULL,
			to_id           TEXT NOT NULL REFERENCES players(id),
			body            TEXT NOT NULL,
			sent_at_ms      BIGINT NOT NULL,
			deliver_at_ms   BIGINT NOT NULL,
			is_read         BOOLEAN NOT NULL
		)`,
		`CREATE INDEX letters_neighborhood ON letters (neighborhood_id)`,
		// Items attached to a letter, in the order they were attached.
		`CREATE TABLE letter_items (
			letter_id BIGINT NOT NULL REFERENCES letters(id),
			position  INTEGER NOT NULL,
			type_id   TEXT NOT NULL,
			quantity  BIGINT NOT NULL CHECK (quantity > 0),
			PRIMARY KEY (letter_id, position)
		)`,
	},
	5: {
		// Neighborhoods are laid out on maps exported from Unity scenes.
		// Every neighborhood so far used the prototype street, now the
		// ElmStreet map, with all its plots on street 1. street_name,
		// plot_width and plot_height are no longer read.
		`ALTER TABLE neighborhoods ADD COLUMN map TEXT NOT NULL DEFAULT 'ElmStreet'`,
		`ALTER TABLE plots ADD COLUMN street INTEGER NOT NULL DEFAULT 1`,
		`CREATE TABLE streets (
			neighborhood_id TEXT NOT NULL REFERENCES neighborhoods(id),
			id              INTEGER NOT NULL,
			name            TEXT NOT NULL,
			PRIMARY KEY (neighborhood_id, id)
		)`,
		`INSERT INTO streets (neighborhood_id, id, name) SELECT id, 1, street_name FROM neighborhoods`,
	},
	6: {
		// The size class of each plot's house. Every house so far is small.
		`ALTER TABLE plots ADD COLUMN house_size TEXT NOT NULL DEFAULT 'S'`,
	},
	7: {
		// Plots became a grid of cells with soil placed on some. grid is 0
		// for plots saved before, whose crops count from their garden's
		// corner; the server moves them onto the grid when it loads them.
		`ALTER TABLE plots ADD COLUMN grid INTEGER NOT NULL DEFAULT 0`,
		`CREATE TABLE soil (
			neighborhood_id TEXT NOT NULL,
			plot_id         INTEGER NOT NULL,
			x               INTEGER NOT NULL,
			y               INTEGER NOT NULL,
			PRIMARY KEY (neighborhood_id, plot_id, x, y),
			FOREIGN KEY (neighborhood_id, plot_id) REFERENCES plots(neighborhood_id, id)
		)`,
	},
	8: {
		// The plot whose house each resident is in, or 0 when they are out,
		// so a player who signs out inside signs back in inside.
		`ALTER TABLE residents ADD COLUMN inside_plot INTEGER NOT NULL DEFAULT 0`,
	},
	9: {
		// Steam sign-in: the player's 64-bit Steam ID, in decimal. NULL for
		// development accounts.
		`ALTER TABLE players ADD COLUMN steam_id TEXT`,
		`CREATE UNIQUE INDEX players_steam_id ON players (steam_id)`,
	},
	10: {
		// The town building each resident is in (such as the post office),
		// or empty, like inside_plot for houses.
		`ALTER TABLE residents ADD COLUMN inside_building TEXT NOT NULL DEFAULT ''`,
	},
}

func (s *Store) migrate(ctx context.Context) error {
	if _, err := s.db.ExecContext(ctx,
		`CREATE TABLE IF NOT EXISTS schema_migrations (version INTEGER PRIMARY KEY)`); err != nil {
		return err
	}
	var current int
	if err := s.db.QueryRowContext(ctx,
		`SELECT COALESCE(MAX(version), 0) FROM schema_migrations`).Scan(&current); err != nil {
		return err
	}
	for v := current + 1; v < len(migrations); v++ {
		err := s.tx(ctx, func(tx *sql.Tx) error {
			for _, stmt := range migrations[v] {
				if _, err := tx.ExecContext(ctx, stmt); err != nil {
					return err
				}
			}
			_, err := tx.ExecContext(ctx, `INSERT INTO schema_migrations (version) VALUES (?)`, v)
			return err
		})
		if err != nil {
			return fmt.Errorf("migration %d: %w", v, err)
		}
	}
	return nil
}

func (s *Store) tx(ctx context.Context, fn func(*sql.Tx) error) error {
	tx, err := s.db.BeginTx(ctx, nil)
	if err != nil {
		return err
	}
	if err := fn(tx); err != nil {
		tx.Rollback()
		return err
	}
	return tx.Commit()
}
