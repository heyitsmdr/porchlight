// Command devbot is a scripted neighbor for local testing. It signs in
// with a development token derived from its name, walks up and down in
// front of its house, and keeps its garden planted and harvested, so one
// Unity client is enough to see someone else on the street.
//
//	go run ./cmd/devbot -name Robin
package main

import (
	"context"
	"crypto/sha256"
	"encoding/hex"
	"flag"
	"log/slog"
	"math"
	"os"
	"os/signal"
	"time"

	"github.com/coder/websocket"
	"google.golang.org/protobuf/proto"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

const (
	walkSpeed = 3.0 // units per second, under the server's limit
	moveEvery = 100 * time.Millisecond
	walkRange = 5.0 // how far either side of its door it strolls
)

func main() {
	url := flag.String("server", "ws://127.0.0.1:7777/ws", "neighborhood server")
	name := flag.String("name", "Robin", "the bot's name; each name is its own player")
	flag.Parse()

	log := slog.New(slog.NewTextHandler(os.Stderr, nil))
	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt)
	defer stop()

	for ctx.Err() == nil {
		if err := run(ctx, *url, *name, log); err != nil && ctx.Err() == nil {
			log.Warn("disconnected, retrying", "err", err)
			select {
			case <-time.After(3 * time.Second):
			case <-ctx.Done():
			}
		}
	}
}

func run(ctx context.Context, url, name string, log *slog.Logger) error {
	conn, _, err := websocket.Dial(ctx, url, nil)
	if err != nil {
		return err
	}
	defer conn.CloseNow()

	send := func(m *pb.ClientMessage) error {
		data, err := proto.Marshal(m)
		if err != nil {
			return err
		}
		return conn.Write(ctx, websocket.MessageBinary, data)
	}
	sum := sha256.Sum256([]byte("devbot:" + name))
	if err := send(&pb.ClientMessage{Msg: &pb.ClientMessage_Join{Join: &pb.Join{
		PlayerName: name, Credential: &pb.Join_DevToken{DevToken: hex.EncodeToString(sum[:])},
	}}}); err != nil {
		return err
	}

	// Read everything on a goroutine; the main loop acts on it.
	inbox := make(chan *pb.ServerMessage, 64)
	readErr := make(chan error, 1)
	go func() {
		for {
			_, data, err := conn.Read(ctx)
			if err != nil {
				readErr <- err
				return
			}
			m := &pb.ServerMessage{}
			if err := proto.Unmarshal(data, m); err != nil {
				readErr <- err
				return
			}
			inbox <- m
		}
	}()

	var (
		home     *pb.Plot
		x, z     float64
		doorX    float64
		dir      = 1.0
		walk     = time.NewTicker(moveEvery)
		garden   = time.NewTicker(2 * time.Second)
		lastStep = time.Now()
	)
	defer walk.Stop()
	defer garden.Stop()

	for {
		select {
		case <-ctx.Done():
			conn.Close(websocket.StatusNormalClosure, "")
			return nil
		case err := <-readErr:
			return err
		case m := <-inbox:
			switch msg := m.Msg.(type) {
			case *pb.ServerMessage_Welcome:
				w := msg.Welcome
				home = w.Plots[w.HomePlotId-1]
				for _, p := range w.Players {
					if p.Id == w.PlayerId {
						x, z = float64(p.X), float64(p.Z)
					}
				}
				doorX = float64(home.House.X + home.House.Width/2)
				log.Info("moved in", "name", name, "house", home.HouseNumber, "street", w.StreetName)
			case *pb.ServerMessage_TileUpdate:
				if home != nil && msg.TileUpdate.PlotId == home.Id {
					t := msg.TileUpdate.Tile
					home.Tiles[t.Y*home.Width+t.X] = t
				}
			case *pb.ServerMessage_PlayerMoved:
				// Our own ID here means the server corrected us.
				x, z = float64(msg.PlayerMoved.X), float64(msg.PlayerMoved.Z)
			case *pb.ServerMessage_Error:
				log.Warn("server refused", "err", msg.Error.Message)
			}
		case now := <-walk.C:
			if home == nil {
				continue
			}
			dt := now.Sub(lastStep).Seconds()
			lastStep = now
			x += dir * walkSpeed * dt
			if math.Abs(x-doorX) > walkRange {
				x = doorX + math.Copysign(walkRange, x-doorX)
				dir = -dir
			}
			heading := 90.0
			if dir < 0 {
				heading = 270
			}
			if err := send(&pb.ClientMessage{Msg: &pb.ClientMessage_Move{Move: &pb.Move{
				X: float32(x), Z: float32(z), Heading: float32(heading),
			}}}); err != nil {
				return err
			}
		case <-garden.C:
			if home == nil {
				continue
			}
			for _, t := range home.Tiles {
				var m *pb.ClientMessage
				switch {
				case t.Crop == nil && (t.X+t.Y)%2 == 0:
					m = &pb.ClientMessage{Msg: &pb.ClientMessage_PlantSeed{PlantSeed: &pb.PlantSeed{
						PlotId: home.Id, X: t.X, Y: t.Y, CropKind: "tomato"}}}
				case t.Crop != nil && t.Crop.Stage == pb.CropStage_CROP_STAGE_RIPE:
					m = &pb.ClientMessage{Msg: &pb.ClientMessage_Harvest{Harvest: &pb.Harvest{
						PlotId: home.Id, X: t.X, Y: t.Y}}}
				default:
					continue
				}
				if err := send(m); err != nil {
					return err
				}
			}
		}
	}
}
