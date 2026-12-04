using System;
using Porchlight.Client.Networking;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// One soil tile and whatever is growing in it. Placeholder shapes until
    /// there is art: a brown slab, and a crop that grows from a seed to a red tomato.
    /// </summary>
    public sealed class TileView : MonoBehaviour
    {
        static readonly Color SoilColor = new Color(0.36f, 0.25f, 0.16f);
        static readonly Color SoilHighlight = new Color(0.52f, 0.38f, 0.25f);
        static readonly Color SeedColor = new Color(0.55f, 0.42f, 0.25f);
        static readonly Color SproutColor = new Color(0.55f, 0.8f, 0.35f);
        static readonly Color GrowingColor = new Color(0.2f, 0.6f, 0.2f);
        static readonly Color RipeColor = new Color(0.85f, 0.15f, 0.1f);

        NeighborhoodClient client;
        Renderer soil;
        Transform cropRoot;
        Renderer cropRenderer;
        MaterialPropertyBlock props;
        bool highlighted;

        /// <summary>The plot this tile belongs to.</summary>
        public PlotView Plot { get; private set; }
        public int X { get; private set; }
        public int Y { get; private set; }

        /// <summary>The crop the server last reported, or null.</summary>
        public Crop Crop { get; private set; }

        public static TileView Create(Transform parent, PlotView plot, int x, int y, Vector3 localPos, NeighborhoodClient client)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = $"Tile {x},{y}";
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos + Vector3.down * 0.02f;
            go.transform.localScale = new Vector3(PlotView.TileSize * 0.94f, 0.1f, PlotView.TileSize * 0.94f);

            var view = go.AddComponent<TileView>();
            view.Plot = plot;
            view.X = x;
            view.Y = y;
            view.client = client;
            view.soil = go.GetComponent<Renderer>();
            view.props = new MaterialPropertyBlock();

            // Update sizes the crop in world units, so the slab's flat scale doesn't squash it.
            var crop = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            crop.name = "Crop";
            Destroy(crop.GetComponent<Collider>()); // clicks go to the tile
            crop.transform.SetParent(go.transform, false);
            view.cropRoot = crop.transform;
            view.cropRenderer = crop.GetComponent<Renderer>();

            view.SetColor(view.soil, SoilColor);
            view.Apply(null);
            return view;
        }

        public void Apply(Crop crop)
        {
            Crop = crop;
            cropRoot.gameObject.SetActive(crop != null);
            if (crop != null) SetColor(cropRenderer, ColorFor(crop.Stage));
        }

        public void SetHighlighted(bool on)
        {
            if (highlighted == on) return;
            highlighted = on;
            SetColor(soil, on ? SoilHighlight : SoilColor);
        }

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
            // Sizes are in world units; undo the slab's scale.
            var size = Mathf.Lerp(0.12f, 0.6f, Growth) * PlotView.TileSize;
            var parentScale = transform.lossyScale;
            cropRoot.localScale = new Vector3(size / parentScale.x, size / parentScale.y, size / parentScale.z);
            cropRoot.position = transform.position + Vector3.up * (0.05f + size * 0.5f);
        }

        void SetColor(Renderer r, Color c)
        {
            r.GetPropertyBlock(props);
            props.SetColor("_BaseColor", c);
            r.SetPropertyBlock(props);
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
