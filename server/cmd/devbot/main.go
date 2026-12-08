// Command devbot is a scripted neighbor for local testing. It signs in
// with a development token derived from its name, walks up and down in
// front of its house, and keeps its garden planted and harvested. When it
// runs out of seeds or has a basket of tomatoes, it walks to the produce
// stand to sell them and buy seeds. One Unity client is enough to see
// someone else on the street.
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
	"github.com/heyitsmdr/porchlight/server/internal/sim"
)

const (
	walkSpeed = 3.0 // units per second, under the server's limit
	moveEvery = 100 * time.Millisecond
	walkRange = 5.0 // how far either side of its door it strolls

	sellAt      = 8  // tomatoes in the backpack that send it to the stand
	seedsToBuy  = 10 // seeds bought per trip, if it can afford them
	rentReserve = 20 // coins it keeps back for rent
)

// errand is what the bot is walking for.
type errand int

const (
	strolling errand = iota
	toStand
	toHome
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
		home         *pb.Plot
		x, z         float64
		doorX, doorZ float64
		dir          = 1.0
		walk         = time.NewTicker(moveEvery)
		garden       = time.NewTicker(2 * time.Second)
		lastStep     = time.Now()

		job       errand
		stand     *pb.Shop
		obstacles []*pb.Obstacle
		backpack  int64
		items     = map[int64]*pb.Item{}
		coins     int64
	)
	defer walk.Stop()
	defer garden.Stop()

	count := func(typeID string) (n int64) {
		for _, it := range items {
			if it.ContainerId == backpack && it.TypeId == typeID {
				n += it.Quantity
			}
		}
		return n
	}
	offer := func(typeID string) *pb.ShopOffer {
		for _, o := range stand.GetOffers() {
			if o.TypeId == typeID {
				return o
			}
		}
		return &pb.ShopOffer{}
	}
	// trade sells every tomato and buys seeds, keeping coins back for rent.
	trade := func() error {
		var earned int64
		for _, it := range items {
			if it.ContainerId == backpack && it.TypeId == "tomato" {
				if err := send(&pb.ClientMessage{Msg: &pb.ClientMessage_SellItem{SellItem: &pb.SellItem{
					ShopId: stand.Id, ItemId: it.Id}}}); err != nil {
					return err
				}
				earned += it.Quantity * offer("tomato").BuyPrice
			}
		}
		if p := offer("tomato_seed").SellPrice; p > 0 {
			n := min(int64(seedsToBuy), (coins+earned-rentReserve)/p)
			if n > 0 {
				if err := send(&pb.ClientMessage{Msg: &pb.ClientMessage_BuyItem{BuyItem: &pb.BuyItem{
					ShopId: stand.Id, TypeId: "tomato_seed", Quantity: n}}}); err != nil {
					return err
				}
			}
		}
		log.Info("traded at the stand", "name", name, "coins", coins+earned)
		return nil
	}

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
				doorX, doorZ = float64(home.DoorX), float64(home.DoorZ)
				obstacles = w.Obstacles
				if len(w.Shops) > 0 {
					stand = w.Shops[0]
				}
				clear(items)
				for _, c := range w.Containers {
					if c.Kind == pb.ContainerKind_CONTAINER_KIND_BACKPACK {
						backpack = c.Id
					}
				}
				for _, it := range w.Items {
					items[it.Id] = it
				}
				coins = w.Wallet.GetBalance()
				job = strolling
				street := ""
				for _, s := range w.Streets {
					if s.Id == home.StreetId {
						street = s.Name
					}
				}
				log.Info("moved in", "name", name, "house", home.HouseNumber, "street", street, "coins", coins)
				// New plots start bare: put the starting garden boxes down in a
				// row behind the house, clear of the biggest house a plot allows.
				if len(home.Tiles) == 0 {
					y := home.Height - 3
					for i := int64(0); i < count("garden_box"); i++ {
						if err := send(&pb.ClientMessage{Msg: &pb.ClientMessage_PlaceGardenBox{PlaceGardenBox: &pb.PlaceGardenBox{
							PlotId: home.Id, X: home.Width/2 - 2 + int32(i), Y: y}}}); err != nil {
							return err
						}
					}
				}
			case *pb.ServerMessage_TileUpdate:
				if home != nil && msg.TileUpdate.PlotId == home.Id {
					// home.Tiles holds the garden box cells; keep it in step.
					t := msg.TileUpdate.Tile
					kept := home.Tiles[:0]
					for _, old := range home.Tiles {
						if old.X != t.X || old.Y != t.Y {
							kept = append(kept, old)
						}
					}
					if t.GardenBox {
						kept = append(kept, t)
					}
					home.Tiles = kept
				}
			case *pb.ServerMessage_InventoryUpdate:
				for _, it := range msg.InventoryUpdate.Items {
					items[it.Id] = it
				}
				for _, id := range msg.InventoryUpdate.RemovedItemIds {
					delete(items, id)
				}
			case *pb.ServerMessage_ObstacleUpdate:
				obstacles = msg.ObstacleUpdate.Obstacles
			case *pb.ServerMessage_WalletUpdate:
				coins = msg.WalletUpdate.Wallet.GetBalance()
			case *pb.ServerMessage_PlayerMoved:
				// Our own ID here means the server corrected us.
				x, z = float64(msg.PlayerMoved.X), float64(msg.PlayerMoved.Z)
			case *pb.ServerMessage_Notice:
				log.Info("notice", "name", name, "message", msg.Notice.Message)
			case *pb.ServerMessage_MailUpdate:
				if msg.MailUpdate.Arrived {
					for _, l := range msg.MailUpdate.Letters {
						log.Info("mail arrived", "name", name, "from", l.FromName, "items", len(l.Items))
					}
				}
			case *pb.ServerMessage_Error:
				log.Warn("server refused", "err", msg.Error.Message)
			}
		case now := <-walk.C:
			if home == nil {
				continue
			}
			dt := now.Sub(lastStep).Seconds()
			lastStep = now
			step := walkSpeed * dt
			var heading float64
			switch job {
			case strolling:
				x += dir * step
				if math.Abs(x-doorX) > walkRange {
					x = doorX + math.Copysign(walkRange, x-doorX)
					dir = -dir
				}
				heading = 90.0
				if dir < 0 {
					heading = 270
				}
			default:
				// Walk straight to the stand (stopping just short of it) or home.
				tx, tz := doorX, doorZ
				if job == toStand {
					tx, tz = float64(stand.X)-1, float64(stand.Z)
				}
				dx, dz := tx-x, tz-z
				d := math.Hypot(dx, dz)
				if d <= step {
					x, z = tx, tz
					if job == toStand {
						if err := trade(); err != nil {
							return err
						}
						job = toHome
					} else {
						job = strolling
					}
				} else {
					x, z = x+dx/d*step, z+dz/d*step
				}
				heading = math.Atan2(dx, dz) * 180 / math.Pi
			}
			// Slide around anything solid, as the game client does, so the server takes the move.
			x, z = sim.Collide(obstacles, x, z)
			if err := send(&pb.ClientMessage{Msg: &pb.ClientMessage_Move{Move: &pb.Move{
				X: float32(x), Z: float32(z), Heading: float32(heading),
			}}}); err != nil {
				return err
			}
		case <-garden.C:
			if home == nil {
				continue
			}
			seeds, tomatoes := count("tomato_seed"), count("tomato")
			growing := false
			for _, t := range home.Tiles {
				growing = growing || t.Crop != nil
			}
			// Go to the stand with a full basket, or when out of seeds with
			// something to sell or nothing left growing.
			if job == strolling && stand != nil && (tomatoes >= sellAt || seeds == 0 && (tomatoes > 0 || !growing)) {
				job = toStand
			}
			for _, t := range home.Tiles {
				var m *pb.ClientMessage
				switch {
				case t.Crop == nil && (t.X+t.Y)%2 == 0 && seeds > 0:
					seeds--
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
