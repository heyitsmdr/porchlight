using System.Collections.Generic;
using Porchlight.Protocol;
using UnityEngine;
using Rect = UnityEngine.Rect;

namespace Porchlight.Client.Economy
{
    /// <summary>
    /// Opens while the player stands at a shop: buy what it sells into the
    /// backpack, and sell it what it buys from the backpack. Placeholder
    /// IMGUI until there is real UI.
    /// </summary>
    public sealed class ShopWindow : MonoBehaviour
    {
        const int WindowId = 0x5409;

        Holdings holdings;
        Transform player;
        Rect windowRect;
        readonly Dictionary<string, string> amounts = new Dictionary<string, string>();

        public void Bind(Holdings playerHoldings, Transform playerCharacter)
        {
            holdings = playerHoldings;
            player = playerCharacter;
        }

        void OnGUI()
        {
            Hud.BeginGUI();
            var shop = holdings == null ? null : holdings.ShopAt(player.position);
            if (shop == null) return;
            if (windowRect.width == 0) windowRect = new Rect(Hud.Width - 340, 10, 320, 10);
            windowRect = Hud.KeepOnScreen(GUILayout.Window(WindowId, windowRect, _ => Draw(shop), shop.Name));
        }

        void Draw(Shop shop)
        {
            GUILayout.Label($"You have {holdings.Wallet?.Balance ?? 0} coins.");
            foreach (var offer in shop.Offers)
            {
                var type = holdings.Type(offer.TypeId);
                if (offer.SellPrice > 0)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"{type.Name}: {offer.SellPrice} coins", GUILayout.Width(150));
                    if (!amounts.TryGetValue(offer.TypeId, out var text)) text = "5";
                    amounts[offer.TypeId] = GUILayout.TextField(text, 5, GUILayout.Width(40));
                    if (GUILayout.Button("Buy") && long.TryParse(amounts[offer.TypeId], out var qty) && qty > 0)
                        holdings.Buy(shop.Id, offer.TypeId, qty);
                    GUILayout.EndHorizontal();
                }
                if (offer.BuyPrice > 0)
                {
                    var have = holdings.Count(ContainerKind.Backpack, offer.TypeId);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label($"Buys {type.Name}: {offer.BuyPrice} coins each (you carry {have})", GUILayout.Width(220));
                    GUI.enabled = have > 0;
                    if (GUILayout.Button("Sell all"))
                    {
                        var backpack = holdings.OfKind(ContainerKind.Backpack);
                        foreach (var it in holdings.In(backpack))
                            if (it.TypeId == offer.TypeId) holdings.Sell(shop.Id, it.Id);
                    }
                    GUI.enabled = true;
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.Label("Purchases go into your backpack.");
            GUI.DragWindow();
        }
    }
}
