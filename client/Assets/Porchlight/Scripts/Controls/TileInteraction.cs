using System.Collections.Generic;
using Porchlight.Client.Economy;
using Porchlight.Client.Networking;
using Porchlight.Client.World;
using Porchlight.Protocol;
using UnityEngine;
using Rect = UnityEngine.Rect;

namespace Porchlight.Client.Controls
{
    /// <summary>
    /// Pointing at tiles: hover and left click highlight, right-click tap opens
    /// a context menu, double-click does the tile's main action. Every action
    /// is sent to the server as an intent; nothing changes until it replies.
    /// The menu is drawn with IMGUI as a placeholder until there is real UI.
    /// </summary>
    public sealed class TileInteraction : MonoBehaviour
    {
        const float MenuWidth = 220f;
        const float RowHeight = 26f;

        [SerializeField] Camera view;
        [SerializeField] PointerGestures gestures;
        [SerializeField] NeighborhoodClient client;
        Holdings holdings;

        TileView hovered;
        TileView selected;

        TileView menuTile;
        Rect menuRect;
        readonly List<MenuItem> menuItems = new List<MenuItem>();

        struct MenuItem
        {
            public string Label;
            public ClientMessage Intent; // null for a disabled info row
        }

        public void Bind(Camera camera, PointerGestures pointerGestures, NeighborhoodClient neighborhoodClient, Holdings playerHoldings)
        {
            view = camera;
            gestures = pointerGestures;
            client = neighborhoodClient;
            holdings = playerHoldings;
        }

        void Update()
        {
            if (view == null || gestures == null) return;

            var overMenu = menuTile != null && menuRect.Contains(ToGui(gestures.Position));
            var under = overMenu || gestures.CameraDragging ? null : TileUnderPointer();
            SetHovered(under);

            if (overMenu) return; // IMGUI handles clicks on the menu

            if (gestures.ContextTap)
            {
                if (under != null) OpenMenu(under, gestures.Position);
                else CloseMenu();
            }
            else if (gestures.LeftClick)
            {
                CloseMenu();
                SetSelected(under);
                if (gestures.LeftDoubleClick && under != null)
                {
                    var main = MainAction(under);
                    if (main != null) client.Send(main);
                }
            }
        }

        TileView TileUnderPointer()
        {
            var ray = view.ScreenPointToRay(gestures.Position);
            return Physics.Raycast(ray, out var hit, 200f) ? hit.collider.GetComponent<TileView>() : null;
        }

        void SetHovered(TileView tile)
        {
            if (hovered == tile) return;
            var previous = hovered;
            hovered = tile;
            Refresh(previous);
            Refresh(hovered);
        }

        void SetSelected(TileView tile)
        {
            var previous = selected;
            selected = tile;
            Refresh(previous);
            Refresh(selected);
        }

        void Refresh(TileView tile)
        {
            if (tile != null) tile.SetHighlighted(tile == hovered || tile == selected);
        }

        // ---- Actions ----

        static ClientMessage MainAction(TileView tile)
        {
            if (!tile.Plot.IsHome) return null; // the server would refuse anyway
            if (tile.Crop == null) return Plant(tile, "tomato");
            if (tile.Crop.Stage == CropStage.Ripe) return Harvest(tile);
            return null;
        }

        static ClientMessage Plant(TileView tile, string kind) => new ClientMessage
        {
            PlantSeed = new PlantSeed { PlotId = tile.Plot.Id, X = tile.X, Y = tile.Y, CropKind = kind },
        };

        static ClientMessage Harvest(TileView tile) => new ClientMessage
        {
            Harvest = new Protocol.Harvest { PlotId = tile.Plot.Id, X = tile.X, Y = tile.Y },
        };

        void BuildMenu(TileView tile)
        {
            menuItems.Clear();
            var crop = tile.Crop;
            if (!tile.Plot.IsHome)
            {
                var owner = string.IsNullOrEmpty(tile.Plot.OwnerName) ? "A vacant plot" : $"{tile.Plot.OwnerName}'s garden";
                var growing = crop == null ? "nothing planted" : $"{crop.Kind}, {crop.Stage.ToString().ToLowerInvariant()}";
                menuItems.Add(new MenuItem { Label = $"{owner}: {growing}" });
            }
            else if (crop == null)
            {
                var seeds = holdings != null ? holdings.Count(ContainerKind.Backpack, "tomato_seed") : 0;
                menuItems.Add(seeds > 0
                    ? new MenuItem { Label = $"Plant tomato ({seeds} seeds)", Intent = Plant(tile, "tomato") }
                    : new MenuItem { Label = "No tomato seeds: buy some at the produce stand" });
            }
            else if (crop.Stage == CropStage.Ripe)
            {
                menuItems.Add(new MenuItem { Label = $"Harvest {crop.Kind}", Intent = Harvest(tile) });
            }
            else
            {
                var left = tile.TimeUntilRipe;
                menuItems.Add(new MenuItem
                {
                    Label = $"{Capitalize(crop.Kind)}, {crop.Stage.ToString().ToLowerInvariant()}: ripe in {(int)left.TotalMinutes}:{left.Seconds:00}",
                });
            }
        }

        // ---- Menu ----

        void OpenMenu(TileView tile, Vector2 screenPos)
        {
            menuTile = tile;
            BuildMenu(tile);
            var gui = ToGui(screenPos);
            var height = RowHeight * (menuItems.Count + 1) + 8f;
            menuRect = new Rect(
                Mathf.Min(gui.x, Screen.width - MenuWidth),
                Mathf.Min(gui.y, Screen.height - height),
                MenuWidth, height);
        }

        void CloseMenu() => menuTile = null;

        void OnGUI()
        {
            if (menuTile == null) return;
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            {
                CloseMenu();
                return;
            }

            BuildMenu(menuTile); // keep the countdown and options live
            GUILayout.BeginArea(menuRect, $"{menuTile.Plot.Address}, tile {menuTile.X},{menuTile.Y}", GUI.skin.window);
            foreach (var item in menuItems)
            {
                if (item.Intent == null)
                {
                    GUILayout.Label(item.Label);
                }
                else if (GUILayout.Button(item.Label))
                {
                    client.Send(item.Intent);
                    CloseMenu();
                }
            }
            GUILayout.EndArea();
        }

        static Vector2 ToGui(Vector2 screen) => new Vector2(screen.x, Screen.height - screen.y);

        static string Capitalize(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
