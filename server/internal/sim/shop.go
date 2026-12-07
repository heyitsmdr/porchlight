package sim

import (
	"errors"
	"fmt"
	"math"
)

// Shop is an NPC shop. NPC shops have unlimited stock and coins: they are
// the economy's floor, not players.
type Shop struct {
	ID     string
	Name   string
	X, Z   float64
	Reach  float64 // how close a player must stand to trade
	Offers []ShopOffer
}

// ShopOffer is what a shop sells and buys one item type for, per unit.
// Zero means it doesn't.
type ShopOffer struct {
	TypeID    string
	SellPrice int64
	BuyPrice  int64
}

const (
	standID    = "produce-stand"
	standReach = 3.0
)

// Prototype prices, in coins.
const (
	seedPrice   = 2
	tomatoPrice = 5
	boxPrice    = 15 // a garden box
)

// Errors returned for shop intents the rules reject.
var (
	ErrNoSuchShop    = errors.New("there is no such shop")
	ErrTooFar        = errors.New("you're too far away")
	ErrNotForSale    = errors.New("that isn't for sale here")
	ErrNotBought     = errors.New("this shop doesn't buy that")
	ErrNotInBackpack = errors.New("you can only sell from your backpack")
)

// placeShops opens the shops the map places. The map says where a shop
// stands; the server decides what it trades.
func (n *Neighborhood) placeShops() {
	n.shops = nil
	for _, ms := range n.mapData.Shops {
		switch ms.ID {
		case standID:
			n.shops = append(n.shops, &Shop{
				ID:    standID,
				Name:  n.townName() + " produce stand",
				X:     ms.X,
				Z:     ms.Z,
				Reach: standReach,
				Offers: []ShopOffer{
					{TypeID: seedOf("tomato"), SellPrice: seedPrice},
					{TypeID: "tomato", BuyPrice: tomatoPrice},
					{TypeID: gardenBox, SellPrice: boxPrice},
				},
			})
		default:
			n.log.Warn("the map places a shop the server doesn't know", "map", n.mapData.Name, "shop", ms.ID)
		}
	}
}

func (n *Neighborhood) shop(id string) *Shop {
	for _, s := range n.shops {
		if s.ID == id {
			return s
		}
	}
	return nil
}

func (s *Shop) offer(typeID string) ShopOffer {
	for _, o := range s.Offers {
		if o.TypeID == typeID {
			return o
		}
	}
	return ShopOffer{}
}

// near reports whether a resident is within reach of a point.
func near(r *Resident, x, z, reach float64) bool {
	return math.Hypot(r.X-x, r.Z-z) <= reach
}

// atShop returns the shop if the player is standing at it.
func (n *Neighborhood) atShop(playerID, shopID string) (*Shop, error) {
	shop := n.shop(shopID)
	if shop == nil {
		return nil, ErrNoSuchShop
	}
	r := n.residents[playerID]
	if r == nil || !near(r, shop.X, shop.Z, shop.Reach) {
		return nil, fmt.Errorf("%w: walk up to the %s to trade", ErrTooFar, shop.Name)
	}
	return shop, nil
}

func (n *Neighborhood) buy(p Player, shopID, typeID string, qty int64) error {
	shop, err := n.atShop(p.ID, shopID)
	if err != nil {
		return err
	}
	price := shop.offer(typeID).SellPrice
	if price <= 0 {
		return ErrNotForSale
	}
	w, inv := n.wallets[p.ID], n.inventories[p.ID]
	backpack := inv.OfKind(Backpack)
	if err := inv.CanAdd(backpack, typeID, qty); err != nil {
		return err
	}
	if w.Balance < price*qty {
		return ErrNotEnoughCoins
	}
	t, _ := itemType(typeID)
	if _, err := n.post(w, JournalEntry{
		Kind: EntryPurchase, Amount: -price * qty,
		Description:  fmt.Sprintf("Bought %d × %s", qty, t.Name),
		Counterparty: shop.Name, TypeID: typeID, Quantity: qty, UnitPrice: price,
	}); err != nil {
		return err
	}
	inv.Add(backpack, typeID, qty)
	n.log.Info("bought", "player", p.Name, "item", typeID, "quantity", qty, "coins", price*qty)
	return nil
}

func (n *Neighborhood) sell(p Player, shopID string, itemID, qty int64) error {
	shop, err := n.atShop(p.ID, shopID)
	if err != nil {
		return err
	}
	w, inv := n.wallets[p.ID], n.inventories[p.ID]
	it := inv.Items[itemID]
	if it == nil {
		return ErrNoSuchItem
	}
	if it.ContainerID != inv.OfKind(Backpack).ID {
		return ErrNotInBackpack
	}
	price := shop.offer(it.TypeID).BuyPrice
	if price <= 0 {
		return ErrNotBought
	}
	taken, err := inv.Remove(itemID, qty)
	if err != nil {
		return err
	}
	t, _ := itemType(taken.TypeID)
	n.post(w, JournalEntry{
		Kind: EntrySale, Amount: price * taken.Quantity,
		Description:  fmt.Sprintf("Sold %d × %s", taken.Quantity, t.Name),
		Counterparty: shop.Name, TypeID: taken.TypeID, Quantity: taken.Quantity, UnitPrice: price,
	})
	n.collectRent(w, "Overdue rent")
	n.log.Info("sold", "player", p.Name, "item", taken.TypeID, "quantity", taken.Quantity, "coins", price*taken.Quantity)
	return nil
}
