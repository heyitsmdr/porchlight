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
    /// Pointing at things in the world. Double-click is the default way to
    /// use anything; right-click tap opens its menu. Two kinds of target:
    /// - garden tiles: hover and left click highlight them, and their actions
    ///   are sent to the server as intents; nothing changes until it replies;
    /// - <see cref="Interactable"/> objects such as the mailbox, which supply
    ///   their own main action and menu and show their own hover effect.
    /// The menu is drawn with IMGUI as a placeholder until there is real UI.
    /// </summary>
    public sealed class WorldInteraction : MonoBehaviour
    {
        const float MenuWidth = 220f;
        const float RowHeight = 26f;
        const int MenuWindowId = 0x3A20;

        [SerializeField] Camera view;
        [SerializeField] PointerGestures gestures;
        [SerializeField] NeighborhoodClient client;
        Holdings holdings;

        TileView hoveredTile;
        TileView selectedTile;
        Interactable hoveredThing;

        // The open menu belongs to one tile or one interactable.
        TileView menuTile;
        Interactable menuThing;
        Rect menuRect;

        bool focusMenu;   // bring the menu window to the front on the next OnGUI
        readonly List<MenuOption> menuItems = new List<MenuOption>();

        bool MenuOpen => menuTile != null || menuThing != null;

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

            // The Input System's pointer, not IMGUI's Event.mousePosition: IMGUI
            // only updates that on mouse events, which arrive after Update, so
            // it can be a click or more out of date here.
            var pointer = Hud.ToGui(gestures.Position);
            var overMenu = MenuOpen && menuRect.Contains(pointer);
            TileView tile = null;
            Interactable thing = null;
            if (!overMenu && !gestures.CameraDragging && !gestures.OverUi) Pick(out tile, out thing);
            SetHoveredTile(tile);
            SetHoveredThing(thing);

            if (overMenu) return; // IMGUI handles clicks on the menu

            if (gestures.ContextTap)
            {
                if (thing != null) OpenMenu(null, thing, pointer);
                else if (tile != null) OpenMenu(tile, null, pointer);
                else CloseMenu();
            }
            else if (gestures.LeftClick)
            {
                CloseMenu();
                SetSelectedTile(tile);
                if (!gestures.LeftDoubleClick) return;
                if (thing != null) thing.Primary?.Invoke();
                else if (tile != null && MainAction(tile) is { } main) client.Send(main);
            }
        }

        /// <summary>What is under the pointer: an interactable object, or a garden tile.</summary>
        void Pick(out TileView tile, out Interactable thing)
        {
            tile = null;
            thing = null;
            var ray = view.ScreenPointToRay(gestures.Position);
            if (!Physics.Raycast(ray, out var hit, 200f)) return;
            thing = hit.collider.GetComponentInParent<Interactable>();
            if (thing != null && !thing.isActiveAndEnabled) thing = null;
            if (thing == null) tile = hit.collider.GetComponent<TileView>();
        }

        void SetHoveredThing(Interactable thing)
        {
            if (hoveredThing == thing) return;
            if (hoveredThing != null) hoveredThing.SetHovered(false);
            hoveredThing = thing;
            if (hoveredThing != null) hoveredThing.SetHovered(true);
        }

        void SetHoveredTile(TileView tile)
        {
            if (hoveredTile == tile) return;
            var previous = hoveredTile;
            hoveredTile = tile;
            Refresh(previous);
            Refresh(hoveredTile);
        }

        void SetSelectedTile(TileView tile)
        {
            var previous = selectedTile;
            selectedTile = tile;
            Refresh(previous);
            Refresh(selectedTile);
        }

        void Refresh(TileView tile)
        {
            if (tile != null) tile.SetHighlighted(tile == hoveredTile || tile == selectedTile);
        }

        // ---- Tile actions ----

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

        System.Action Send(ClientMessage intent) => () => client.Send(intent);

        void BuildTileMenu(TileView tile)
        {
            var crop = tile.Crop;
            if (!tile.Plot.IsHome)
            {
                var owner = string.IsNullOrEmpty(tile.Plot.OwnerName) ? "A vacant plot" : $"{tile.Plot.OwnerName}'s garden";
                var growing = crop == null ? "nothing planted" : $"{crop.Kind}, {crop.Stage.ToString().ToLowerInvariant()}";
                menuItems.Add(new MenuOption($"{owner}: {growing}"));
            }
            else if (crop == null)
            {
                var seeds = holdings != null ? holdings.Count(ContainerKind.Backpack, "tomato_seed") : 0;
                menuItems.Add(seeds > 0
                    ? new MenuOption($"Plant tomato ({seeds} seeds)", Send(Plant(tile, "tomato")))
                    : new MenuOption("No tomato seeds: buy some at the produce stand"));
            }
            else if (crop.Stage == CropStage.Ripe)
            {
                menuItems.Add(new MenuOption($"Harvest {crop.Kind}", Send(Harvest(tile))));
            }
            else
            {
                var left = tile.TimeUntilRipe;
                menuItems.Add(new MenuOption(
                    $"{Capitalize(crop.Kind)}, {crop.Stage.ToString().ToLowerInvariant()}: ripe in {(int)left.TotalMinutes}:{left.Seconds:00}"));
            }
        }

        // ---- Menu ----

        void BuildMenu()
        {
            menuItems.Clear();
            if (menuThing != null) menuThing.BuildMenu?.Invoke(menuItems);
            else if (menuTile != null) BuildTileMenu(menuTile);
        }

        string MenuTitle => menuThing != null ? menuThing.Title : $"{menuTile.Plot.Address}, tile {menuTile.X},{menuTile.Y}";

        void OpenMenu(TileView tile, Interactable thing, Vector2 gui)
        {
            menuTile = tile;
            menuThing = thing;
            BuildMenu();
            var height = RowHeight * (menuItems.Count + 1) + 8f;
            menuRect = new Rect(
                Mathf.Min(gui.x, Hud.Width - MenuWidth),
                Mathf.Min(gui.y, Hud.Height - height),
                MenuWidth, height);
            focusMenu = true;
        }

        void CloseMenu()
        {
            menuTile = null;
            menuThing = null;
        }

        void OnGUI()
        {
            Hud.BeginGUI();
            if (!MenuOpen) return;
            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape)
            {
                CloseMenu();
                return;
            }

            BuildMenu(); // keep countdowns and options live
            // A window, like the inventory and mail, so IMGUI's window
            // ordering can't put another window's input ahead of it.
            menuRect = GUI.Window(MenuWindowId, menuRect, DrawMenu, MenuTitle);
            if (focusMenu && Event.current.type == EventType.Repaint)
            {
                GUI.BringWindowToFront(MenuWindowId);
                GUI.FocusWindow(MenuWindowId);
                focusMenu = false;
            }
        }

        void DrawMenu(int id)
        {
            System.Action chosen = null;
            foreach (var item in menuItems)
            {
                if (item.Action == null) GUILayout.Label(item.Label);
                else if (GUILayout.Button(item.Label))
                    chosen = item.Action;
            }
            if (chosen == null) return;
            CloseMenu();
            chosen();
        }

        static string Capitalize(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
