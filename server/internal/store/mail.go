package store

import (
	"context"
	"database/sql"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/sim"
)

// loadMail reads the neighborhood's letters and their attached items.
func (s *Store) loadMail(ctx context.Context, snap *sim.Snapshot) error {
	rows, err := s.db.QueryContext(ctx,
		`SELECT id, kind, COALESCE(from_id, ''), from_name, from_address, to_id, body,
		        sent_at_ms, deliver_at_ms, is_read
		 FROM letters WHERE neighborhood_id = ? ORDER BY id`, snap.ID)
	if err != nil {
		return err
	}
	byID := map[int64]int{} // letter ID to index in snap.Letters
	for rows.Next() {
		var (
			l             sim.Letter
			kind          string
			sent, deliver int64
		)
		if err := rows.Scan(&l.ID, &kind, &l.FromID, &l.FromName, &l.FromAddress, &l.ToID, &l.Body,
			&sent, &deliver, &l.Read); err != nil {
			rows.Close()
			return err
		}
		if l.Kind, err = sim.ParseLetterKind(kind); err != nil {
			rows.Close()
			return err
		}
		l.SentAt, l.DeliverAt = time.UnixMilli(sent), time.UnixMilli(deliver)
		byID[l.ID] = len(snap.Letters)
		snap.Letters = append(snap.Letters, l)
	}
	rows.Close()
	if err := rows.Err(); err != nil {
		return err
	}

	rows, err = s.db.QueryContext(ctx,
		`SELECT li.letter_id, li.type_id, li.quantity FROM letter_items li
		 JOIN letters l ON l.id = li.letter_id
		 WHERE l.neighborhood_id = ? ORDER BY li.letter_id, li.position`, snap.ID)
	if err != nil {
		return err
	}
	defer rows.Close()
	for rows.Next() {
		var (
			id int64
			it sim.LetterItem
		)
		if err := rows.Scan(&id, &it.TypeID, &it.Quantity); err != nil {
			return err
		}
		if i, ok := byID[id]; ok {
			snap.Letters[i].Items = append(snap.Letters[i].Items, it)
		}
	}
	return rows.Err()
}

// saveMail replaces the neighborhood's letters, inside its save transaction.
func saveMail(ctx context.Context, tx *sql.Tx, snap *sim.Snapshot) error {
	if _, err := tx.ExecContext(ctx,
		`DELETE FROM letter_items WHERE letter_id IN (SELECT id FROM letters WHERE neighborhood_id = ?)`,
		snap.ID); err != nil {
		return err
	}
	if _, err := tx.ExecContext(ctx, `DELETE FROM letters WHERE neighborhood_id = ?`, snap.ID); err != nil {
		return err
	}
	for _, l := range snap.Letters {
		var from any
		if l.FromID != "" {
			from = l.FromID
		}
		if _, err := tx.ExecContext(ctx,
			`INSERT INTO letters (id, neighborhood_id, kind, from_id, from_name, from_address, to_id, body,
			                      sent_at_ms, deliver_at_ms, is_read)
			 VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`,
			l.ID, snap.ID, l.Kind.String(), from, l.FromName, l.FromAddress, l.ToID, l.Body,
			l.SentAt.UnixMilli(), l.DeliverAt.UnixMilli(), l.Read); err != nil {
			return err
		}
		for i, it := range l.Items {
			if _, err := tx.ExecContext(ctx,
				`INSERT INTO letter_items (letter_id, position, type_id, quantity) VALUES (?, ?, ?, ?)`,
				l.ID, i, it.TypeID, it.Quantity); err != nil {
				return err
			}
		}
	}
	return nil
}
