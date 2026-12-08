package sim

import (
	"context"
	"errors"
	"fmt"
	"log/slog"
	"strings"
	"sync/atomic"
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/maps"
	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

// sessionBuffer is how many outgoing messages a session may have queued
// before the neighborhood treats the client as stuck and drops it.
const sessionBuffer = 256

// finalSaveTimeout bounds the save made when the neighborhood stops.
const finalSaveTimeout = 10 * time.Second

// Player is an authenticated account. Signing in happens before a player
// reaches the neighborhood, so the simulation never sees credentials.
type Player struct {
	ID   string
	Name string
}

// Session is one connected client. The neighborhood writes to Out and
// closes it when the session ends, for any reason.
type Session struct {
	Player Player
	Out    <-chan *pb.ServerMessage

	out chan *pb.ServerMessage
}

type intent struct {
	session *Session
	msg     *pb.ClientMessage
}

// Neighborhood runs one neighborhood's simulation. All state is owned by
// the Run goroutine; everything else talks to it through channels.
type Neighborhood struct {
	id        string
	mapData   *maps.Map      // the map this neighborhood is laid out on
	streets   map[int]string // street ID to this neighborhood's name for it
	plots     []*Plot        // plots[i].ID == i+1
	shops     []*Shop
	buildings []*Building
	solids    []Obstacle // what characters can't walk through; nil until worked out (see obstacles)

	tick      time.Duration
	saveEvery time.Duration
	save      SaveFunc
	now       func() time.Time
	log       *slog.Logger
	journal   JournalFunc

	rentAmount int64
	rentEvery  time.Duration
	mailDelay  time.Duration

	joins   chan *Session
	leaves  chan *Session
	intents chan intent
	calls   chan func() // work handed back to the simulation goroutine
	done    chan struct{}

	sessions  map[*Session]struct{}
	online    map[string]*Session  // player ID to their current session
	residents map[string]*Resident // player ID to where they are, online or not
	usingMail map[string]bool      // player IDs with their mail window open

	// Holdings of everyone who lives here, by player ID.
	wallets     map[string]*Wallet
	inventories map[string]*Inventory
	treasury    int64

	// Every letter on its way or in a mailbox, by ID.
	letters map[int64]*Letter

	// Last IDs handed out. Items, containers and letters share one sequence.
	nextObjectID  int64
	nextJournalID int64

	// unsaved holds journal entries that may not be in storage yet.
	// savedJournalID is the newest entry the saver has written; entries up
	// to it are dropped from unsaved at the next snapshot.
	unsaved        []JournalEntry
	savedJournalID atomic.Int64

	// dirty means state changed since the last snapshot was handed to the saver.
	dirty bool
	// saveFailed is set by the saver when a write fails, so the next save
	// interval tries again even if nothing else changed.
	saveFailed atomic.Bool
}

// Config sets up a neighborhood.
type Config struct {
	ID string // defaults to "dev"
	// Map is the neighborhood's map: its plots, addresses, walkable area
	// and shops. Required. A new neighborhood takes its street names from it.
	Map       *maps.Map
	GrowTimes map[string]time.Duration
	Tick      time.Duration

	// Save, if set, is called with a snapshot every SaveEvery while state
	// has changed, and once more when Run returns. It runs on its own
	// goroutine and never blocks the tick loop.
	Save      SaveFunc
	SaveEvery time.Duration // defaults to 10s

	// Journal, if set, reads saved wallet journal entries.
	Journal JournalFunc

	RentAmount int64         // coins per rent period; defaults to 20
	RentEvery  time.Duration // defaults to 24h

	MailDelay time.Duration // how long a letter takes to arrive; defaults to 1m

	// The last item and journal IDs already used in storage, for a new
	// neighborhood. Restore takes them from the snapshot instead.
	LastObjectID, LastJournalID int64

	Now func() time.Time // defaults to time.Now
	Log *slog.Logger     // defaults to slog.Default()
}

func (cfg *Config) defaults() {
	if cfg.ID == "" {
		cfg.ID = "dev"
	}
	if cfg.SaveEvery <= 0 {
		cfg.SaveEvery = 10 * time.Second
	}
	if cfg.RentAmount <= 0 {
		cfg.RentAmount = 20
	}
	if cfg.RentEvery <= 0 {
		cfg.RentEvery = 24 * time.Hour
	}
	if cfg.MailDelay <= 0 {
		cfg.MailDelay = defaultMailDelay
	}
	if cfg.Now == nil {
		cfg.Now = time.Now
	}
	if cfg.Log == nil {
		cfg.Log = slog.Default()
	}
}

// NewNeighborhood makes a fresh neighborhood with a vacant plot for every
// plot on its map. Call Run to start it.
func NewNeighborhood(cfg Config) *Neighborhood {
	cfg.defaults()
	n := newNeighborhood(cfg, cfg.ID)
	for _, mp := range cfg.Map.Plots {
		p := n.addPlot(mp, cfg.GrowTimes)
		p.PlaceBoxes(mp.Soil)
	}
	n.placeShops()
	n.placeBuildings()
	n.nextObjectID, n.nextJournalID = cfg.LastObjectID, cfg.LastJournalID
	n.dirty = true // a new neighborhood hasn't been saved yet
	return n
}

// Restore rebuilds a neighborhood from a saved snapshot. cfg.Map must be
// the map the snapshot names; cfg supplies the rules and timing.
//
// Saved plots find their place on the map by address (street and house
// number), so plots can move in the map's scene without losing anything.
// A saved address the map no longer has is an error, so nobody loses
// their home to a map edit, and so is a house bigger than its plot now
// allows. Plots the map gained are added, vacant, with their starting
// garden box.
//
// Plots saved before plots had a grid (Grid false) kept only a garden; it
// becomes the map's starting garden box, and its crops move onto the grid
// with it. Boxes or crops a map edit left under the house, on the front
// walk or off the lot are dropped with a warning.
func Restore(cfg Config, s *Snapshot) (*Neighborhood, error) {
	cfg.defaults()
	if s.Map != cfg.Map.Name {
		return nil, fmt.Errorf("neighborhood %s uses map %q, but map %q was loaded", s.ID, s.Map, cfg.Map.Name)
	}
	n := newNeighborhood(cfg, s.ID)
	for id, name := range s.Streets {
		n.streets[id] = name
	}
	onMap := map[address]maps.Plot{}
	for _, mp := range cfg.Map.Plots {
		onMap[address{mp.Street, mp.House}] = mp
	}
	now := cfg.Now()
	for i, ps := range s.Plots {
		if ps.ID != i+1 {
			return nil, fmt.Errorf("plot %d is stored at position %d; plot IDs must run 1..n", ps.ID, i+1)
		}
		at := address{ps.Street, ps.Number}
		mp, ok := onMap[at]
		if !ok {
			return nil, fmt.Errorf("neighborhood %s has house %d on street %d, but map %s doesn't; put the plot back in the scene and re-export",
				s.ID, ps.Number, ps.Street, cfg.Map.Name)
		}
		delete(onMap, at)
		p := n.addPlot(mp, cfg.GrowTimes)
		if p.ID != ps.ID {
			return nil, fmt.Errorf("plot %d restored as %d", ps.ID, p.ID)
		}
		p.OwnerID, p.OwnerName = ps.OwnerID, ps.OwnerName
		if ps.HouseSize != "" {
			if !ps.HouseSize.Fits(p.MaxHouse) {
				return nil, fmt.Errorf("neighborhood %s has a size %s house at house %d on street %d, but map %s allows houses up to %s there; give the plot room again and re-export",
					s.ID, ps.HouseSize, ps.Number, ps.Street, cfg.Map.Name, p.MaxHouse)
			}
			p.HouseSize = ps.HouseSize
		}
		boxes, crops := ps.Boxes, ps.Crops
		if !ps.Grid {
			boxes, crops = gardenOnGrid(mp.Soil, crops)
			n.dirty = true
		}
		if p.OwnerID == "" && !sameCells(boxes, mp.Soil) {
			// Nobody has worked a vacant plot, so it always starts as the map
			// says, even after the map's starting bed changes.
			boxes, crops = nil, nil
			p.PlaceBoxes(mp.Soil)
			n.dirty = true
		}
		for _, c := range boxes {
			if _, err := p.PlaceBox(c.X, c.Y); err != nil && !errors.Is(err, ErrAlreadyBox) {
				n.log.Warn("dropped a garden box the map no longer has room for", "neighborhood", s.ID, "address", n.address(p), "x", c.X, "y", c.Y, "why", err)
				n.dirty = true
			}
		}
		for _, c := range crops {
			t, err := p.Tile(c.X, c.Y)
			if err != nil || !t.Box {
				n.log.Warn("dropped a crop with no garden box under it", "neighborhood", s.ID, "address", n.address(p), "x", c.X, "y", c.Y)
				n.dirty = true
				continue
			}
			t.Crop = &Crop{Kind: c.Kind, PlantedAt: c.PlantedAt, RipeAt: c.RipeAt}
			t.reported = t.Crop.StageAt(now)
		}
	}
	for _, mp := range cfg.Map.Plots {
		if _, added := onMap[address{mp.Street, mp.House}]; added {
			p := n.addPlot(mp, cfg.GrowTimes)
			p.PlaceBoxes(mp.Soil)
			n.log.Info("added a plot from the map", "neighborhood", s.ID, "address", n.address(p))
			n.dirty = true
		}
	}
	for _, rs := range s.Residents {
		if n.homeOf(rs.PlayerID) == nil {
			continue // no longer lives here
		}
		n.residents[rs.PlayerID] = &Resident{PlayerID: rs.PlayerID, X: rs.X, Z: rs.Z, Heading: rs.Heading, Inside: rs.Inside, InBuilding: rs.InBuilding}
	}
	n.placeShops()
	n.placeBuildings()
	if err := n.restoreHoldings(s); err != nil {
		return nil, err
	}
	n.restoreMail(s, now)
	for _, p := range n.plots {
		n.refreshMailbox(p) // nobody is connected yet, so this only sets it
	}
	return n, nil
}

// address is where a plot is on its map: a street ID and a house number.
type address struct{ street, house int }

// gardenOnGrid moves a garden saved before plots had a grid onto the
// grid: the garden becomes the starting box, and garden tile x, y becomes
// cell bed.X+x, bed.Y+y.
func gardenOnGrid(bed maps.Cells, crops []CropSnapshot) ([]Cell, []CropSnapshot) {
	var boxes []Cell
	for y := 0; y < bed.Depth; y++ {
		for x := 0; x < bed.Width; x++ {
			boxes = append(boxes, Cell{X: bed.X + x, Y: bed.Y + y})
		}
	}
	moved := make([]CropSnapshot, len(crops))
	for i, c := range crops {
		c.X, c.Y = c.X+bed.X, c.Y+bed.Y
		if c.X-bed.X >= bed.Width || c.Y-bed.Y >= bed.Depth {
			c.X, c.Y = -1, -1 // outside the old garden: dropped on restore
		}
		moved[i] = c
	}
	return boxes, moved
}

// sameCells reports whether boxes are exactly the cells of bed.
func sameCells(boxes []Cell, bed maps.Cells) bool {
	if bed.Empty() {
		return len(boxes) == 0
	}
	if len(boxes) != bed.Width*bed.Depth {
		return false
	}
	for _, c := range boxes {
		if !bed.Contains(c.X, c.Y) {
			return false
		}
	}
	return true
}

// addPlot adds a vacant plot from the map, with the next ID and a bare
// grid; callers put its garden boxes down.
func (n *Neighborhood) addPlot(mp maps.Plot, growTimes map[string]time.Duration) *Plot {
	p := NewPlot(mp.Lot.Width, mp.Lot.Depth, growTimes)
	p.ID, p.Street, p.Number, p.Door, p.Site = len(n.plots)+1, mp.Street, mp.House, mp.Door, mp
	p.HouseSize, p.MaxHouse = maps.HouseS, mp.MaxHouse
	n.plots = append(n.plots, p)
	n.solids = nil
	return p
}

// setHouseSize changes the size of the house on a plot, within the
// biggest the map allows there, and tells everyone. Nothing calls it from
// play yet: buying a bigger house comes later.
func (n *Neighborhood) setHouseSize(p *Plot, size maps.HouseSize) error {
	if !size.Fits(p.MaxHouse) {
		return fmt.Errorf("%w: plot %s allows houses up to %s, not %s", ErrHouseTooBig, n.address(p), p.MaxHouse, size)
	}
	if p.HouseSize == size {
		return nil
	}
	cells := p.Site.HouseCells(size)
	for i := range p.Tiles {
		if t := &p.Tiles[i]; t.Box && cells.Contains(t.X, t.Y) {
			return ErrHouseBlocked
		}
	}
	p.HouseSize = size
	n.dirty = true
	n.broadcastPlot(p)
	n.solids = nil
	n.broadcast(&pb.ServerMessage{Msg: &pb.ServerMessage_ObstacleUpdate{
		ObstacleUpdate: &pb.ObstacleUpdate{Obstacles: obstaclesToProto(n.obstacles())},
	}})
	return nil
}

func newNeighborhood(cfg Config, id string) *Neighborhood {
	streets := make(map[int]string, len(cfg.Map.Streets))
	for _, s := range cfg.Map.Streets {
		streets[s.ID] = s.Name
	}
	return &Neighborhood{
		id:          id,
		mapData:     cfg.Map,
		streets:     streets,
		tick:        cfg.Tick,
		saveEvery:   cfg.SaveEvery,
		save:        cfg.Save,
		now:         cfg.Now,
		log:         cfg.Log,
		journal:     cfg.Journal,
		rentAmount:  cfg.RentAmount,
		rentEvery:   cfg.RentEvery,
		mailDelay:   cfg.MailDelay,
		letters:     make(map[int64]*Letter),
		calls:       make(chan func(), 16),
		wallets:     make(map[string]*Wallet),
		inventories: make(map[string]*Inventory),
		joins:       make(chan *Session),
		leaves:      make(chan *Session),
		intents:     make(chan intent, 64),
		done:        make(chan struct{}),
		sessions:    make(map[*Session]struct{}),
		online:      make(map[string]*Session),
		residents:   make(map[string]*Resident),
		usingMail:   make(map[string]bool),
	}
}

// Run ticks the simulation until ctx is cancelled, then saves a final snapshot.
func (n *Neighborhood) Run(ctx context.Context) {
	defer close(n.done)
	ticker := time.NewTicker(n.tick)
	defer ticker.Stop()

	var saveTick <-chan time.Time
	saves := make(chan *Snapshot, 1)
	saverDone := make(chan struct{})
	if n.save != nil {
		t := time.NewTicker(n.saveEvery)
		defer t.Stop()
		saveTick = t.C
		go n.saver(saves, saverDone)
	} else {
		close(saverDone)
	}

	defer func() {
		for s := range n.sessions {
			n.drop(s)
		}
		close(saves)
		<-saverDone
		if n.save != nil && (n.dirty || n.saveFailed.Load()) {
			sctx, cancel := context.WithTimeout(context.Background(), finalSaveTimeout)
			defer cancel()
			if err := n.save(sctx, n.snapshot()); err != nil {
				n.log.Error("final save failed", "neighborhood", n.id, "err", err)
			} else {
				n.log.Info("saved neighborhood", "neighborhood", n.id)
			}
		}
	}()

	for {
		select {
		case <-ctx.Done():
			return
		case s := <-n.joins:
			n.join(s)
		case s := <-n.leaves:
			if _, ok := n.sessions[s]; ok {
				n.drop(s)
			}
		case in := <-n.intents:
			if _, ok := n.sessions[in.session]; ok {
				n.handle(in)
				n.sendInventoryChanges(in.session.Player.ID)
			}
		case fn := <-n.calls:
			fn()
		case <-ticker.C:
			now := n.now()
			for _, p := range n.plots {
				for _, t := range p.Advance(now) {
					n.broadcastTile(p, t, now)
				}
			}
			n.chargeRent(now)
			n.deliverMail(now)
		case <-saveTick:
			if n.saveFailed.Swap(false) {
				n.dirty = true
			}
			if !n.dirty {
				continue
			}
			select {
			case saves <- n.snapshot():
				n.dirty = false
			default:
				// The saver is still writing the last one; try next interval.
			}
		}
	}
}

func (n *Neighborhood) saver(saves <-chan *Snapshot, done chan<- struct{}) {
	defer close(done)
	for s := range saves {
		ctx, cancel := context.WithTimeout(context.Background(), finalSaveTimeout)
		err := n.save(ctx, s)
		cancel()
		if err != nil {
			n.log.Error("save failed", "neighborhood", n.id, "err", err)
			n.saveFailed.Store(true)
			continue
		}
		if len(s.Journal) > 0 {
			n.savedJournalID.Store(s.Journal[len(s.Journal)-1].ID)
		}
	}
}

func (n *Neighborhood) join(s *Session) {
	// One session per player: a new sign-in replaces the old one.
	if old := n.online[s.Player.ID]; old != nil {
		n.sendError(old, "you signed in from somewhere else")
		n.drop(old)
	}

	home := n.homeOf(s.Player.ID)
	switch {
	case home == nil:
		home = n.vacantPlot()
		if home == nil {
			n.sendError(s, "this neighborhood is full")
			close(s.out)
			return
		}
		home.OwnerID, home.OwnerName = s.Player.ID, s.Player.Name
		n.dirty = true
		n.log.Info("assigned plot", "player", s.Player.Name, "plot", home.ID, "address", n.address(home))
		n.broadcastPlot(home)
	case home.OwnerName != s.Player.Name:
		home.OwnerName = s.Player.Name
		n.broadcastPlot(home)
	}

	// A player who signed out inside a house comes back inside it, unless
	// they may no longer go in; the same for a building that has gone.
	r := n.resident(s.Player.ID, home)
	if r.Inside != 0 && !n.mayEnter(s.Player.ID, n.plot(int32(r.Inside))) {
		n.putOutside(r, r.Heading, n.now())
	}
	if r.InBuilding != "" && n.building(r.InBuilding) == nil {
		r.InBuilding = ""
		n.putOutside(r, r.Heading, n.now())
	}
	n.settle(s.Player)
	n.inventories[s.Player.ID].takeChanges() // the Welcome carries everything
	n.sessions[s] = struct{}{}
	n.online[s.Player.ID] = s
	n.broadcastExcept(s, &pb.ServerMessage{Msg: &pb.ServerMessage_PlayerJoined{PlayerJoined: &pb.PlayerJoined{
		Player: n.playerToProto(s),
	}}})

	now := n.now()
	w := &pb.Welcome{
		ServerTimeMs:    now.UnixMilli(),
		PlayerId:        s.Player.ID,
		HomePlotId:      int32(home.ID),
		Plots:           make([]*pb.Plot, len(n.plots)),
		Bounds:          rectToProto(n.Bounds()),
		Map:             n.mapData.Name,
		MapVersion:      n.mapData.Version,
		Obstacles:       obstaclesToProto(n.obstacles()),
		CharacterRadius: CharacterRadius,
	}
	for _, st := range n.mapData.Streets {
		w.Streets = append(w.Streets, &pb.Street{Id: int32(st.ID), Name: n.streetName(st.ID)})
	}
	for i, p := range n.plots {
		w.Plots[i] = n.plotToProto(p, now)
	}
	for _, o := range n.online {
		w.Players = append(w.Players, n.playerToProto(o))
	}
	w.ItemTypes = itemTypesToProto()
	inv := n.inventories[s.Player.ID]
	for _, c := range inv.Containers {
		w.Containers = append(w.Containers, containerToProto(c))
		for _, it := range inv.In(c) {
			w.Items = append(w.Items, itemToProto(it))
		}
	}
	w.Wallet = n.walletToProto(n.wallets[s.Player.ID])
	for _, sh := range n.shops {
		w.Shops = append(w.Shops, shopToProto(sh))
	}
	for _, b := range n.buildings {
		w.Buildings = append(w.Buildings, buildingToProto(b))
	}
	w.Mail = n.deliveredMail(s.Player.ID)
	n.send(s, &pb.ServerMessage{Msg: &pb.ServerMessage_Welcome{Welcome: w}})
	n.log.Info("player joined", "player", s.Player.Name, "address", n.address(home), "players", len(n.sessions))
}

func (n *Neighborhood) homeOf(playerID string) *Plot {
	for _, p := range n.plots {
		if p.OwnerID == playerID {
			return p
		}
	}
	return nil
}

func (n *Neighborhood) vacantPlot() *Plot {
	for _, p := range n.plots {
		if p.OwnerID == "" {
			return p
		}
	}
	return nil
}

func (n *Neighborhood) plot(id int32) *Plot {
	if id < 1 || int(id) > len(n.plots) {
		return nil
	}
	return n.plots[id-1]
}

func (n *Neighborhood) address(p *Plot) string {
	return fmt.Sprintf("%d %s", p.Number, n.streetName(p.Street))
}

// streetName is this neighborhood's name for a street on its map.
func (n *Neighborhood) streetName(id int) string {
	if name := n.streets[id]; name != "" {
		return name
	}
	return fmt.Sprintf("Street %d", id)
}

// townName names the neighborhood in letters and journals (the town
// hall, the treasury): for now, after its first street.
func (n *Neighborhood) townName() string {
	first := 0
	for _, s := range n.mapData.Streets {
		if first == 0 || s.ID < first {
			first = s.ID
		}
	}
	return n.streetName(first)
}

// Join registers a new session for a signed-in player. It returns nil if
// the neighborhood has stopped.
func (n *Neighborhood) Join(ctx context.Context, player Player) *Session {
	out := make(chan *pb.ServerMessage, sessionBuffer)
	s := &Session{Player: player, Out: out, out: out}
	select {
	case n.joins <- s:
		return s
	case <-ctx.Done():
		return nil
	case <-n.done:
		return nil
	}
}

// Leave ends a session. Safe to call more than once.
func (n *Neighborhood) Leave(s *Session) {
	select {
	case n.leaves <- s:
	case <-n.done:
	}
}

// Submit queues a client intent.
func (n *Neighborhood) Submit(ctx context.Context, s *Session, msg *pb.ClientMessage) {
	select {
	case n.intents <- intent{session: s, msg: msg}:
	case <-ctx.Done():
	case <-n.done:
	}
}

func (n *Neighborhood) handle(in intent) {
	now := n.now()
	player := in.session.Player
	var err error
	switch m := in.msg.Msg.(type) {
	case *pb.ClientMessage_PlantSeed:
		err = n.plant(player, m.PlantSeed, now)
	case *pb.ClientMessage_Harvest:
		err = n.harvest(player, m.Harvest, now)
	case *pb.ClientMessage_PlaceGardenBox:
		err = n.placeGardenBox(player, m.PlaceGardenBox, now)
	case *pb.ClientMessage_PickUpGardenBox:
		err = n.pickUpGardenBox(player, m.PickUpGardenBox, now)
	case *pb.ClientMessage_Move:
		r := n.residents[player.ID]
		if r == nil {
			return
		}
		if n.move(r, m.Move, now) {
			n.dirty = true
			n.broadcastExcept(in.session, movedToProto(r))
		} else {
			n.send(in.session, movedToProto(r)) // snap the client back
		}
	case *pb.ClientMessage_Emote:
		// Cosmetic: one that is refused is dropped without an error.
		if r := n.residents[player.ID]; r != nil && r.emote(m.Emote.Name, now) {
			n.broadcastExcept(in.session, &pb.ServerMessage{Msg: &pb.ServerMessage_PlayerEmoted{
				PlayerEmoted: &pb.PlayerEmoted{PlayerId: player.ID, Name: m.Emote.Name},
			}})
		}
	case *pb.ClientMessage_MoveItem:
		err = n.moveItem(player, m.MoveItem)
	case *pb.ClientMessage_StackAll:
		err = n.stackAll(player, m.StackAll.ContainerId)
	case *pb.ClientMessage_BuyItem:
		err = n.buy(player, m.BuyItem.ShopId, m.BuyItem.TypeId, m.BuyItem.Quantity)
	case *pb.ClientMessage_SellItem:
		err = n.sell(player, m.SellItem.ShopId, m.SellItem.ItemId, m.SellItem.Quantity)
	case *pb.ClientMessage_GetWalletJournal:
		n.sendJournal(in.session, m.GetWalletJournal)
	case *pb.ClientMessage_SendMail:
		err = n.sendMail(player, m.SendMail, now)
	case *pb.ClientMessage_OpenLetter:
		err = n.openLetter(player, m.OpenLetter.LetterId)
	case *pb.ClientMessage_TakeLetterItems:
		err = n.takeLetterItems(player, m.TakeLetterItems.LetterId)
	case *pb.ClientMessage_DeleteLetter:
		err = n.deleteLetter(player, m.DeleteLetter.LetterId)
	case *pb.ClientMessage_UseMailbox:
		n.useMailbox(player, m.UseMailbox.Open)
	case *pb.ClientMessage_EnterHouse:
		err = n.enterHouse(in.session, m.EnterHouse.PlotId)
	case *pb.ClientMessage_EnterBuilding:
		err = n.enterBuilding(in.session, m.EnterBuilding.BuildingId)
	case *pb.ClientMessage_LeaveHouse:
		n.leaveHouse(in.session, float64(m.LeaveHouse.Heading), now)
	case *pb.ClientMessage_Join:
		// already joined; ignore repeats
	}
	if err != nil {
		n.sendError(in.session, err.Error())
	}
	// Reading mail, walking off and opening or closing the mail window can
	// all change how the player's mailbox looks.
	n.refreshMailbox(n.homeOf(player.ID))
}

func (n *Neighborhood) plant(player Player, m *pb.PlantSeed, now time.Time) error {
	p, err := n.ownPlot(player.ID, m.PlotId)
	if err != nil {
		return err
	}
	inv := n.inventories[player.ID]
	backpack, seed := inv.OfKind(Backpack), seedOf(m.CropKind)
	if _, known := p.GrowTimes[m.CropKind]; known && inv.Count(backpack, seed) < 1 {
		t, _ := itemType(seed)
		return fmt.Errorf("you have no %s in your backpack", strings.ToLower(t.Name)+"s")
	}
	t, err := p.Plant(int(m.X), int(m.Y), m.CropKind, now)
	if err != nil {
		return err
	}
	inv.Take(backpack, seed, 1)
	n.dirty = true
	n.log.Info("planted", "player", player.Name, "plot", p.ID, "x", t.X, "y", t.Y, "kind", t.Crop.Kind)
	n.broadcastTile(p, t, now)
	return nil
}

// ErrNoBoxes is returned when a player places a garden box without one in their backpack.
var ErrNoBoxes = errors.New("you have no garden boxes in your backpack; buy one at the produce stand")

// placeGardenBox builds a garden box on a free cell of the player's own
// plot, using one garden box item from their backpack.
func (n *Neighborhood) placeGardenBox(player Player, m *pb.PlaceGardenBox, now time.Time) error {
	p, err := n.ownPlot(player.ID, m.PlotId)
	if err != nil {
		return err
	}
	inv := n.inventories[player.ID]
	backpack := inv.OfKind(Backpack)
	if inv.Count(backpack, gardenBox) < 1 {
		return ErrNoBoxes
	}
	t, err := p.PlaceBox(int(m.X), int(m.Y))
	if err != nil {
		return err
	}
	inv.Take(backpack, gardenBox, 1)
	n.dirty = true
	n.log.Info("placed a garden box", "player", player.Name, "plot", p.ID, "x", t.X, "y", t.Y)
	n.broadcastTile(p, t, now)
	return nil
}

// pickUpGardenBox takes the garden box off a cell of the player's own plot
// and puts it back in their backpack as an item. Nothing may be planted
// in it, and the backpack needs room for it.
func (n *Neighborhood) pickUpGardenBox(player Player, m *pb.PickUpGardenBox, now time.Time) error {
	p, err := n.ownPlot(player.ID, m.PlotId)
	if err != nil {
		return err
	}
	x, y := int(m.X), int(m.Y)
	if err := p.CanRemoveBox(x, y); err != nil {
		return err
	}
	inv := n.inventories[player.ID]
	backpack := inv.OfKind(Backpack)
	if err := inv.CanAdd(backpack, gardenBox, 1); err != nil {
		return err
	}
	t, err := p.RemoveBox(x, y)
	if err != nil {
		return err
	}
	inv.Add(backpack, gardenBox, 1)
	n.dirty = true
	n.log.Info("picked up a garden box", "player", player.Name, "plot", p.ID, "x", t.X, "y", t.Y)
	n.broadcastTile(p, t, now)
	return nil
}

func (n *Neighborhood) harvest(player Player, m *pb.Harvest, now time.Time) error {
	p, err := n.ownPlot(player.ID, m.PlotId)
	if err != nil {
		return err
	}
	inv := n.inventories[player.ID]
	backpack := inv.OfKind(Backpack)
	// Check there's room before picking, so a full backpack leaves the crop growing.
	if t, err := p.Tile(int(m.X), int(m.Y)); err == nil && t.Crop != nil && t.Crop.StageAt(now) == StageRipe {
		if err := inv.CanAdd(backpack, t.Crop.Kind, 1); err != nil {
			return err
		}
	}
	t, c, err := p.Harvest(int(m.X), int(m.Y), now)
	if err != nil {
		return err
	}
	inv.Add(backpack, c.Kind, 1)
	n.dirty = true
	n.log.Info("harvested", "player", player.Name, "plot", p.ID, "x", t.X, "y", t.Y, "kind", c.Kind)
	n.broadcastTile(p, t, now)
	return nil
}

// ownPlot returns the plot if the session's player lives there.
func (n *Neighborhood) ownPlot(playerID string, id int32) (*Plot, error) {
	p := n.plot(id)
	if p == nil {
		return nil, ErrNoSuchPlot
	}
	if p.OwnerID != playerID {
		return nil, ErrNotYourPlot
	}
	return p, nil
}

func (n *Neighborhood) broadcastTile(p *Plot, t *Tile, now time.Time) {
	n.broadcast(&pb.ServerMessage{Msg: &pb.ServerMessage_TileUpdate{TileUpdate: &pb.TileUpdate{
		ServerTimeMs: now.UnixMilli(),
		PlotId:       int32(p.ID),
		Tile:         tileToProto(t, now),
	}}})
}

func (n *Neighborhood) broadcastPlot(p *Plot) {
	n.broadcast(&pb.ServerMessage{Msg: &pb.ServerMessage_PlotUpdate{PlotUpdate: &pb.PlotUpdate{
		ServerTimeMs: n.now().UnixMilli(),
		Plot:         n.plotToProto(p, n.now()),
	}}})
}

func (n *Neighborhood) broadcast(msg *pb.ServerMessage) {
	n.broadcastExcept(nil, msg)
}

func (n *Neighborhood) broadcastExcept(skip *Session, msg *pb.ServerMessage) {
	for s := range n.sessions {
		if s != skip {
			n.send(s, msg)
		}
	}
}

func (n *Neighborhood) sendError(s *Session, message string) {
	n.send(s, &pb.ServerMessage{Msg: &pb.ServerMessage_Error{Error: &pb.Error{Message: message}}})
}

// send queues a message without blocking the simulation. A client that
// can't keep up is dropped; it can reconnect and get a fresh Welcome.
func (n *Neighborhood) send(s *Session, msg *pb.ServerMessage) {
	select {
	case s.out <- msg:
	default:
		if _, ok := n.sessions[s]; ok {
			n.log.Warn("dropping slow client", "player", s.Player.Name)
			n.drop(s)
		}
	}
}

func (n *Neighborhood) drop(s *Session) {
	if _, ok := n.sessions[s]; !ok {
		return
	}
	delete(n.sessions, s)
	close(s.out)
	if n.online[s.Player.ID] != s {
		return
	}
	delete(n.online, s.Player.ID)
	delete(n.usingMail, s.Player.ID)
	n.refreshMailbox(n.homeOf(s.Player.ID))
	n.log.Info("player left", "player", s.Player.Name, "players", len(n.sessions))
	n.broadcast(&pb.ServerMessage{Msg: &pb.ServerMessage_PlayerLeft{PlayerLeft: &pb.PlayerLeft{PlayerId: s.Player.ID}}})
}
