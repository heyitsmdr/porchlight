using System.Collections.Generic;
using Porchlight.Client.Maps;
using Porchlight.Client.Networking;
using Porchlight.Client.UI;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Draws one plot from server state, on its marker in the map scene: the
    /// house and porch light, garden boxes on the cells that have one, and a
    /// nameplate over the roof with the address and, if someone lives there,
    /// their name. The map decides where the plot is and the server decides what
    /// is on it; this holds no game rules. The lawn and path are scenery in
    /// the map. An invisible ground collider over the lot lets the pointer
    /// find any cell, and a cursor shows the one it is on.
    /// </summary>
    public sealed class PlotView : MonoBehaviour
    {
        public const float TileSize = 1f;
        // Soft, see-through tints: warm cream where you can build, muted red where you can't.
        static readonly Color CursorFree = new Color(1f, 0.96f, 0.85f, 0.42f);
        static readonly Color CursorBlocked = new Color(0.95f, 0.5f, 0.42f, 0.38f);

        NeighborhoodClient client;
        NeighborhoodView neighborhood;
        readonly Dictionary<(int, int), TileView> tiles = new Dictionary<(int, int), TileView>();
        HouseView house;
        Nameplate nameplate;
        bool ownerHome;
        bool smoking;
        GameObject cursor;

        public int Id { get; private set; }
        public int StreetId { get; private set; }
        public int HouseNumber { get; private set; }
        /// <summary>The plot's grid in cells: across, and from the street back.</summary>
        public int Width { get; private set; }
        public int Height { get; private set; }
        public string OwnerId { get; private set; }
        public string OwnerName { get; private set; }

        /// <summary>The size class of the house here, and the biggest the plot allows.</summary>
        public HouseSize HouseSize { get; private set; }
        public HouseSize MaxHouseSize { get; private set; }

        /// <summary>The marker in the map scene this plot is built on.</summary>
        public PlotMarker Marker { get; private set; }

        /// <summary>The spot on the front path by the door, in world space, from the server.</summary>
        public Vector3 Door { get; private set; }

        /// <summary>True when the signed-in player lives here.</summary>
        public bool IsHome => !string.IsNullOrEmpty(OwnerId) && OwnerId == client.PlayerId;

        public string StreetName => neighborhood.StreetName(StreetId);
        public string Address => $"{HouseNumber} {StreetName}";

        public static PlotView Create(PlotMarker marker, Plot plot, NeighborhoodView neighborhood, NeighborhoodClient client)
        {
            var go = new GameObject($"Plot {plot.Id}");
            go.transform.SetParent(marker.transform, false);
            var view = go.AddComponent<PlotView>();
            view.client = client;
            view.neighborhood = neighborhood;
            view.Marker = marker;
            view.Id = plot.Id;
            view.Width = plot.Width;
            view.Height = plot.Height;

            view.HouseSize = HouseSizes.Parse(plot.HouseSize);
            view.house = HouseView.Create(go.transform, HouseSizes.Footprint(view.HouseSize));
            view.BuildGround();

            view.nameplate = Nameplates.Add(go.transform, view.house.LabelAnchor, "", "house");
            view.Apply(plot);
            return view;
        }

        /// <summary>Applies a full plot from the server: owner, house and every garden box.</summary>
        public void Apply(Plot plot)
        {
            StreetId = plot.StreetId;
            HouseNumber = plot.HouseNumber;
            OwnerId = plot.OwnerId;
            OwnerName = plot.OwnerName;
            MaxHouseSize = HouseSizes.Parse(plot.MaxHouseSize);
            Door = new Vector3(plot.DoorX, 0f, plot.DoorZ);
            var size = HouseSizes.Parse(plot.HouseSize);
            if (size != HouseSize) RebuildHouse(size);
            house.SetOccupied(!string.IsNullOrEmpty(OwnerId));
            house.CanEnter = IsHome;
            house.SetDoorName(OwnerName);
            house.SetMailFlag(plot.MailFlagUp);
            house.SetMailboxOpen(plot.MailboxOpen);
            // The plot lists every garden box, so any other box here has gone.
            var listed = new HashSet<(int, int)>();
            foreach (var tile in plot.Tiles)
            {
                listed.Add((tile.X, tile.Y));
                ApplyTile(tile, false);
            }
            foreach (var key in new List<(int, int)>(tiles.Keys))
                if (!listed.Contains(key)) ApplyTile(new Tile { X = key.Item1, Y = key.Item2 }, false);
            foreach (var view in tiles.Values) RefreshWood(view);
            RefreshLabel();
        }

        /// <summary>Applies one cell from the server: a garden box appears, changes or goes.</summary>
        public void ApplyTile(Tile tile) => ApplyTile(tile, true);

        void ApplyTile(Tile tile, bool refreshWood)
        {
            var key = (tile.X, tile.Y);
            tiles.TryGetValue(key, out var view);
            var had = view != null;
            if (!tile.GardenBox)
            {
                if (view != null)
                {
                    // A box picked up just now pops out; one gone when the plot loads just goes.
                    if (refreshWood)
                    {
                        WorldSounds.PickedUp(view.transform.position);
                        view.enabled = false;
                        PopIn.Out(view.transform);
                    }
                    else Destroy(view.gameObject);
                }
                tiles.Remove(key);
            }
            else
            {
                if (view == null)
                {
                    view = TileView.Create(transform, this, tile.X, tile.Y, Marker.CellLocal(tile.X, tile.Y), client);
                    tiles[key] = view;
                    // A box placed just now pops in; ones already there when the plot loads don't.
                    if (refreshWood)
                    {
                        PopIn.Play(view.transform);
                        WorldSounds.Placed(view.transform.position);
                    }
                }
                view.Apply(tile.Crop);
            }
            // A box coming or going changes the wood around it and its neighbours.
            if (!refreshWood || had == tile.GardenBox) return;
            for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
                if (tiles.TryGetValue((tile.X + dx, tile.Y + dy), out var near)) RefreshWood(near);
        }

        /// <summary>Whether a cell has a garden box.</summary>
        public bool HasBox(int x, int y) => tiles.ContainsKey((x, y));

        /// <summary>
        /// Boxes that share a side form one bed: wood goes only on sides with
        /// no box next door, and a post fills each inside corner.
        /// </summary>
        void RefreshWood(TileView view)
        {
            int x = view.X, y = view.Y;
            bool px = HasBox(x + 1, y), mx = HasBox(x - 1, y), py = HasBox(x, y + 1), my = HasBox(x, y - 1);
            var sides = TileView.Sides.None;
            if (!px) sides |= TileView.Sides.PlusX;
            if (!mx) sides |= TileView.Sides.MinusX;
            if (!py) sides |= TileView.Sides.PlusY;
            if (!my) sides |= TileView.Sides.MinusY;
            var corners = TileView.Corners.None;
            if (px && py && !HasBox(x + 1, y + 1)) corners |= TileView.Corners.PlusXPlusY;
            if (px && my && !HasBox(x + 1, y - 1)) corners |= TileView.Corners.PlusXMinusY;
            if (mx && py && !HasBox(x - 1, y + 1)) corners |= TileView.Corners.MinusXPlusY;
            if (mx && my && !HasBox(x - 1, y - 1)) corners |= TileView.Corners.MinusXMinusY;
            view.SetOpenSides(sides, corners);
        }

        /// <summary>The garden box on a cell, or null.</summary>
        public TileView TileAt(int x, int y) => tiles.TryGetValue((x, y), out var view) ? view : null;

        /// <summary>Whether the house, at its current size, covers a cell.</summary>
        public bool HouseCellsContain(Vector2Int cell) => Marker.HouseCells(HouseSize).Contains(cell);

        /// <summary>Whether nothing can be placed on a cell: the house or the front walk is there.</summary>
        public bool Blocked(int x, int y) => Marker.Blocked(x, y, HouseSize);

        /// <summary>Shows the pointer's cell, or hides the cursor when null.</summary>
        public void ShowCursor(Vector2Int? cell)
        {
            cursor.SetActive(cell.HasValue);
            if (!cell.HasValue) return;
            var c = cell.Value;
            cursor.transform.localPosition = Marker.CellLocal(c.x, c.y) + Vector3.up * 0.015f;
            Shapes.SetColor(cursor.GetComponent<Renderer>(), Blocked(c.x, c.y) ? CursorBlocked : CursorFree);
        }

        // An invisible slab over the whole lot, just above the lawn, so the
        // pointer can find empty cells; garden boxes stand above it and win.
        void BuildGround()
        {
            var lot = Marker.LotLocal;
            var ground = new GameObject("Ground");
            ground.transform.SetParent(transform, false);
            ground.transform.localPosition = new Vector3(lot.center.x, 0f, lot.center.y);
            var box = ground.AddComponent<BoxCollider>();
            box.size = new Vector3(lot.width, 0.02f, lot.height);
            ground.AddComponent<PlotGround>().Plot = this;

            // A flat quad lying on the ground, a touch bigger than the cell so its soft edge reaches the lines.
            cursor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            cursor.name = "Cell cursor";
            Destroy(cursor.GetComponent<Collider>());
            cursor.transform.SetParent(transform, false);
            cursor.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            cursor.transform.localScale = Vector3.one * TileSize * 1.08f;
            var r = cursor.GetComponent<Renderer>();
            r.sharedMaterial = Art.CellCursor();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            Shapes.SetColor(r, CursorFree);
            cursor.SetActive(false);
        }

        /// <summary>Whether the owner is online: their porch light is on.</summary>
        public void SetOwnerHome(bool home)
        {
            ownerHome = home;
            house.SetPorchLight(home);
        }

        /// <summary>Whether someone is inside the house and online: smoke rises from the chimney.</summary>
        public void SetChimneySmoke(bool on)
        {
            smoking = on;
            house.SetChimneySmoke(on);
        }

        /// <summary>Swaps the house for one of another size. Apply sets the rest of its state again.</summary>
        void RebuildHouse(HouseSize size)
        {
            HouseSize = size;
            Destroy(house.gameObject);
            house = HouseView.Create(transform, HouseSizes.Footprint(size));
            house.SetPorchLight(ownerHome);
            house.SetChimneySmoke(smoking);
            if (nameplate != null) nameplate.Offset = house.LabelAnchor;
        }

        public HouseView House => house;

        void RefreshLabel()
        {
            // "1 Elm Street", or "1 Elm Street (Pixyl)" once someone lives there.
            nameplate.text = string.IsNullOrEmpty(OwnerId) || string.IsNullOrEmpty(OwnerName)
                ? Address
                : $"{Address} ({OwnerName})";
        }
    }
}
