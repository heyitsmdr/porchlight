package sim

import (
	"errors"
	"testing"
)

func testInventory() (*Inventory, *Container, *Container) {
	var next int64
	inv := newInventory("p1", func() int64 { next++; return next })
	return inv, inv.addContainer(Backpack), inv.addContainer(HouseStorage)
}

func TestInventoryAddMergesAndRespectsCapacity(t *testing.T) {
	inv, bp, _ := testInventory()
	if err := inv.Add(bp, "tomato", 10); err != nil {
		t.Fatal(err)
	}
	if err := inv.Add(bp, "tomato", 5); err != nil {
		t.Fatal(err)
	}
	if items := inv.In(bp); len(items) != 1 || items[0].Quantity != 15 {
		t.Fatalf("want one stack of 15, got %+v", items)
	}
	// The backpack holds 30 lb and a tomato weighs 6 oz, so 80 fit.
	if err := inv.Add(bp, "tomato", 66); !errors.Is(err, ErrNoRoom) {
		t.Fatalf("want ErrNoRoom, got %v", err)
	}
	if err := inv.Add(bp, "tomato", 65); err != nil {
		t.Fatalf("filling to capacity: %v", err)
	}
	left := bp.Kind.CapacityG() - inv.Used(bp)
	if err := inv.Add(bp, "tomato_seed", left); err != nil {
		t.Fatalf("filling the last %d g with seeds: %v", left, err)
	}
	if err := inv.Add(bp, "tomato_seed", 1); !errors.Is(err, ErrNoRoom) {
		t.Fatalf("a full backpack should refuse even a seed, got %v", err)
	}
	if err := inv.Add(bp, "anvil", 1); !errors.Is(err, ErrUnknownItem) {
		t.Fatalf("want ErrUnknownItem, got %v", err)
	}
	if err := inv.Add(bp, "tomato", 0); !errors.Is(err, ErrBadQuantity) {
		t.Fatalf("want ErrBadQuantity, got %v", err)
	}
}

func TestInventoryMoveSplitMergeAndStackAll(t *testing.T) {
	inv, bp, st := testInventory()
	inv.Add(bp, "tomato", 10)
	stack := inv.In(bp)[0]

	// Split within the backpack.
	if err := inv.Move(stack.ID, 4, bp.ID, 0); err != nil {
		t.Fatal(err)
	}
	if items := inv.In(bp); len(items) != 2 || items[0].Quantity != 6 || items[1].Quantity != 4 {
		t.Fatalf("want stacks of 6 and 4, got %+v", items)
	}
	split := inv.In(bp)[1]

	// Move a whole stack to storage: it keeps its ID.
	if err := inv.Move(split.ID, 0, st.ID, 0); err != nil {
		t.Fatal(err)
	}
	if items := inv.In(st); len(items) != 1 || items[0].ID != split.ID {
		t.Fatalf("want the split stack in storage, got %+v", items)
	}

	// Merge part of the backpack stack into the one in storage.
	if err := inv.Move(stack.ID, 2, st.ID, split.ID); err != nil {
		t.Fatal(err)
	}
	if split.Quantity != 6 || stack.Quantity != 4 {
		t.Fatalf("after merge: storage %d, backpack %d", split.Quantity, stack.Quantity)
	}
	// Merging into a stack in a different container than the target is refused.
	if err := inv.Move(stack.ID, 1, bp.ID, split.ID); !errors.Is(err, ErrCantStack) {
		t.Fatalf("want ErrCantStack, got %v", err)
	}
	if err := inv.Move(stack.ID, 99, st.ID, 0); !errors.Is(err, ErrBadQuantity) {
		t.Fatalf("want ErrBadQuantity, got %v", err)
	}

	// Split storage into three stacks, then stack them back up.
	inv.Move(split.ID, 1, st.ID, 0)
	inv.Move(split.ID, 1, st.ID, 0)
	inv.Add(st, "tomato_seed", 3)
	inv.StackAll(st)
	items := inv.In(st)
	if len(items) != 2 || inv.Count(st, "tomato") != 6 || inv.Count(st, "tomato_seed") != 3 {
		t.Fatalf("after stack all: %+v", items)
	}

	inv.takeChanges()
	inv.Move(stack.ID, 0, st.ID, split.ID) // the backpack stack disappears into storage
	changed, removed := inv.takeChanges()
	if len(changed) != 1 || changed[0].ID != split.ID || len(removed) != 1 || removed[0] != stack.ID {
		t.Fatalf("changes: %+v removed %v", changed, removed)
	}
}

func TestInventoryTakeUsesSmallestStacksFirst(t *testing.T) {
	inv, bp, _ := testInventory()
	inv.Add(bp, "tomato_seed", 10)
	big := inv.In(bp)[0]
	inv.Move(big.ID, 2, bp.ID, 0)
	if err := inv.Take(bp, "tomato_seed", 3); err != nil {
		t.Fatal(err)
	}
	if items := inv.In(bp); len(items) != 1 || items[0].ID != big.ID || items[0].Quantity != 7 {
		t.Fatalf("want the small stack used up first, got %+v", items)
	}
	if err := inv.Take(bp, "tomato_seed", 8); !errors.Is(err, ErrNotEnoughItems) {
		t.Fatalf("want ErrNotEnoughItems, got %v", err)
	}
}

func TestInventoryKeepsUnstackableItemsApart(t *testing.T) {
	saved := ItemTypes
	ItemTypes = append(append([]ItemType{}, saved...), ItemType{ID: "watering_can", Name: "Watering can", WeightG: pounds(1)})
	t.Cleanup(func() { ItemTypes = saved })

	inv, bp, st := testInventory()
	if err := inv.Add(bp, "watering_can", 3); err != nil {
		t.Fatal(err)
	}
	items := inv.In(bp)
	if len(items) != 3 {
		t.Fatalf("want three stacks of one, got %+v", items)
	}
	for _, it := range items {
		if it.Quantity != 1 {
			t.Fatalf("want stacks of one, got %+v", items)
		}
	}
	if err := inv.Move(items[0].ID, 0, bp.ID, items[1].ID); !errors.Is(err, ErrCantStack) {
		t.Fatalf("merging unstackable items: want ErrCantStack, got %v", err)
	}
	inv.StackAll(bp)
	if n := len(inv.In(bp)); n != 3 {
		t.Fatalf("stack all should leave unstackable items apart, got %d stacks", n)
	}
	if err := inv.Move(items[0].ID, 0, st.ID, 0); err != nil {
		t.Fatalf("moving one to storage: %v", err)
	}
}
