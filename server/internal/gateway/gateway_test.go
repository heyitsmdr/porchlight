package gateway

import (
	"context"
	"github.com/heyitsmdr/porchlight/server/internal/maps"
	"io"
	"log/slog"
	"net/http/httptest"
	"path/filepath"
	"strings"
	"testing"
	"time"

	"github.com/coder/websocket"
	"google.golang.org/protobuf/proto"

	"github.com/heyitsmdr/porchlight/server/internal/auth"
	"github.com/heyitsmdr/porchlight/server/internal/pb"
	"github.com/heyitsmdr/porchlight/server/internal/sim"
	"github.com/heyitsmdr/porchlight/server/internal/store"
)

const (
	tokenA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"
	tokenB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"
)

var quiet = slog.New(slog.NewTextHandler(io.Discard, nil))

// server runs a neighborhood backed by the store at dbPath, the same way
// cmd/neighborhood does, until stop is called.
type server struct {
	url  string
	stop func()
}

func startServer(t *testing.T, dbPath string) *server {
	t.Helper()
	ctx, cancel := context.WithCancel(context.Background())
	db, err := store.Open(ctx, dbPath)
	if err != nil {
		t.Fatalf("open store: %v", err)
	}
	cfg := sim.Config{
		Map:       maps.OneStreet("Elm Street", 2, 3, 2),
		GrowTimes: map[string]time.Duration{"tomato": 300 * time.Millisecond},
		Tick:      20 * time.Millisecond,
		Save:      db.SaveNeighborhood,
		Journal:   db.Journal,
		SaveEvery: time.Hour, // only the final save on stop
		MailDelay: 100 * time.Millisecond,
		Log:       quiet,
	}
	var n *sim.Neighborhood
	if snap, err := db.LoadNeighborhood(ctx, "dev"); err == nil {
		if n, err = sim.Restore(cfg, snap); err != nil {
			t.Fatalf("restore: %v", err)
		}
	} else {
		n = sim.NewNeighborhood(cfg)
	}
	done := make(chan struct{})
	go func() { n.Run(ctx); close(done) }()
	srv := httptest.NewServer(Handler(n, auth.Service{Accounts: db, AllowDev: true}, quiet))
	return &server{
		url: "ws" + strings.TrimPrefix(srv.URL, "http"),
		stop: func() {
			srv.CloseClientConnections()
			srv.Close()
			cancel()
			<-done
			db.Close()
		},
	}
}

type client struct {
	t    *testing.T
	ctx  context.Context
	conn *websocket.Conn
}

func dial(t *testing.T, ctx context.Context, url string) *client {
	t.Helper()
	conn, _, err := websocket.Dial(ctx, url, nil)
	if err != nil {
		t.Fatalf("dial: %v", err)
	}
	t.Cleanup(func() { conn.CloseNow() })
	return &client{t, ctx, conn}
}

func (c *client) send(m *pb.ClientMessage) {
	c.t.Helper()
	data, _ := proto.Marshal(m)
	if err := c.conn.Write(c.ctx, websocket.MessageBinary, data); err != nil {
		c.t.Fatalf("write: %v", err)
	}
}

// recv returns the next message, skipping wallet, inventory and notice
// messages, which most tests don't look at.
func (c *client) recv() *pb.ServerMessage {
	c.t.Helper()
	for {
		m := c.recvAny()
		if m.GetWalletUpdate() == nil && m.GetInventoryUpdate() == nil && m.GetNotice() == nil {
			return m
		}
	}
}

func (c *client) recvAny() *pb.ServerMessage {
	c.t.Helper()
	_, data, err := c.conn.Read(c.ctx)
	if err != nil {
		c.t.Fatalf("read: %v", err)
	}
	m := &pb.ServerMessage{}
	if err := proto.Unmarshal(data, m); err != nil {
		c.t.Fatalf("unmarshal: %v", err)
	}
	return m
}

func (c *client) join(name, token string) *pb.Welcome {
	c.t.Helper()
	c.send(&pb.ClientMessage{Msg: &pb.ClientMessage_Join{Join: &pb.Join{
		PlayerName: name, Credential: &pb.Join_DevToken{DevToken: token},
	}}})
	w := c.recv().GetWelcome()
	if w == nil {
		c.t.Fatal("want Welcome")
	}
	return w
}

func plant(plot, x, y int32) *pb.ClientMessage {
	return &pb.ClientMessage{Msg: &pb.ClientMessage_PlantSeed{PlantSeed: &pb.PlantSeed{PlotId: plot, X: x, Y: y, CropKind: "tomato"}}}
}

func harvest(plot, x, y int32) *pb.ClientMessage {
	return &pb.ClientMessage{Msg: &pb.ClientMessage_Harvest{Harvest: &pb.Harvest{PlotId: plot, X: x, Y: y}}}
}

// TestPlantGrowHarvest drives the whole slice over a real WebSocket:
// sign in, plant, watch the crop grow to ripe, harvest.
func TestPlantGrowHarvest(t *testing.T) {
	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()
	srv := startServer(t, filepath.Join(t.TempDir(), "test.db"))
	defer srv.stop()

	c := dial(t, ctx, srv.url)
	w := c.join("tester", tokenA)
	if w.PlayerId == "" || w.HomePlotId != 1 || len(w.Plots) != 2 {
		t.Fatalf("bad welcome: %v", w)
	}
	if home := w.Plots[0]; home.OwnerName != "tester" || home.Width != 12 || len(home.Tiles) != 6 {
		t.Fatalf("bad home plot: %v", home)
	}

	c.send(plant(1, 6, 8))
	var stages []pb.CropStage
	for len(stages) == 0 || stages[len(stages)-1] != pb.CropStage_CROP_STAGE_RIPE {
		u := c.recv().GetTileUpdate()
		if u == nil || u.PlotId != 1 || u.Tile.X != 6 || u.Tile.Y != 8 || u.Tile.Crop == nil {
			t.Fatalf("unexpected update: %v", u)
		}
		stages = append(stages, u.Tile.Crop.Stage)
	}
	if stages[0] != pb.CropStage_CROP_STAGE_SEED {
		t.Errorf("first stage %v, want SEED", stages[0])
	}

	c.send(harvest(1, 6, 8))
	if u := c.recv().GetTileUpdate(); u == nil || u.Tile.Crop != nil {
		t.Fatalf("want empty tile after harvest, got %v", u)
	}

	// Rejected intents come back as errors.
	c.send(harvest(1, 6, 8))
	if e := c.recv().GetError(); e == nil {
		t.Fatal("want an error for harvesting an empty tile")
	}
}

// TestIdentityAndPersistence checks that each token gets its own plot,
// players can't plant on each other's plots, and everything survives a
// server restart.
func TestIdentityAndPersistence(t *testing.T) {
	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()
	dbPath := filepath.Join(t.TempDir(), "test.db")

	srv := startServer(t, dbPath)
	a := dial(t, ctx, srv.url)
	wa := a.join("Alice", tokenA)
	b := dial(t, ctx, srv.url)
	wb := b.join("Bob", tokenB)
	if wa.PlayerId == wb.PlayerId || wa.HomePlotId == wb.HomePlotId {
		t.Fatalf("players share an identity or plot: %v / %v", wa, wb)
	}
	// Alice hears that Bob moved in.
	if u := a.recv().GetPlotUpdate(); u == nil || u.Plot.Id != wb.HomePlotId || u.Plot.OwnerName != "Bob" {
		t.Fatalf("want Bob's plot update, got %v", u)
	}
	// His welcome letter arrives at once, so his mailbox flag goes up.
	if u := a.recv().GetPlotUpdate(); u == nil || u.Plot.Id != wb.HomePlotId || !u.Plot.MailFlagUp {
		t.Fatalf("want Bob's mailbox flag up, got %v", u)
	}
	if j := a.recv().GetPlayerJoined(); j == nil || j.Player.Name != "Bob" {
		t.Fatalf("want Bob to come online, got %v", j)
	}

	b.send(plant(wa.HomePlotId, 4, 7))
	if e := b.recv().GetError(); e == nil || e.Message != sim.ErrNotYourPlot.Error() {
		t.Fatalf("want not-your-plot error, got %v", e)
	}

	a.send(plant(wa.HomePlotId, 5, 8))
	if u := a.recv().GetTileUpdate(); u == nil || u.Tile.Crop == nil {
		t.Fatalf("want planted tile, got %v", u)
	}
	srv.stop()

	// A third player arrives to a full neighborhood.
	srv = startServer(t, dbPath)
	defer srv.stop()
	c := dial(t, ctx, srv.url)
	c.send(&pb.ClientMessage{Msg: &pb.ClientMessage_Join{Join: &pb.Join{
		PlayerName: "Carol", Credential: &pb.Join_DevToken{DevToken: strings.Repeat("c", 40)},
	}}})
	if e := c.recv().GetError(); e == nil || !strings.Contains(e.Message, "full") {
		t.Fatalf("want neighborhood-full error, got %v", e)
	}

	// Alice comes back after the restart, under a new name, to the same
	// account, plot and crop.
	a = dial(t, ctx, srv.url)
	again := a.join("Alice B", tokenA)
	if again.PlayerId != wa.PlayerId || again.HomePlotId != wa.HomePlotId {
		t.Fatalf("Alice lost her identity: %v, was %v", again, wa)
	}
	home := again.Plots[again.HomePlotId-1]
	if home.OwnerName != "Alice B" {
		t.Errorf("owner name %q, want the new name", home.OwnerName)
	}
	// The plot's starting garden box starts at cell 4, 7 (OneStreet), so
	// cell 5, 8 is its second row and column; tiles list box cells row by row.
	if home.Tiles[1*3+1].X != 5 || home.Tiles[1*3+1].Crop == nil {
		t.Error("Alice's crop didn't survive the restart")
	}
	// Her coins, seeds, garden boxes and wallet history did too.
	if again.Wallet.GetBalance() != 50 || len(again.Containers) != 2 || len(again.Items) != 2 ||
		again.Items[0].TypeId != "tomato_seed" || again.Items[0].Quantity != 4 ||
		again.Items[1].TypeId != "garden_box" || again.Items[1].Quantity != 4 {
		t.Errorf("holdings didn't survive the restart: wallet %v, containers %v, items %v",
			again.Wallet, again.Containers, again.Items)
	}
	a.send(&pb.ClientMessage{Msg: &pb.ClientMessage_GetWalletJournal{GetWalletJournal: &pb.GetWalletJournal{}}})
	if j := a.recv().GetWalletJournal(); j == nil || len(j.Entries) != 1 ||
		j.Entries[0].Kind != pb.WalletEntryKind_WALLET_ENTRY_KIND_STARTING_FUNDS {
		t.Errorf("want the starting funds entry from storage, got %v", j)
	}

	// A bad credential is refused.
	d := dial(t, ctx, srv.url)
	d.send(&pb.ClientMessage{Msg: &pb.ClientMessage_Join{Join: &pb.Join{PlayerName: "Eve"}}})
	if e := d.recv().GetError(); e == nil {
		t.Fatal("want an error for a Join with no credential")
	}
}

// TestStreetPresenceAndMovement checks that neighbors see each other come
// online, move and leave, and that the server refuses impossible moves.
func TestStreetPresenceAndMovement(t *testing.T) {
	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()
	srv := startServer(t, filepath.Join(t.TempDir(), "test.db"))
	defer srv.stop()

	a := dial(t, ctx, srv.url)
	wa := a.join("Alice", tokenA)
	if wa.Map != "OneStreet" || len(wa.Streets) != 1 || wa.Streets[0].Name != "Elm Street" || wa.Bounds == nil || len(wa.Players) != 1 {
		t.Fatalf("welcome missing map, streets or players: %v", wa)
	}
	home := wa.Plots[wa.HomePlotId-1]
	if home.StreetId != 1 || home.HouseNumber != 1 {
		t.Fatalf("Alice should live at house 1 on street 1: %v", home)
	}

	b := dial(t, ctx, srv.url)
	wb := b.join("Bob", tokenB)
	if len(wb.Players) != 2 {
		t.Fatalf("Bob should see both players online, got %v", wb.Players)
	}
	if wb.Plots[wb.HomePlotId-1].HouseNumber != 2 {
		t.Fatal("Bob should get the next vacant plot, house 2")
	}
	var bob *pb.Player
	for _, p := range wb.Players {
		if p.Id == wb.PlayerId {
			bob = p
		}
	}
	if bob == nil || bob.HomePlotId != wb.HomePlotId {
		t.Fatalf("Bob isn't in his own player list: %v", wb.Players)
	}
	a.recv() // Bob's plot update
	a.recv() // Bob's mailbox flag goes up for his welcome letter
	a.recv() // Bob joined

	// A small step is passed on to Alice.
	move := func(x, z float32) *pb.ClientMessage {
		return &pb.ClientMessage{Msg: &pb.ClientMessage_Move{Move: &pb.Move{X: x, Z: z, Heading: 90}}}
	}
	b.send(move(bob.X+0.5, bob.Z))
	if m := a.recv().GetPlayerMoved(); m == nil || m.PlayerId != wb.PlayerId || m.X != bob.X+0.5 {
		t.Fatalf("want Bob's move, got %v", m)
	}

	// A teleport is refused, and Bob is snapped back to where he was.
	b.send(move(bob.X+30, bob.Z))
	if m := b.recv().GetPlayerMoved(); m == nil || m.PlayerId != wb.PlayerId || m.X != bob.X+0.5 {
		t.Fatalf("want a correction to Bob's last position, got %v", m)
	}

	// Bob jumps, and Alice sees it. An unknown emote and a second jump
	// straight after are dropped, so Alice's next message is Bob's next step.
	emote := func(name string) *pb.ClientMessage {
		return &pb.ClientMessage{Msg: &pb.ClientMessage_Emote{Emote: &pb.Emote{Name: name}}}
	}
	b.send(emote("jump"))
	if e := a.recv().GetPlayerEmoted(); e == nil || e.PlayerId != wb.PlayerId || e.Name != "jump" {
		t.Fatalf("want Bob's jump, got %v", e)
	}
	b.send(emote("fly"))
	b.send(emote("jump"))
	b.send(move(bob.X+0.6, bob.Z))
	if m := a.recv().GetPlayerMoved(); m == nil || m.PlayerId != wb.PlayerId {
		t.Fatalf("want Bob's move after the dropped emotes, got %v", m)
	}

	b.conn.Close(websocket.StatusNormalClosure, "")
	if l := a.recv().GetPlayerLeft(); l == nil || l.PlayerId != wb.PlayerId {
		t.Fatalf("want Bob to go offline, got %v", l)
	}
}

// Alice mails Bob seeds from her door; the letter arrives after the delay
// and is still in Bob's mailbox, items and all, after a restart.
func TestMailBetweenNeighbors(t *testing.T) {
	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()
	dbPath := filepath.Join(t.TempDir(), "test.db")
	srv := startServer(t, dbPath)

	alice := dial(t, ctx, srv.url)
	aw := alice.join("Alice", tokenA)
	bob := dial(t, ctx, srv.url)
	bw := bob.join("Bob", tokenB)
	if len(bw.Mail) != 1 || bw.Mail[0].FromName != "Elm Street town hall" {
		t.Fatalf("Bob should start with a welcome letter, got %v", bw.Mail)
	}
	var seeds int64
	for _, it := range aw.Items {
		if it.TypeId == "tomato_seed" {
			seeds = it.Id
		}
	}
	bobHouse := bw.Plots[bw.HomePlotId-1].HouseNumber

	// New residents start at their front door, by the mailbox.
	alice.send(&pb.ClientMessage{Msg: &pb.ClientMessage_SendMail{SendMail: &pb.SendMail{
		ToHouseNumber: bobHouse, Body: "For your garden",
		Items: []*pb.MailAttachment{{ItemId: seeds, Quantity: 3}},
	}}})

	var letter *pb.Letter
	for letter == nil {
		m := bob.recv()
		if u := m.GetMailUpdate(); u != nil && u.Arrived {
			letter = u.Letters[0]
		} else if e := m.GetError(); e != nil {
			t.Fatalf("server error: %s", e.Message)
		}
	}
	if letter.FromName != "Alice" || letter.Body != "For your garden" || len(letter.Items) != 1 || letter.Items[0].Quantity != 3 {
		t.Fatalf("letter: %v", letter)
	}

	srv.stop()
	srv = startServer(t, dbPath)
	defer srv.stop()
	bob = dial(t, ctx, srv.url)
	bw = bob.join("Bob", tokenB)
	var kept *pb.Letter
	for _, l := range bw.Mail {
		if l.Id == letter.Id {
			kept = l
		}
	}
	if kept == nil || len(kept.Items) != 1 || kept.Items[0].TypeId != "tomato_seed" {
		t.Fatalf("letter should survive a restart, got %v", bw.Mail)
	}
}
