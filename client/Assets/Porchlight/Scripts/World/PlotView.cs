using System.Collections.Generic;
using Porchlight.Client.Networking;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Draws one plot from server state: the lot, its house and porch light,
    /// the garden tiles and an address label. The server decides where
    /// everything goes; this holds no game rules.
    /// </summary>
    public sealed class PlotView : MonoBehaviour
    {
        public const float TileSize = 1f;
        static readonly Color LotColor = new Color(0.5f, 0.68f, 0.38f);
        static readonly Color PathColor = new Color(0.72f, 0.7f, 0.66f);

        NeighborhoodClient client;
        readonly Dictionary<(int, int), TileView> tiles = new Dictionary<(int, int), TileView>();
        HouseView house;
        TextMesh label;
        string streetName;

        public int Id { get; private set; }
        public int HouseNumber { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public string OwnerId { get; private set; }
        public string OwnerName { get; private set; }

        /// <summary>True when the signed-in player lives here.</summary>
        public bool IsHome => !string.IsNullOrEmpty(OwnerId) && OwnerId == client.PlayerId;

        public string Address => $"{HouseNumber} {streetName}";

        public static PlotView Create(Transform parent, Plot plot, string street, NeighborhoodClient client)
        {
            var go = new GameObject($"Plot {plot.Id}");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<PlotView>();
            view.client = client;
            view.streetName = street;
            view.Id = plot.Id;
            view.Width = plot.Width;
            view.Height = plot.Height;

            Shapes.Slab(go.transform, "Lot", plot.Lot, 0f, 0.05f, LotColor);
            view.house = HouseView.Create(go.transform, plot.House, plot.Side);

            // A path from the street to the door.
            var toStreet = plot.Side == StreetSide.South ? 1f : -1f;
            var pathLength = Mathf.Abs(view.house.Front.z) - Mathf.Abs(plot.Side == StreetSide.South ? plot.Lot.Z + plot.Lot.Depth : plot.Lot.Z);
            Shapes.Box(go.transform, "Path", new Vector3(view.house.Front.x, -0.04f, view.house.Front.z + toStreet * pathLength * 0.5f),
                new Vector3(1f, 0.05f, pathLength), PathColor);

            foreach (var tile in plot.Tiles)
            {
                var pos = new Vector3(plot.GardenX + (tile.X + 0.5f) * TileSize, 0f, plot.GardenZ + (tile.Y + 0.5f) * TileSize);
                view.tiles[(tile.X, tile.Y)] = TileView.Create(go.transform, view, tile.X, tile.Y, pos, client);
            }

            view.label = Label.Create(go.transform, view.house.Front + Vector3.up * 3.3f);
            view.Apply(plot);
            return view;
        }

        /// <summary>Applies a full plot from the server: owner and every tile.</summary>
        public void Apply(Plot plot)
        {
            HouseNumber = plot.HouseNumber;
            OwnerId = plot.OwnerId;
            OwnerName = plot.OwnerName;
            house.SetOccupied(!string.IsNullOrEmpty(OwnerId));
            foreach (var tile in plot.Tiles) ApplyTile(tile);
            RefreshLabel();
        }

        public void ApplyTile(Tile tile)
        {
            if (tiles.TryGetValue((tile.X, tile.Y), out var view)) view.Apply(tile.Crop);
        }

        /// <summary>Whether the owner is online: their porch light is on.</summary>
        public void SetOwnerHome(bool home) => house.SetPorchLight(home);

        /// <summary>Raises the mailbox flag while the player has unread mail.</summary>
        public void SetMailFlag(bool up) => house.SetMailFlag(up);

        void RefreshLabel()
        {
            var who = string.IsNullOrEmpty(OwnerId) ? "Vacant" : IsHome ? $"{OwnerName} (you)" : OwnerName;
            label.text = $"{Address}\n{who}";
        }
    }
}
