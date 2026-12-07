using System;
using Porchlight.Client.Networking;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// One cell of a garden box and whatever is growing in it. Placeholder
    /// shapes until there is art: soil filling the cell, wooden boards on the
    /// sides with no box next door, and a crop that grows from a seed to a
    /// red tomato. Boxes side by side read as one bed because each draws wood
    /// only on its open sides (see <see cref="SetOpenSides"/>), plus a post
    /// to fill each inside corner.
    /// </summary>
    public sealed class TileView : MonoBehaviour
    {
        /// <summary>How tall the box stands, and how thick its boards are, in metres.</summary>
        public const float BoxHeight = 0.25f;
        public const float BoardThickness = 0.08f;
        const float SoilTop = 0.19f;

        // Tints for the grey dirt texture (Art.Soil), which averages about 0.9.
        static readonly Color SoilColor = new Color(0.40f, 0.28f, 0.18f);
        static readonly Color SoilHighlight = new Color(0.58f, 0.42f, 0.28f);
        static readonly Color WoodColor = new Color(0.66f, 0.47f, 0.29f);
        static readonly Color SeedColor = new Color(0.55f, 0.42f, 0.25f);
        static readonly Color SproutColor = new Color(0.55f, 0.8f, 0.35f);
        static readonly Color GrowingColor = new Color(0.2f, 0.6f, 0.2f);
        static readonly Color RipeColor = new Color(0.85f, 0.15f, 0.1f);

        NeighborhoodClient client;
        Renderer soil;
        Transform wood;
        Transform cropRoot;
        Renderer cropRenderer;
        bool highlighted;
        Sides open = (Sides)(-1);
        Corners posts = (Corners)(-1);

        /// <summary>The sides of a cell, in grid terms: x across, y from the street back.</summary>
        [Flags]
        public enum Sides { None = 0, PlusX = 1, MinusX = 2, PlusY = 4, MinusY = 8 }

        /// <summary>The corners of a cell, named by the grid directions they sit between.</summary>
        [Flags]
        public enum Corners { None = 0, PlusXPlusY = 1, PlusXMinusY = 2, MinusXPlusY = 4, MinusXMinusY = 8 }

        /// <summary>The plot this tile belongs to.</summary>
        public PlotView Plot { get; private set; }
        public int X { get; private set; }
        public int Y { get; private set; }

        /// <summary>The crop the server last reported, or null.</summary>
        public Crop Crop { get; private set; }

        public static TileView Create(Transform parent, PlotView plot, int x, int y, Vector3 localPos, NeighborhoodClient client)
        {
            // An unscaled root holds the collider over the whole box, so the
            // pointer finds the cell anywhere on it, boards included.
            var go = new GameObject($"Garden box {x},{y}");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(PlotView.TileSize, BoxHeight, PlotView.TileSize);
            box.center = new Vector3(0f, BoxHeight * 0.5f, 0f);

            var view = go.AddComponent<TileView>();
            view.Plot = plot;
            view.X = x;
            view.Y = y;
            view.client = client;
            view.soil = Shapes.Box(go.transform, "Soil", Vector3.zero, new Vector3(1f, SoilTop, 1f), SoilColor).GetComponent<Renderer>();
            view.soil.sharedMaterial = Art.Soil();
            view.wood = new GameObject("Wood").transform;
            view.wood.SetParent(go.transform, false);

            var crop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            crop.name = "Crop";
            Destroy(crop.GetComponent<Collider>()); // clicks go to the tile
            crop.transform.SetParent(go.transform, false);
            view.cropRoot = crop.transform;
            view.cropRenderer = crop.GetComponent<Renderer>();

            view.SetOpenSides(Sides.PlusX | Sides.MinusX | Sides.PlusY | Sides.MinusY, Corners.None);
            view.Apply(null);
            return view;
        }

        /// <summary>
        /// A lone garden box with nothing growing, wood on all four sides,
        /// for showing the item on its own (see <see cref="ItemModels"/>).
        /// It has no collider and no behaviour.
        /// </summary>
        public static GameObject Model(Transform parent)
        {
            var view = Create(parent, null, 0, 0, Vector3.zero, null);
            var go = view.gameObject;
            go.name = "Garden box";
            DestroyImmediate(go.GetComponent<Collider>());
            Destroy(view.cropRoot.gameObject);
            Destroy(view);
            return go;
        }

        public void Apply(Crop crop)
        {
            Crop = crop;
            cropRoot.gameObject.SetActive(crop != null);
            if (crop != null) Shapes.SetColor(cropRenderer, ColorFor(crop.Stage));
        }

        public void SetHighlighted(bool on)
        {
            if (highlighted == on) return;
            highlighted = on;
            Shapes.SetColor(soil, on ? SoilHighlight : SoilColor);
        }

        /// <summary>
        /// Rebuilds the wood for the sides with no box next door, and a post
        /// in each inside corner (where both neighbours along the corner have
        /// a box but the one across it doesn't), so the bed's edge has no gaps.
        /// </summary>
        public void SetOpenSides(Sides sides, Corners insideCorners)
        {
            if (sides == open && insideCorners == posts) return;
            open = sides;
            posts = insideCorners;
            for (var i = wood.childCount - 1; i >= 0; i--) Destroy(wood.GetChild(i).gameObject);

            // Cell +x is local +x and cell +y is local -z (see PlotMarker.CellLocal).
            const float half = 0.5f, t = BoardThickness, edge = half - t * 0.5f;
            var size = new Vector3(1f, BoxHeight, t);
            // Boards along x run the whole side; boards along z stop short of
            // the boards along x at the corners, so none overlap.
            if (Has(Sides.MinusY)) Board("Board -y", new Vector3(0f, 0f, edge), size);
            if (Has(Sides.PlusY)) Board("Board +y", new Vector3(0f, 0f, -edge), size);
            var front = Has(Sides.MinusY) ? t : 0f; // the +z end
            var back = Has(Sides.PlusY) ? t : 0f;   // the -z end
            var length = 1f - front - back;
            var mid = (back - front) * 0.5f;
            if (Has(Sides.PlusX)) Board("Board +x", new Vector3(edge, 0f, mid), new Vector3(t, BoxHeight, length));
            if (Has(Sides.MinusX)) Board("Board -x", new Vector3(-edge, 0f, mid), new Vector3(t, BoxHeight, length));

            var post = new Vector3(t, BoxHeight, t);
            if ((insideCorners & Corners.PlusXPlusY) != 0) Board("Post", new Vector3(edge, 0f, -edge), post);
            if ((insideCorners & Corners.PlusXMinusY) != 0) Board("Post", new Vector3(edge, 0f, edge), post);
            if ((insideCorners & Corners.MinusXPlusY) != 0) Board("Post", new Vector3(-edge, 0f, -edge), post);
            if ((insideCorners & Corners.MinusXMinusY) != 0) Board("Post", new Vector3(-edge, 0f, edge), post);

            // The soil stops just inside the boards, so their outer faces aren't shared with it.
            var inset = t - 0.002f;
            var minX = Has(Sides.MinusX) ? -half + inset : -half;
            var maxX = Has(Sides.PlusX) ? half - inset : half;
            var minZ = Has(Sides.PlusY) ? -half + inset : -half;
            var maxZ = Has(Sides.MinusY) ? half - inset : half;
            soil.transform.localPosition = new Vector3((minX + maxX) * 0.5f, SoilTop * 0.5f, (minZ + maxZ) * 0.5f);
            soil.transform.localScale = new Vector3(maxX - minX, SoilTop, maxZ - minZ);
        }

        bool Has(Sides side) => (open & side) != 0;

        void Board(string name, Vector3 baseCenter, Vector3 size) => Shapes.Box(wood, name, baseCenter, size, WoodColor);

        /// <summary>0 at planting, 1 when ripe, interpolated on the client's estimate of server time.</summary>
        public float Growth
        {
            get
            {
                if (Crop == null) return 0f;
                if (Crop.Stage == CropStage.Ripe) return 1f;
                var span = Crop.RipeAtMs - Crop.PlantedAtMs;
                if (span <= 0) return 1f;
                // Never show it as ripe before the server says so.
                return Mathf.Clamp((client.ServerNowMs - Crop.PlantedAtMs) / (float)span, 0f, 0.95f);
            }
        }

        public TimeSpan TimeUntilRipe =>
            Crop == null ? TimeSpan.Zero : TimeSpan.FromMilliseconds(Math.Max(0, Crop.RipeAtMs - client.ServerNowMs));

        void Update()
        {
            if (Crop == null) return;
            var size = Mathf.Lerp(0.12f, 0.6f, Growth) * PlotView.TileSize;
            cropRoot.localScale = Vector3.one * size;
            cropRoot.localPosition = Vector3.up * (SoilTop + size * 0.5f);
        }

        static Color ColorFor(CropStage stage) => stage switch
        {
            CropStage.Seed => SeedColor,
            CropStage.Sprout => SproutColor,
            CropStage.Growing => GrowingColor,
            CropStage.Ripe => RipeColor,
            _ => SeedColor,
        };
    }
}
