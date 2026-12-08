package store

import (
	"context"
	"database/sql"
	"errors"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/maps"
	"github.com/heyitsmdr/porchlight/server/internal/sim"
)

// LoadNeighborhood reads a neighborhood's saved state. It returns
// ErrNotFound if the neighborhood has never been saved.
func (s *Store) LoadNeighborhood(ctx context.Context, id string) (*sim.Snapshot, error) {
	snap := &sim.Snapshot{ID: id, Streets: map[int]string{}}
	err := s.db.QueryRowContext(ctx, `SELECT map FROM neighborhoods WHERE id = ?`, id).Scan(&snap.Map)
	if errors.Is(err, sql.ErrNoRows) {
		return nil, ErrNotFound
	}
	if err != nil {
		return nil, err
	}

	rows, err := s.db.QueryContext(ctx, `SELECT id, name FROM streets WHERE neighborhood_id = ?`, id)
	if err != nil {
		return nil, err
	}
	for rows.Next() {
		var sid int
		var name string
		if err := rows.Scan(&sid, &name); err != nil {
			rows.Close()
			return nil, err
		}
		snap.Streets[sid] = name
	}
	rows.Close()
	if err := rows.Err(); err != nil {
		return nil, err
	}

	rows, err = s.db.QueryContext(ctx,
		`SELECT p.id, p.street, p.house_number, p.house_size, p.grid, COALESCE(p.owner_id, ''), COALESCE(pl.name, '')
		 FROM plots p LEFT JOIN players pl ON pl.id = p.owner_id
		 WHERE p.neighborhood_id = ? ORDER BY p.id`, id)
	if err != nil {
		return nil, err
	}
	byID := map[int]int{} // plot ID to index in snap.Plots
	for rows.Next() {
		var p sim.PlotSnapshot
		if err := rows.Scan(&p.ID, &p.Street, &p.Number, &p.HouseSize, &p.Grid, &p.OwnerID, &p.OwnerName); err != nil {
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
		`SELECT plot_id, x, y FROM soil WHERE neighborhood_id = ? ORDER BY plot_id, y, x`, id)
	if err != nil {
		return nil, err
	}
	for rows.Next() {
		var (
			plotID int
			c      sim.Cell
		)
		if err := rows.Scan(&plotID, &c.X, &c.Y); err != nil {
			rows.Close()
			return nil, err
		}
		if i, ok := byID[plotID]; ok {
			snap.Plots[i].Boxes = append(snap.Plots[i].Boxes, c)
		}
	}
	rows.Close()
	if err := rows.Err(); err != nil {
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
		// street_name, plot_width and plot_height predate maps and are only
		// filled because the columns are NOT NULL.
		if _, err := tx.ExecContext(ctx,
			`INSERT INTO neighborhoods (id, map, street_name, plot_width, plot_height, created_at_ms)
			 VALUES (?, ?, '', 0, 0, ?)
			 ON CONFLICT (id) DO UPDATE SET map = excluded.map`,
			snap.ID, snap.Map, time.Now().UnixMilli()); err != nil {
			return err
		}
		if _, err := tx.ExecContext(ctx, `DELETE FROM streets WHERE neighborhood_id = ?`, snap.ID); err != nil {
			return err
		}
		for sid, name := range snap.Streets {
			if _, err := tx.ExecContext(ctx,
				`INSERT INTO streets (neighborhood_id, id, name) VALUES (?, ?, ?)`, snap.ID, sid, name); err != nil {
				return err
			}
		}
		// Crops and soil reference plots, so clear them before touching plots.
		if _, err := tx.ExecContext(ctx, `DELETE FROM crops WHERE neighborhood_id = ?`, snap.ID); err != nil {
			return err
		}
		if _, err := tx.ExecContext(ctx, `DELETE FROM soil WHERE neighborhood_id = ?`, snap.ID); err != nil {
			return err
		}
		for _, p := range snap.Plots {
			var owner any
			if p.OwnerID != "" {
				owner = p.OwnerID
			}
			houseSize := p.HouseSize
			if houseSize == "" {
				houseSize = maps.HouseS
			}
			if _, err := tx.ExecContext(ctx,
				`INSERT INTO plots (neighborhood_id, id, street, house_number, house_size, grid, owner_id) VALUES (?, ?, ?, ?, ?, ?, ?)
				 ON CONFLICT (neighborhood_id, id) DO UPDATE SET
				   street = excluded.street,
				   house_number = excluded.house_number,
				   house_size = excluded.house_size,
				   grid = excluded.grid,
				   owner_id = excluded.owner_id`,
				snap.ID, p.ID, p.Street, p.Number, houseSize, p.Grid, owner); err != nil {
				return err
			}
			for _, c := range p.Boxes { // the soil table holds garden box cells
				if _, err := tx.ExecContext(ctx,
					`INSERT INTO soil (neighborhood_id, plot_id, x, y) VALUES (?, ?, ?, ?)`,
					snap.ID, p.ID, c.X, c.Y); err != nil {
					return err
				}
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
				`INSERT INTO residents (neighborhood_id, player_id, x, z, heading, inside_plot, inside_building) VALUES (?, ?, ?, ?, ?, ?, ?)`,
				snap.ID, r.PlayerID, r.X, r.Z, r.Heading, r.Inside, r.InBuilding); err != nil {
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
		`SELECT player_id, x, z, heading, inside_plot, inside_building FROM residents WHERE neighborhood_id = ? ORDER BY player_id`, snap.ID)
	if err != nil {
		return err
	}
	defer rows.Close()
	for rows.Next() {
		var r sim.ResidentSnapshot
		if err := rows.Scan(&r.PlayerID, &r.X, &r.Z, &r.Heading, &r.Inside, &r.InBuilding); err != nil {
			return err
		}
		snap.Residents = append(snap.Residents, r)
	}
	return rows.Err()
}
