using System.Collections.Generic;
using Porchlight.Client.Economy;
using Porchlight.Client.Networking;
using Porchlight.Client.UI;
using Porchlight.Client.World;
using Porchlight.Protocol;
using UnityEngine;
using UnityEngine.InputSystem;
using Rect = UnityEngine.Rect;

namespace Porchlight.Client.Controls
{
    /// <summary>
    /// Pointing at things in the world. Double-click is the default way to
    /// use anything; right-click tap opens its menu. Two kinds of target:
    /// - plot cells: garden boxes, and the bare ground of a plot (a cursor
    ///   shows the cell). Hover and left click highlight them, and their
    ///   actions are sent to the server as intents; nothing changes until it replies;
    /// - <see cref="Interactable"/> objects such as the mailbox, which supply
    ///   their own main action and menu and show their own hover effect.
    /// While placing garden boxes (<see cref="BeginPlacing"/>), a see-through
    /// box follows the pointer on the player's own plot instead, and left
    /// click places one. Dragging a garden box out of the inventory starts
    /// placing with the button still held, and letting go places it.
    /// Menus are the shared <see cref="PopupMenu"/>, the same as in windows.
    /// A placed item's menu ends with Details, which opens the item's
    /// details window.
    /// </summary>
    public sealed class WorldInteraction : MonoBehaviour
    {
        const string BoxItem = "garden_box";
        static readonly Color GhostFree = new Color(0.45f, 0.92f, 0.5f, 0.42f);
        static readonly Color GhostBlocked = new Color(0.95f, 0.42f, 0.36f, 0.42f);

        [SerializeField] Camera view;
        [SerializeField] PointerGestures gestures;
        [SerializeField] NeighborhoodClient client;
        Holdings holdings;
        System.Action<string> showDetails;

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

        bool MenuOpen => PopupMenu.IsOpen && PopupMenu.Owner == (object)this;

        // Placing garden boxes: a see-through box on the pointer's cell.
        bool placing;
        bool placingFromDrag;      // started by dragging out of the inventory: letting go places one
        GameObject ghost;
        Renderer ghostRenderer;
        PlotView lastPlacedPlot;   // the last cell sent, so a quick second click doesn't send it again
        Vector2Int lastPlacedCell;
        float lastPlacedTime;

        /// <summary>True while the player is placing garden boxes.</summary>
        public bool Placing => placing;

        public void Bind(Camera camera, PointerGestures pointerGestures, NeighborhoodClient neighborhoodClient, Holdings playerHoldings,
            System.Action<string> showItemDetails)
        {
            view = camera;
            gestures = pointerGestures;
            client = neighborhoodClient;
            holdings = playerHoldings;
            showDetails = showItemDetails;
        }

        void Update()
        {
            if (view == null || gestures == null) return;

            // The Input System's pointer, not IMGUI's Event.mousePosition: IMGUI
            // only updates that on mouse events, which arrive after Update, so
            // it can be a click or more out of date here.
            if (placing)
            {
                UpdatePlacing();
                return;
            }

            // A menu whose box or object has gone (picked up, rebuilt) closes.
            if (MenuOpen && menuTile == null && menuThing == null && menuGround == null) CloseMenu();

            TileView tile = null;
            Interactable thing = null;
            PlotView ground = null;
            var cell = Vector2Int.zero;
            // The menu is UI, so the pointer over it counts as over UI.
            if (!gestures.CameraDragging && !gestures.OverUi) Pick(out tile, out thing, out ground, out cell);
            SetHoveredTile(tile);
            SetHoveredThing(thing);
            SetHoveredGround(ground, cell);

            // Shift+G picks up whatever the pointer is on, if it can be picked up.
            var keys = Keyboard.current;
            if (keys != null && keys.gKey.wasPressedThisFrame && keys.shiftKey.isPressed && !Hud.Typing
                && tile != null && CanPickUp(tile))
            {
                CloseMenu();
                client.Send(PickUpBox(tile));
            }

            if (gestures.ContextTap)
            {
                if (thing != null) OpenMenu(null, thing);
                else if (tile != null) OpenMenu(tile, null);
                else if (ground != null) OpenMenu(null, null, ground, cell);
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

        // ---- Placing garden boxes ----

        /// <summary>Garden boxes in the backpack, ready to place.</summary>
        long Boxes => holdings != null ? holdings.Count(ContainerKind.Backpack, BoxItem) : 0;

        /// <summary>
        /// Starts placing garden boxes from the backpack. It carries on while
        /// any are left; right-click or Esc stops it. With
        /// <paramref name="fromDrag"/>, the left button is already held (a
        /// stack dragged out of the inventory): letting go places the first
        /// one, or stops placing if it is let go over a window.
        /// </summary>
        public void BeginPlacing(bool fromDrag = false)
        {
            if (Boxes <= 0) return;
            CloseMenu();
            SetHoveredTile(null);
            SetHoveredThing(null);
            SetHoveredGround(null, Vector2Int.zero);
            placing = true;
            placingFromDrag = fromDrag;
        }

        public void StopPlacing()
        {
            placing = false;
            placingFromDrag = false;
            if (ghost != null) ghost.SetActive(false);
            ModeBanner.Hide();
        }

        void OnDisable() => ModeBanner.Hide();

        void ShowPlacingBanner()
        {
            var boxes = Boxes;
            ModeBanner.Show("box", "pl-sys--shop", "Placing garden boxes", $"{boxes} left",
                new ModeBanner.Hint(placingFromDrag ? "Let go" : "Left-click", "on your plot to place"),
                new ModeBanner.Hint("Right-click", "or"),
                new ModeBanner.Hint("Esc", "to stop"));
        }

        void UpdatePlacing()
        {
            var kb = Keyboard.current;
            if (Boxes <= 0 || gestures.ContextTap || (kb != null && kb.escapeKey.wasPressedThisFrame))
            {
                StopPlacing();
                return;
            }
            var mouse = Mouse.current;
            var released = placingFromDrag && (mouse == null || !mouse.leftButton.isPressed);
            if (released)
            {
                placingFromDrag = false;
                if (gestures.OverUi)
                {
                    StopPlacing(); // dropped back on a window
                    return;
                }
            }
            ShowPlacingBanner();
            PlotView plot = null;
            var cell = Vector2Int.zero;
            if (!gestures.CameraDragging && !gestures.OverUi)
            {
                Pick(out var tile, out var thing, out var ground, out var groundCell);
                if (tile != null) { plot = tile.Plot; cell = new Vector2Int(tile.X, tile.Y); }
                else if (ground != null) { plot = ground; cell = groundCell; }
                if (thing != null || (plot != null && !plot.IsHome)) plot = null; // only your own plot
            }
            ShowGhost(plot, cell);
            var place = released || (!placingFromDrag && gestures.LeftClick);
            if (plot == null || !place || !CanPlace(plot, cell)) return;
            if (plot == lastPlacedPlot && cell == lastPlacedCell && Time.unscaledTime - lastPlacedTime < 1f) return;
            lastPlacedPlot = plot;
            lastPlacedCell = cell;
            lastPlacedTime = Time.unscaledTime;
            client.Send(PlaceBox(plot, cell));
        }

        static bool CanPlace(PlotView plot, Vector2Int cell) => !plot.Blocked(cell.x, cell.y) && !plot.HasBox(cell.x, cell.y);

        void ShowGhost(PlotView plot, Vector2Int cell)
        {
            if (plot == null)
            {
                if (ghost != null) ghost.SetActive(false);
                return;
            }
            if (ghost == null)
            {
                ghost = GameObject.CreatePrimitive(PrimitiveType.Cube);
                ghost.name = "Garden box preview";
                Destroy(ghost.GetComponent<Collider>());
                ghost.transform.localScale = new Vector3(PlotView.TileSize, TileView.BoxHeight, PlotView.TileSize) * 1.002f;
                ghostRenderer = ghost.GetComponent<Renderer>();
                ghostRenderer.sharedMaterial = Art.Ghost();
                ghostRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                ghostRenderer.receiveShadows = false;
            }
            ghost.SetActive(true);
            ghost.transform.SetParent(plot.transform, false);
            ghost.transform.localPosition = plot.Marker.CellLocal(cell.x, cell.y) + Vector3.up * (TileView.BoxHeight * 0.5f);
            ghost.transform.localRotation = Quaternion.identity;
            Shapes.SetColor(ghostRenderer, CanPlace(plot, cell) ? GhostFree : GhostBlocked);
        }

        /// <summary>What is under the pointer: an interactable object, a garden box, or a plot's bare ground and its cell.</summary>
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

        static ClientMessage PlaceBox(PlotView plot, Vector2Int cell) => new ClientMessage
        {
            PlaceGardenBox = new PlaceGardenBox { PlotId = plot.Id, X = cell.x, Y = cell.y },
        };

        /// <summary>Whether a garden box can go back in the backpack: it is yours and nothing is growing in it.</summary>
        static bool CanPickUp(TileView tile) => tile.Plot.IsHome && tile.Crop == null;

        static ClientMessage PickUpBox(TileView tile) => new ClientMessage
        {
            PickUpGardenBox = new PickUpGardenBox { PlotId = tile.Plot.Id, X = tile.X, Y = tile.Y },
        };

        System.Action Send(ClientMessage intent) => () => client.Send(intent);

        void BuildGroundMenu(List<MenuOption> items, PlotView plot, Vector2Int cell)
        {
            if (!plot.IsHome)
            {
                items.Add(new MenuOption(string.IsNullOrEmpty(plot.OwnerName) ? "A vacant plot" : $"{plot.OwnerName}'s plot"));
                return;
            }
            if (plot.HouseCellsContain(cell)) items.Add(new MenuOption("Your house stands here"));
            else if (plot.Blocked(cell.x, cell.y)) items.Add(new MenuOption("Keep the front walk clear"));
            else
            {
                var boxes = Boxes;
                items.Add(boxes > 0
                    ? new MenuOption($"Place garden box ({boxes} in backpack)", Send(PlaceBox(plot, cell)))
                    : new MenuOption("No garden boxes: buy some at the produce stand"));
            }
        }

        void BuildTileMenu(List<MenuOption> items, TileView tile)
        {
            var crop = tile.Crop;
            if (!tile.Plot.IsHome)
            {
                var owner = string.IsNullOrEmpty(tile.Plot.OwnerName) ? "A vacant plot" : $"{tile.Plot.OwnerName}'s garden";
                var growing = crop == null ? "nothing planted" : $"{crop.Kind}, {crop.Stage.ToString().ToLowerInvariant()}";
                items.Add(new MenuOption($"{owner}: {growing}"));
            }
            else if (crop == null)
            {
                var seeds = holdings != null ? holdings.Count(ContainerKind.Backpack, "tomato_seed") : 0;
                if (seeds > 0) items.Add(new MenuOption($"Plant tomato ({seeds} seeds)", Send(Plant(tile, "tomato"))));
                items.Add(new MenuOption("Pick up garden box (Shift+G)", Send(PickUpBox(tile))));
            }
            else
            {
                if (crop.Stage == CropStage.Ripe)
                {
                    items.Add(new MenuOption($"Harvest {crop.Kind}", Send(Harvest(tile))));
                }
                else
                {
                    var left = tile.TimeUntilRipe;
                    items.Add(new MenuOption(
                        $"{Capitalize(crop.Kind)}, {crop.Stage.ToString().ToLowerInvariant()}: ripe in {(int)left.TotalMinutes}:{left.Seconds:00}"));
                }
                items.Add(new MenuOption("Harvest it to pick up the box"));
            }
            items.Add(new MenuOption("Details", () => showDetails?.Invoke(BoxItem)));
        }

        // ---- Menu ----

        void BuildMenu(List<MenuOption> items)
        {
            if (menuThing != null) menuThing.BuildMenu?.Invoke(items);
            else if (menuTile != null) BuildTileMenu(items, menuTile);
            else if (menuGround != null) BuildGroundMenu(items, menuGround, menuCell);
        }

        string MenuTitle =>
            menuThing != null ? menuThing.Title :
            menuTile != null ? "Garden box" :
            $"{menuGround.Address}, cell {menuCell.x},{menuCell.y}";

        void OpenMenu(TileView tile, Interactable thing, PlotView ground = null, Vector2Int cell = default)
        {
            PopupMenu.Close(); // first, so closing an old menu doesn't forget the new target
            menuTile = tile;
            menuThing = thing;
            menuGround = ground;
            menuCell = cell;
            PopupMenu.OpenAtScreen(this, MenuTitle, BuildMenu, gestures.Position, closed: ForgetMenu);
        }

        void CloseMenu()
        {
            if (MenuOpen) PopupMenu.Close();
            ForgetMenu();
        }

        void ForgetMenu()
        {
            menuTile = null;
            menuThing = null;
            menuGround = null;
        }

        static string Capitalize(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
    }
}
