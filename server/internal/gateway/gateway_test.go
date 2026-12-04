package gateway

import (
	"context"
	"io"
	"log/slog"
	"net/http/httptest"
	"strings"
	"testing"
	"time"

	"github.com/coder/websocket"
	"google.golang.org/protobuf/proto"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
	"github.com/heyitsmdr/porchlight/server/internal/sim"
)

// TestPlantGrowHarvest drives the whole slice over a real WebSocket:
// join, plant, watch the crop grow to ripe, harvest.
func TestPlantGrowHarvest(t *testing.T) {
	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()

	log := slog.New(slog.NewTextHandler(io.Discard, nil))
	n := sim.NewNeighborhood(sim.Config{
		PlotWidth: 3, PlotHeight: 2,
		GrowTimes: map[string]time.Duration{"tomato": 300 * time.Millisecond},
		Tick:      20 * time.Millisecond,
		Log:       log,
	})
	go n.Run(ctx)

	srv := httptest.NewServer(Handler(n, log))
	defer srv.Close()

	conn, _, err := websocket.Dial(ctx, "ws"+strings.TrimPrefix(srv.URL, "http"), nil)
	if err != nil {
		t.Fatalf("dial: %v", err)
	}
	defer conn.CloseNow()

	send := func(m *pb.ClientMessage) {
		t.Helper()
		data, _ := proto.Marshal(m)
		if err := conn.Write(ctx, websocket.MessageBinary, data); err != nil {
			t.Fatalf("write: %v", err)
		}
	}
	recv := func() *pb.ServerMessage {
		t.Helper()
		_, data, err := conn.Read(ctx)
		if err != nil {
			t.Fatalf("read: %v", err)
		}
		m := &pb.ServerMessage{}
		if err := proto.Unmarshal(data, m); err != nil {
			t.Fatalf("unmarshal: %v", err)
		}
		return m
	}

	send(&pb.ClientMessage{Msg: &pb.ClientMessage_Join{Join: &pb.Join{PlayerName: "tester"}}})
	w := recv().GetWelcome()
	if w == nil || w.Plot.Width != 3 || len(w.Plot.Tiles) != 6 {
		t.Fatalf("bad welcome: %v", w)
	}

	send(&pb.ClientMessage{Msg: &pb.ClientMessage_PlantSeed{PlantSeed: &pb.PlantSeed{X: 2, Y: 1, CropKind: "tomato"}}})

	var stages []pb.CropStage
	for len(stages) == 0 || stages[len(stages)-1] != pb.CropStage_CROP_STAGE_RIPE {
		u := recv().GetTileUpdate()
		if u == nil || u.Tile.X != 2 || u.Tile.Y != 1 || u.Tile.Crop == nil {
			t.Fatalf("unexpected update: %v", u)
		}
		stages = append(stages, u.Tile.Crop.Stage)
	}
	if stages[0] != pb.CropStage_CROP_STAGE_SEED {
		t.Errorf("first stage %v, want SEED", stages[0])
	}

	send(&pb.ClientMessage{Msg: &pb.ClientMessage_Harvest{Harvest: &pb.Harvest{X: 2, Y: 1}}})
	if u := recv().GetTileUpdate(); u == nil || u.Tile.Crop != nil {
		t.Fatalf("want empty tile after harvest, got %v", u)
	}

	// Rejected intents come back as errors.
	send(&pb.ClientMessage{Msg: &pb.ClientMessage_Harvest{Harvest: &pb.Harvest{X: 2, Y: 1}}})
	if e := recv().GetError(); e == nil {
		t.Fatal("want an error for harvesting an empty tile")
	}
}
