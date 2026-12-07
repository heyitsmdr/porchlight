package sim

import (
	"errors"
	"fmt"
	"sort"
	"strings"
)

// ItemType is a kind of item. The catalog is fixed in code for now.
type ItemType struct {
	ID          string
	Name        string
	Description string // shown in the item's details window
	WeightG     int64  // what one unit weighs, in grams
	Stackable   bool   // several can share one stack; if not, every stack is one item
	Placeable   bool   // can be placed in the world, such as a garden box on a plot
}

// Weights are kept in whole grams so the rules stay exact; players see
// pounds and ounces. pounds and ounces convert a US weight to grams.
func pounds(lb float64) int64 { return int64(lb*453.59237 + 0.5) }
func ounces(oz float64) int64 { return int64(oz*28.349523125 + 0.5) }

// ItemTypes is every item type in the game, in display order.
var ItemTypes = []ItemType{
	{
		ID: "tomato_seed", Name: "Tomato seed", WeightG: 1, Stackable: true,
		Description: "A tiny seed. Plant it in a garden box and it grows into a tomato plant.",
	},
	{
		ID: "tomato", Name: "Tomato", WeightG: ounces(6), Stackable: true,
		Description: "A ripe red tomato, fresh from the garden. The produce stand buys them.",
	},
	{
		ID: gardenBox, Name: "Garden box", WeightG: pounds(2), Stackable: true, Placeable: true,
		Description: "A raised wooden bed filled with soil. Place it on your plot to grow crops. " +
			"Boxes placed side by side join into one bed.",
	},
}

// gardenBox is the item placed to build a garden box on one cell, and
// what picking the box up gives back.
const gardenBox = "garden_box"

func itemType(id string) (ItemType, bool) {
	for _, t := range ItemTypes {
		if t.ID == id {
			return t, true
		}
	}
	return ItemType{}, false
}

func stackable(id string) bool {
	t, _ := itemType(id)
	return t.Stackable
}

// seedOf is the item type planted to grow a crop kind.
func seedOf(cropKind string) string { return cropKind + "_seed" }

// ContainerKind is what a container is, which sets its capacity and where
// it can be used from.
type ContainerKind int

const (
	Backpack     ContainerKind = iota + 1 // carried; usable anywhere
	HouseStorage                          // at home; usable only at the house
)

func (k ContainerKind) String() string {
	switch k {
	case Backpack:
		return "backpack"
	case HouseStorage:
		return "house_storage"
	}
	return fmt.Sprintf("ContainerKind(%d)", int(k))
}

// ParseContainerKind is the inverse of ContainerKind.String.
func ParseContainerKind(s string) (ContainerKind, error) {
	for _, k := range []ContainerKind{Backpack, HouseStorage} {
		if k.String() == s {
			return k, nil
		}
	}
	return 0, fmt.Errorf("unknown container kind %q", s)
}

// Name is how players see the container.
func (k ContainerKind) Name() string {
	switch k {
	case Backpack:
		return "Backpack"
	case HouseStorage:
		return "House storage"
	}
	return k.String()
}

// CapacityG is the most weight the container holds, in grams.
func (k ContainerKind) CapacityG() int64 {
	switch k {
	case Backpack:
		return pounds(30)
	case HouseStorage:
		return pounds(500)
	}
	return 0
}

// Container holds items.
type Container struct {
	ID      int64
	OwnerID string
	Kind    ContainerKind
}

// Item is a stack of one item type in one container.
type Item struct {
	ID          int64
	TypeID      string
	Quantity    int64
	ContainerID int64
}

// maxQuantity bounds a single request, to keep arithmetic far from overflow.
const maxQuantity = 1_000_000

// Errors returned for inventory intents the rules reject.
var (
	ErrNoSuchItem      = errors.New("you don't have that item")
	ErrNoSuchContainer = errors.New("you don't have that container")
	ErrBadQuantity     = errors.New("that quantity isn't valid")
	ErrNoRoom          = errors.New("not enough room")
	ErrNotEnoughItems  = errors.New("you don't have enough")
	ErrCantStack       = errors.New("those items can't be stacked together")
	ErrUnknownItem     = errors.New("unknown item type")
)

// Inventory is everything one player owns: their containers and the items
// in them. It records which items changed so they can be reported.
type Inventory struct {
	OwnerID    string
	Containers []*Container // ordered by ID
	Items      map[int64]*Item

	newID   func() int64
	changed map[int64]struct{}
}

func newInventory(owner string, newID func() int64) *Inventory {
	return &Inventory{OwnerID: owner, Items: map[int64]*Item{}, newID: newID, changed: map[int64]struct{}{}}
}

// Container returns one of the player's containers by ID.
func (inv *Inventory) Container(id int64) *Container {
	for _, c := range inv.Containers {
		if c.ID == id {
			return c
		}
	}
	return nil
}

// OfKind returns the player's first container of a kind.
func (inv *Inventory) OfKind(k ContainerKind) *Container {
	for _, c := range inv.Containers {
		if c.Kind == k {
			return c
		}
	}
	return nil
}

func (inv *Inventory) addContainer(k ContainerKind) *Container {
	c := &Container{ID: inv.newID(), OwnerID: inv.OwnerID, Kind: k}
	inv.Containers = append(inv.Containers, c)
	return c
}

// In lists the stacks in a container, ordered by ID.
func (inv *Inventory) In(c *Container) []*Item {
	var items []*Item
	for _, it := range inv.Items {
		if it.ContainerID == c.ID {
			items = append(items, it)
		}
	}
	sort.Slice(items, func(i, j int) bool { return items[i].ID < items[j].ID })
	return items
}

// Used is the weight of a container's items, in grams.
func (inv *Inventory) Used(c *Container) int64 {
	var used int64
	for _, it := range inv.Items {
		if it.ContainerID == c.ID {
			t, _ := itemType(it.TypeID)
			used += t.WeightG * it.Quantity
		}
	}
	return used
}

// Count is how many of an item type a container holds.
func (inv *Inventory) Count(c *Container, typeID string) int64 {
	var n int64
	for _, it := range inv.Items {
		if it.ContainerID == c.ID && it.TypeID == typeID {
			n += it.Quantity
		}
	}
	return n
}

func (inv *Inventory) roomFor(c *Container, typeID string, qty int64) error {
	t, ok := itemType(typeID)
	if !ok {
		return fmt.Errorf("%w %q", ErrUnknownItem, typeID)
	}
	if inv.Used(c)+t.WeightG*qty > c.Kind.CapacityG() {
		return fmt.Errorf("%w in your %s", ErrNoRoom, strings.ToLower(c.Kind.Name()))
	}
	return nil
}

// CanAdd reports whether qty of an item type would fit in a container.
func (inv *Inventory) CanAdd(c *Container, typeID string, qty int64) error {
	if qty < 1 || qty > maxQuantity {
		return ErrBadQuantity
	}
	return inv.roomFor(c, typeID, qty)
}

// Add puts new items into a container, topping up its oldest stack of the
// same type if there is one.
func (inv *Inventory) Add(c *Container, typeID string, qty int64) error {
	if err := inv.CanAdd(c, typeID, qty); err != nil {
		return err
	}
	if t, _ := itemType(typeID); !t.Stackable {
		for range qty {
			inv.put(&Item{ID: inv.newID(), TypeID: typeID, Quantity: 1, ContainerID: c.ID})
		}
		return nil
	}
	for _, it := range inv.In(c) {
		if it.TypeID == typeID {
			it.Quantity += qty
			inv.touch(it.ID)
			return nil
		}
	}
	inv.put(&Item{ID: inv.newID(), TypeID: typeID, Quantity: qty, ContainerID: c.ID})
	return nil
}

// Take removes qty of an item type from a container, from its smallest
// stacks first.
func (inv *Inventory) Take(c *Container, typeID string, qty int64) error {
	if qty < 1 || qty > maxQuantity {
		return ErrBadQuantity
	}
	if inv.Count(c, typeID) < qty {
		return ErrNotEnoughItems
	}
	var stacks []*Item
	for _, it := range inv.In(c) {
		if it.TypeID == typeID {
			stacks = append(stacks, it)
		}
	}
	sort.SliceStable(stacks, func(i, j int) bool { return stacks[i].Quantity < stacks[j].Quantity })
	for _, it := range stacks {
		n := min(qty, it.Quantity)
		inv.reduce(it, n)
		if qty -= n; qty == 0 {
			break
		}
	}
	return nil
}

// Remove takes qty from one stack. Zero takes the whole stack.
func (inv *Inventory) Remove(itemID, qty int64) (*Item, error) {
	it := inv.Items[itemID]
	if it == nil {
		return nil, ErrNoSuchItem
	}
	if qty == 0 {
		qty = it.Quantity
	}
	if qty < 0 || qty > it.Quantity {
		return nil, ErrBadQuantity
	}
	taken := *it
	taken.Quantity = qty
	inv.reduce(it, qty)
	return &taken, nil
}

// Move moves qty of a stack to a container, as described on the MoveItem
// message. Zero moves the whole stack.
func (inv *Inventory) Move(itemID, qty, toID, intoID int64) error {
	it := inv.Items[itemID]
	if it == nil {
		return ErrNoSuchItem
	}
	to := inv.Container(toID)
	if to == nil {
		return ErrNoSuchContainer
	}
	if qty == 0 {
		qty = it.Quantity
	}
	if qty < 1 || qty > it.Quantity {
		return ErrBadQuantity
	}

	var into *Item
	if intoID != 0 {
		into = inv.Items[intoID]
		switch {
		case into == nil:
			return ErrNoSuchItem
		case into.ID == it.ID || into.TypeID != it.TypeID || into.ContainerID != to.ID || !stackable(it.TypeID):
			return ErrCantStack
		}
	}
	if to.ID != it.ContainerID {
		if err := inv.roomFor(to, it.TypeID, qty); err != nil {
			return err
		}
	}

	switch {
	case into != nil:
		into.Quantity += qty
		inv.touch(into.ID)
		inv.reduce(it, qty)
	case qty == it.Quantity:
		if it.ContainerID == to.ID {
			return nil // nothing to do
		}
		it.ContainerID = to.ID
		inv.touch(it.ID)
	default:
		inv.reduce(it, qty)
		inv.put(&Item{ID: inv.newID(), TypeID: it.TypeID, Quantity: qty, ContainerID: to.ID})
	}
	return nil
}

// StackAll merges every stack of the same type in a container into its
// oldest stack of that type.
func (inv *Inventory) StackAll(c *Container) {
	first := map[string]*Item{}
	for _, it := range inv.In(c) {
		if !stackable(it.TypeID) {
			continue
		}
		if f := first[it.TypeID]; f != nil {
			f.Quantity += it.Quantity
			inv.touch(f.ID)
			inv.reduce(it, it.Quantity)
		} else {
			first[it.TypeID] = it
		}
	}
}

func (inv *Inventory) put(it *Item) {
	inv.Items[it.ID] = it
	inv.touch(it.ID)
}

func (inv *Inventory) reduce(it *Item, qty int64) {
	it.Quantity -= qty
	if it.Quantity <= 0 {
		delete(inv.Items, it.ID)
	}
	inv.touch(it.ID)
}

func (inv *Inventory) touch(id int64) { inv.changed[id] = struct{}{} }

// takeChanges returns the items that changed since the last call and the
// IDs of those that were removed.
func (inv *Inventory) takeChanges() (changed []*Item, removed []int64) {
	for id := range inv.changed {
		if it := inv.Items[id]; it != nil {
			changed = append(changed, it)
		} else {
			removed = append(removed, id)
		}
	}
	clear(inv.changed)
	sort.Slice(changed, func(i, j int) bool { return changed[i].ID < changed[j].ID })
	sort.Slice(removed, func(i, j int) bool { return removed[i] < removed[j] })
	return changed, removed
}
