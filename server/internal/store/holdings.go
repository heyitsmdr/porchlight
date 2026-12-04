package store

import (
	"context"
	"database/sql"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/sim"
)

// LastIDs returns the largest item, container or letter ID and journal entry ID
// in storage, so a new neighborhood doesn't reuse them.
func (s *Store) LastIDs(ctx context.Context) (object, journal int64, err error) {
	var containers, items, letters int64
	err = s.db.QueryRowContext(ctx,
		`SELECT
		   (SELECT COALESCE(MAX(id), 0) FROM containers),
		   (SELECT COALESCE(MAX(id), 0) FROM items),
		   (SELECT COALESCE(MAX(id), 0) FROM letters),
		   (SELECT COALESCE(MAX(id), 0) FROM wallet_journal)`).Scan(&containers, &items, &letters, &journal)
	return max(containers, items, letters), journal, err
}

// loadHoldings fills in the treasury, IDs and the wallets and inventories
// of the neighborhood's plot owners.
func (s *Store) loadHoldings(ctx context.Context, snap *sim.Snapshot) error {
	if err := s.db.QueryRowContext(ctx,
		`SELECT treasury FROM neighborhoods WHERE id = ?`, snap.ID).Scan(&snap.Treasury); err != nil {
		return err
	}
	var err error
	if snap.LastObjectID, snap.LastJournalID, err = s.LastIDs(ctx); err != nil {
		return err
	}

	const owners = `SELECT owner_id FROM plots WHERE neighborhood_id = ? AND owner_id IS NOT NULL`
	rows, err := s.db.QueryContext(ctx,
		`SELECT player_id, balance, rent_owed, next_rent_ms FROM wallets
		 WHERE player_id IN (`+owners+`) ORDER BY player_id`, snap.ID)
	if err != nil {
		return err
	}
	for rows.Next() {
		var (
			w    sim.Wallet
			next int64
		)
		if err := rows.Scan(&w.PlayerID, &w.Balance, &w.RentOwed, &next); err != nil {
			rows.Close()
			return err
		}
		w.NextRentAt = time.UnixMilli(next)
		snap.Wallets = append(snap.Wallets, w)
	}
	rows.Close()
	if err := rows.Err(); err != nil {
		return err
	}

	rows, err = s.db.QueryContext(ctx,
		`SELECT id, owner_id, kind FROM containers WHERE owner_id IN (`+owners+`) ORDER BY id`, snap.ID)
	if err != nil {
		return err
	}
	for rows.Next() {
		var (
			c    sim.Container
			kind string
		)
		if err := rows.Scan(&c.ID, &c.OwnerID, &kind); err != nil {
			rows.Close()
			return err
		}
		if c.Kind, err = sim.ParseContainerKind(kind); err != nil {
			rows.Close()
			return err
		}
		snap.Containers = append(snap.Containers, c)
	}
	rows.Close()
	if err := rows.Err(); err != nil {
		return err
	}

	rows, err = s.db.QueryContext(ctx,
		`SELECT id, container_id, type_id, quantity FROM items WHERE owner_id IN (`+owners+`) ORDER BY id`, snap.ID)
	if err != nil {
		return err
	}
	defer rows.Close()
	for rows.Next() {
		var it sim.Item
		if err := rows.Scan(&it.ID, &it.ContainerID, &it.TypeID, &it.Quantity); err != nil {
			return err
		}
		snap.Items = append(snap.Items, it)
	}
	return rows.Err()
}

// saveHoldings writes the treasury, wallets, inventories and new journal
// entries, inside the neighborhood's save transaction.
func saveHoldings(ctx context.Context, tx *sql.Tx, snap *sim.Snapshot) error {
	if _, err := tx.ExecContext(ctx,
		`UPDATE neighborhoods SET treasury = ? WHERE id = ?`, snap.Treasury, snap.ID); err != nil {
		return err
	}
	for _, w := range snap.Wallets {
		if _, err := tx.ExecContext(ctx,
			`INSERT INTO wallets (player_id, balance, rent_owed, next_rent_ms) VALUES (?, ?, ?, ?)
			 ON CONFLICT (player_id) DO UPDATE SET
			   balance = excluded.balance,
			   rent_owed = excluded.rent_owed,
			   next_rent_ms = excluded.next_rent_ms`,
			w.PlayerID, w.Balance, w.RentOwed, w.NextRentAt.UnixMilli()); err != nil {
			return err
		}
		// Replace this player's inventory. Items reference containers, so
		// items go first.
		if _, err := tx.ExecContext(ctx, `DELETE FROM items WHERE owner_id = ?`, w.PlayerID); err != nil {
			return err
		}
		if _, err := tx.ExecContext(ctx, `DELETE FROM containers WHERE owner_id = ?`, w.PlayerID); err != nil {
			return err
		}
	}
	owners := map[int64]string{}
	for _, c := range snap.Containers {
		owners[c.ID] = c.OwnerID
		if _, err := tx.ExecContext(ctx,
			`INSERT INTO containers (id, owner_id, kind) VALUES (?, ?, ?)`,
			c.ID, c.OwnerID, c.Kind.String()); err != nil {
			return err
		}
	}
	for _, it := range snap.Items {
		if _, err := tx.ExecContext(ctx,
			`INSERT INTO items (id, owner_id, container_id, type_id, quantity) VALUES (?, ?, ?, ?, ?)`,
			it.ID, owners[it.ContainerID], it.ContainerID, it.TypeID, it.Quantity); err != nil {
			return err
		}
	}
	for _, e := range snap.Journal {
		if _, err := tx.ExecContext(ctx,
			`INSERT INTO wallet_journal
			   (id, player_id, at_ms, kind, amount, balance, description, counterparty, type_id, quantity, unit_price)
			 VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
			 ON CONFLICT (id) DO NOTHING`,
			e.ID, e.PlayerID, e.Time.UnixMilli(), e.Kind.String(), e.Amount, e.Balance,
			e.Description, e.Counterparty, e.TypeID, e.Quantity, e.UnitPrice); err != nil {
			return err
		}
	}
	return nil
}

// Journal reads a player's saved wallet journal, newest first: at most
// limit entries older than beforeID, or the newest if beforeID is zero.
func (s *Store) Journal(ctx context.Context, playerID string, beforeID int64, limit int) ([]sim.JournalEntry, error) {
	q := `SELECT id, at_ms, kind, amount, balance, description, counterparty, type_id, quantity, unit_price
	      FROM wallet_journal WHERE player_id = ?`
	args := []any{playerID}
	if beforeID > 0 {
		q += ` AND id < ?`
		args = append(args, beforeID)
	}
	q += ` ORDER BY id DESC LIMIT ?`
	args = append(args, limit)
	rows, err := s.db.QueryContext(ctx, q, args...)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	var out []sim.JournalEntry
	for rows.Next() {
		var (
			e    sim.JournalEntry
			at   int64
			kind string
		)
		if err := rows.Scan(&e.ID, &at, &kind, &e.Amount, &e.Balance, &e.Description, &e.Counterparty,
			&e.TypeID, &e.Quantity, &e.UnitPrice); err != nil {
			return nil, err
		}
		if e.Kind, err = sim.ParseEntryKind(kind); err != nil {
			return nil, err
		}
		e.PlayerID, e.Time = playerID, time.UnixMilli(at)
		out = append(out, e)
	}
	return out, rows.Err()
}
