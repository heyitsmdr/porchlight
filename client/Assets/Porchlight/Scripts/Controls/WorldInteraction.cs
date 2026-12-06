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
    /// - plot cells: soil tiles, and the bare ground of a plot (a cursor shows
    ///   the cell). Hover and left click highlight them, and their actions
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
        PlotView hoveredGround;     // a plot whose bare ground is under the pointer
        Vector2Int hoveredCell;

        // The open menu belongs to one tile, one bare cell or one interactable.
        TileView menuTile;
        Interactable menuThing;
        PlotView menuGround;
        Vector2Int menuCell;
        Rect menuRect;

        bool focusMenu;   // bring the menu window to the front on the next OnGUI
        readonly List<MenuOption> menuItems = new List<MenuOption>();

        bool MenuOpen => menuTile != null || menuThing != null || menuGround != null;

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
            PlotView ground = null;
            var cell = Vector2Int.zero;
            if (!overMenu && !gestures.CameraDragging && !gestures.OverUi) Pick(out tile, out thing, out ground, out cell);
            SetHoveredTile(tile);
            SetHoveredThing(thing);
            SetHoveredGround(ground, cell);

            if (overMenu) return; // IMGUI handles clicks on the menu

            if (gestures.ContextTap)
            {
                if (thing != null) OpenMenu(null, thing, pointer);
                else if (tile != null) OpenMenu(tile, null, pointer);
                else if (ground != null) OpenGroundMenu(ground, cell, pointer);
                else CloseMenu();
            }
            else if (gestures.LeftClick)
            {
                CloseMenu();
                SetSelectedTile(tile);
                if (!gestures.LeftDoubleClick) return;
                if (thing != null) thing.Primary?.Invoke();
                else if (tile != null && MainAction(tile) is { } main) client.Send(main);
                else if (ground != null && GroundAction(ground, cell) is { } till) client.Send(till);
            }
        }

        /// <summary>What is under the pointer: an interactable object, a soil tile, or a plot's bare ground and its cell.</summary>
        void Pick(out TileView tile, out Interactable thing, out PlotView ground, out Vector2Int cell)
        {
            tile = null;
            thing = null;
            ground = null;
            cell = Vector2Int.zero;
            var ray = view.ScreenPointToRay(gestures.Position);
            if (!Physics.Raycast(ray, out var hit, 200f)) return;
            thing = hit.collider.GetComponentInParent<Interactable>();
            if (thing != null && !thing.isActiveAndEnabled) thing = null;
            if (thing != null) return;
            tile = hit.collider.GetComponent<TileView>();
            if (tile != null) return;
            var lot = hit.collider.GetComponent<PlotGround>();
            if (lot != null && lot.TryCell(hit.point, out cell)) ground = lot.Plot;
        }

        void SetHoveredGround(PlotView plot, Vector2Int cell)
        {
            if (hoveredGround == plot && hoveredCell == cell) return;
            if (hoveredGround != null && hoveredGround != plot) hoveredGround.ShowCursor(null);
            hoveredGround = plot;
            hoveredCell = cell;
            if (plot != null) plot.ShowCursor(cell);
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

        static ClientMessage Till(PlotView plot, Vector2Int cell) => new ClientMessage
        {
            TillSoil = new TillSoil { PlotId = plot.Id, X = cell.x, Y = cell.y },
        };

        static ClientMessage RemoveSoil(TileView tile) => new ClientMessage
        {
            RemoveSoil = new Protocol.RemoveSoil { PlotId = tile.Plot.Id, X = tile.X, Y = tile.Y },
        };

        /// <summary>Double-clicking bare ground on your own plot tills it.</summary>
        static ClientMessage GroundAction(PlotView plot, Vector2Int cell) =>
            plot.IsHome && !plot.Blocked(cell.x, cell.y) ? Till(plot, cell) : null;

        System.Action Send(ClientMessage intent) => () => client.Send(intent);

        void BuildGroundMenu(PlotView plot, Vector2Int cell)
        {
            if (!plot.IsHome)
            {
                menuItems.Add(new MenuOption(string.IsNullOrEmpty(plot.OwnerName) ? "A vacant plot" : $"{plot.OwnerName}'s plot"));
                return;
            }
            if (plot.HouseCellsContain(cell)) menuItems.Add(new MenuOption("Your house stands here"));
            else if (plot.Blocked(cell.x, cell.y)) menuItems.Add(new MenuOption("Keep the front walk clear"));
            else menuItems.Add(new MenuOption("Till soil", Send(Till(plot, cell))));
        }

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
                menuItems.Add(new MenuOption("Remove soil", Send(RemoveSoil(tile))));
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
            else if (menuGround != null) BuildGroundMenu(menuGround, menuCell);
        }

        string MenuTitle =>
            menuThing != null ? menuThing.Title :
            menuTile != null ? $"{menuTile.Plot.Address}, cell {menuTile.X},{menuTile.Y}" :
            $"{menuGround.Address}, cell {menuCell.x},{menuCell.y}";

        void OpenGroundMenu(PlotView plot, Vector2Int cell, Vector2 gui)
        {
            OpenMenu(null, null, gui, plot, cell);
        }

        void OpenMenu(TileView tile, Interactable thing, Vector2 gui, PlotView ground = null, Vector2Int cell = default)
        {
            menuTile = tile;
            menuThing = thing;
            menuGround = ground;
            menuCell = cell;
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
            menuGround = null;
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
