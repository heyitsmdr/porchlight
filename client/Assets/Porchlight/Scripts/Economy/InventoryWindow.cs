using System.Collections.Generic;
using System.Linq;
using Porchlight.Protocol;
using UnityEngine;
using Rect = UnityEngine.Rect;
using UnityEngine.InputSystem;

namespace Porchlight.Client.Economy
{
    /// <summary>
    /// The inventory window (I): every container side by side. Drag a stack
    /// onto another container to move it, or onto a stack of the same type
    /// to merge them. With a number in the quantity box, moves and merges
    /// take that many and split the stack. Placeholder IMGUI until there is
    /// real UI.
    /// </summary>
    public sealed class InventoryWindow : MonoBehaviour
    {
        const int WindowId = 0x1A7E;
        const float ColumnWidth = 300f;

        Holdings holdings;
        Transform player;
        bool open;
        Rect windowRect = new Rect(20, 200, 2 * ColumnWidth + 30, 420);
        string quantityText = "";
        readonly Dictionary<long, Vector2> scroll = new Dictionary<long, Vector2>();

        long dragging; // item ID being dragged, or 0
        GUIStyle bold;

        public void Bind(Holdings playerHoldings, Transform playerCharacter)
        {
            holdings = playerHoldings;
            player = playerCharacter;
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.iKey.wasPressedThisFrame && !Hud.Typing) open = !open;
        }

        void OnGUI()
        {
            Hud.BeginGUI();
            if (!open || holdings == null || holdings.Containers.Count == 0) return;
            windowRect = Hud.KeepOnScreen(GUI.Window(WindowId, windowRect, Draw, "Inventory (I)"));
        }

        void Draw(int id)
        {
            bold ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
            var e = Event.current;

            GUILayout.BeginHorizontal();
            GUILayout.Label("Quantity to move:", GUILayout.Width(110));
            quantityText = GUILayout.TextField(quantityText, 7, GUILayout.Width(60));
            GUILayout.Label(Quantity() > 0 ? $"moves and merges take {Quantity()}" : "blank moves whole stacks");
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Close", GUILayout.Width(60))) open = false;
            GUILayout.EndHorizontal();

            var shop = holdings.ShopAt(player.position);
            GUILayout.BeginHorizontal();
            foreach (var c in holdings.Containers) DrawContainer(c, shop);
            GUILayout.EndHorizontal();

            GUILayout.Label("Drag a stack onto a container to move it, or onto a matching stack to merge.");

            if (dragging != 0)
            {
                var it = holdings.Item(dragging);
                if (it == null || e.rawType == EventType.MouseUp)
                {
                    dragging = 0; // dropped somewhere that isn't a target
                }
                else
                {
                    GUI.Label(new Rect(e.mousePosition.x + 12, e.mousePosition.y, 200, 22),
                        $"{holdings.Type(it.TypeId).Name} × {(MoveAmount(it) > 0 ? MoveAmount(it) : it.Quantity)}", bold);
                    if (e.type == EventType.MouseDrag) e.Use();
                }
            }
            GUI.DragWindow(new Rect(0, 0, 10000, 20));
        }

        void DrawContainer(Container c, Shop shop)
        {
            var e = Event.current;
            var reachable = holdings.CanReach(c, player.position);
            var used = holdings.Used(c);

            GUILayout.BeginVertical(GUI.skin.box, GUILayout.Width(ColumnWidth));
            GUILayout.BeginHorizontal();
            GUILayout.Label(c.Name, bold);
            GUILayout.FlexibleSpace();
            GUI.enabled = reachable;
            if (GUILayout.Button("Stack all", GUILayout.Width(70))) holdings.StackAll(c.Id);
            GUI.enabled = true;
            GUILayout.EndHorizontal();

            // Capacity bar.
            var bar = GUILayoutUtility.GetRect(ColumnWidth - 12, 16);
            GUI.Box(bar, GUIContent.none);
            var fill = c.CapacityMl > 0 ? Mathf.Clamp01(used / (float)c.CapacityMl) : 0f;
            var old = GUI.color;
            GUI.color = fill > 0.9f ? new Color(1f, 0.5f, 0.4f) : new Color(0.5f, 0.85f, 0.5f);
            GUI.Box(new Rect(bar.x, bar.y, bar.width * fill, bar.height), GUIContent.none);
            GUI.color = old;
            GUI.Label(bar, $" {Holdings.Litres(used)} / {Holdings.Litres(c.CapacityMl)}");

            if (!reachable) GUILayout.Label("Walk to your front door to use your storage.");

            scroll.TryGetValue(c.Id, out var pos);
            pos = GUILayout.BeginScrollView(pos, GUILayout.Height(250));
            var stacks = holdings.In(c).ToList();
            if (stacks.Count == 0) GUILayout.Label("Empty");
            foreach (var it in stacks) DrawItem(c, it, reachable, shop);
            GUILayout.EndScrollView();
            scroll[c.Id] = pos;
            GUILayout.EndVertical();

            // Dropping anywhere else on the column moves the stack here.
            var column = GUILayoutUtility.GetLastRect();
            if (dragging != 0 && e.type == EventType.MouseUp && column.Contains(e.mousePosition))
            {
                var it = holdings.Item(dragging);
                if (it != null && reachable && it.ContainerId != c.Id) holdings.Move(it.Id, MoveAmount(it), c.Id);
                dragging = 0;
                e.Use();
            }
        }

        void DrawItem(Container c, Item it, bool reachable, Shop shop)
        {
            var e = Event.current;
            var type = holdings.Type(it.TypeId);
            var highlight = dragging == it.Id;

            var old = GUI.color;
            if (highlight) GUI.color = new Color(0.7f, 0.85f, 1f);
            GUILayout.BeginHorizontal(GUI.skin.box);
            GUI.color = old;
            GUILayout.Label(type.Name, GUILayout.Width(100));
            GUILayout.Label($"× {it.Quantity}", GUILayout.Width(55));
            GUILayout.Label(Holdings.Litres(type.VolumeMl * it.Quantity), GUILayout.Width(50));
            GUI.enabled = reachable;
            if (GUILayout.Button(new GUIContent("½", "Split the stack in half"), GUILayout.Width(24)) && it.Quantity > 1)
                holdings.Move(it.Id, it.Quantity / 2, c.Id);
            GUI.enabled = true;
            var offer = shop?.Offers.FirstOrDefault(o => o.TypeId == it.TypeId);
            if (c.Kind == ContainerKind.Backpack && offer != null && offer.BuyPrice > 0 &&
                GUILayout.Button(new GUIContent($"Sell {offer.BuyPrice}c", $"Sell to the {shop.Name}"), GUILayout.Width(60)))
                holdings.Sell(shop.Id, it.Id, MoveAmount(it));
            GUILayout.EndHorizontal();

            var row = GUILayoutUtility.GetLastRect();
            if (!reachable) return;
            if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition) && e.mousePosition.x < row.x + 210)
            {
                dragging = it.Id;
                e.Use();
            }
            else if (dragging != 0 && dragging != it.Id && e.type == EventType.MouseUp && row.Contains(e.mousePosition))
            {
                var from = holdings.Item(dragging);
                if (from != null && from.TypeId == it.TypeId) holdings.Move(from.Id, MoveAmount(from), c.Id, it.Id);
                else if (from != null && from.ContainerId != c.Id) holdings.Move(from.Id, MoveAmount(from), c.Id);
                dragging = 0;
                e.Use();
            }
        }

        long Quantity() => long.TryParse(quantityText, out var q) && q > 0 ? q : 0;

        /// <summary>How many of a stack a move takes: the quantity box, or the whole stack.</summary>
        long MoveAmount(Item it)
        {
            var q = Quantity();
            return q > 0 ? System.Math.Min(q, it.Quantity) : 0;
        }
    }
}
