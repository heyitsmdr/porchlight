package store

import (
	"context"
	"database/sql"
	"errors"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/sim"
)

// LoadNeighborhood reads a neighborhood's saved state. It returns
// ErrNotFound if the neighborhood has never been saved.
func (s *Store) LoadNeighborhood(ctx context.Context, id string) (*sim.Snapshot, error) {
	snap := &sim.Snapshot{ID: id}
	err := s.db.QueryRowContext(ctx,
		`SELECT street_name, plot_width, plot_height FROM neighborhoods WHERE id = ?`, id).
		Scan(&snap.StreetName, &snap.PlotWidth, &snap.PlotHeight)
	if errors.Is(err, sql.ErrNoRows) {
		return nil, ErrNotFound
	}
	if err != nil {
		return nil, err
	}

	rows, err := s.db.QueryContext(ctx,
		`SELECT p.id, p.house_number, COALESCE(p.owner_id, ''), COALESCE(pl.name, '')
		 FROM plots p LEFT JOIN players pl ON pl.id = p.owner_id
		 WHERE p.neighborhood_id = ? ORDER BY p.id`, id)
	if err != nil {
		return nil, err
	}
	byID := map[int]int{} // plot ID to index in snap.Plots
	for rows.Next() {
		var p sim.PlotSnapshot
		if err := rows.Scan(&p.ID, &p.Number, &p.OwnerID, &p.OwnerName); err != nil {
			rows.Close()
			return nil, err
		}
		byID[p.ID] = len(snap.Plots)
		snap.Plots = append(snap.Plots, p)
	}
	rows.Close()
	if err := rows.Err(); err != nil {
		return nil, err
	}

	if err := s.loadResidents(ctx, snap); err != nil {
		return nil, err
	}
	if err := s.loadHoldings(ctx, snap); err != nil {
		return nil, err
	}
	if err := s.loadMail(ctx, snap); err != nil {
		return nil, err
	}

	rows, err = s.db.QueryContext(ctx,
		`SELECT plot_id, x, y, kind, planted_at_ms, ripe_at_ms
		 FROM crops WHERE neighborhood_id = ? ORDER BY plot_id, y, x`, id)
	if err != nil {
		return nil, err
	}
	defer rows.Close()
	for rows.Next() {
		var (
			plotID         int
			c              sim.CropSnapshot
			planted, ripen int64
		)
		if err := rows.Scan(&plotID, &c.X, &c.Y, &c.Kind, &planted, &ripen); err != nil {
			return nil, err
		}
		c.PlantedAt, c.RipeAt = time.UnixMilli(planted), time.UnixMilli(ripen)
		if i, ok := byID[plotID]; ok {
			snap.Plots[i].Crops = append(snap.Plots[i].Crops, c)
		}
	}
	return snap, rows.Err()
}

// SaveNeighborhood writes a snapshot, replacing what was saved before, in
// one transaction so a crash never leaves half a save.
func (s *Store) SaveNeighborhood(ctx context.Context, snap *sim.Snapshot) error {
	return s.tx(ctx, func(tx *sql.Tx) error {
		if _, err := tx.ExecContext(ctx,
			`INSERT INTO neighborhoods (id, street_name, plot_width, plot_height, created_at_ms)
			 VALUES (?, ?, ?, ?, ?)
			 ON CONFLICT (id) DO UPDATE SET
			   street_name = excluded.street_name,
			   plot_width = excluded.plot_width,
			   plot_height = excluded.plot_height`,
			snap.ID, snap.StreetName, snap.PlotWidth, snap.PlotHeight, time.Now().UnixMilli()); err != nil {
			return err
		}
		// Crops reference plots, so clear them before touching plots.
		if _, err := tx.ExecContext(ctx, `DELETE FROM crops WHERE neighborhood_id = ?`, snap.ID); err != nil {
			return err
		}
		for _, p := range snap.Plots {
			var owner any
			if p.OwnerID != "" {
				owner = p.OwnerID
			}
			if _, err := tx.ExecContext(ctx,
				`INSERT INTO plots (neighborhood_id, id, house_number, owner_id) VALUES (?, ?, ?, ?)
				 ON CONFLICT (neighborhood_id, id) DO UPDATE SET
				   house_number = excluded.house_number,
				   owner_id = excluded.owner_id`,
				snap.ID, p.ID, p.Number, owner); err != nil {
				return err
			}
			for _, c := range p.Crops {
				if _, err := tx.ExecContext(ctx,
					`INSERT INTO crops (neighborhood_id, plot_id, x, y, kind, planted_at_ms, ripe_at_ms)
					 VALUES (?, ?, ?, ?, ?, ?, ?)`,
					snap.ID, p.ID, c.X, c.Y, c.Kind, c.PlantedAt.UnixMilli(), c.RipeAt.UnixMilli()); err != nil {
					return err
				}
			}
		}
		if _, err := tx.ExecContext(ctx, `DELETE FROM residents WHERE neighborhood_id = ?`, snap.ID); err != nil {
			return err
		}
		for _, r := range snap.Residents {
			if _, err := tx.ExecContext(ctx,
				`INSERT INTO residents (neighborhood_id, player_id, x, z, heading) VALUES (?, ?, ?, ?, ?)`,
				snap.ID, r.PlayerID, r.X, r.Z, r.Heading); err != nil {
				return err
			}
		}
		if err := saveHoldings(ctx, tx, snap); err != nil {
			return err
		}
		return saveMail(ctx, tx, snap)
	})
}

func (s *Store) loadResidents(ctx context.Context, snap *sim.Snapshot) error {
	rows, err := s.db.QueryContext(ctx,
		`SELECT player_id, x, z, heading FROM residents WHERE neighborhood_id = ? ORDER BY player_id`, snap.ID)
	if err != nil {
		return err
	}
	defer rows.Close()
	for rows.Next() {
		var r sim.ResidentSnapshot
		if err := rows.Scan(&r.PlayerID, &r.X, &r.Z, &r.Heading); err != nil {
			return err
		}
		snap.Residents = append(snap.Residents, r)
	}
	return rows.Err()
}
