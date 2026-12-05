using System.Collections.Generic;
using Porchlight.Client.Maps;
using Porchlight.Client.Networking;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Draws one plot from server state, on its marker in the map scene: the
    /// house and porch light, the garden tiles and an address label. The map
    /// decides where the plot is and the server decides what is on it; this
    /// holds no game rules. The lawn and path are scenery in the map.
    /// </summary>
    public sealed class PlotView : MonoBehaviour
    {
        public const float TileSize = 1f;

        NeighborhoodClient client;
        NeighborhoodView neighborhood;
        readonly Dictionary<(int, int), TileView> tiles = new Dictionary<(int, int), TileView>();
        HouseView house;
        TextMesh label;
        bool ownerHome;

        public int Id { get; private set; }
        public int StreetId { get; private set; }
        public int HouseNumber { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }
        public string OwnerId { get; private set; }
        public string OwnerName { get; private set; }

        /// <summary>The size class of the house here, and the biggest the plot allows.</summary>
        public HouseSize HouseSize { get; private set; }
        public HouseSize MaxHouseSize { get; private set; }

        /// <summary>The marker in the map scene this plot is built on.</summary>
        public PlotMarker Marker { get; private set; }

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
            foreach (var tile in plot.Tiles)
                view.tiles[(tile.X, tile.Y)] = TileView.Create(go.transform, view, tile.X, tile.Y, marker.GardenTileLocal(tile.X, tile.Y), client);

            view.label = Label.Create(go.transform, view.house.Front + Vector3.up * 3.3f);
            view.Apply(plot);
            return view;
        }

        /// <summary>Applies a full plot from the server: owner and every tile.</summary>
        public void Apply(Plot plot)
        {
            StreetId = plot.StreetId;
            HouseNumber = plot.HouseNumber;
            OwnerId = plot.OwnerId;
            OwnerName = plot.OwnerName;
            MaxHouseSize = HouseSizes.Parse(plot.MaxHouseSize);
            var size = HouseSizes.Parse(plot.HouseSize);
            if (size != HouseSize) RebuildHouse(size);
            house.SetOccupied(!string.IsNullOrEmpty(OwnerId));
            house.SetMailFlag(plot.MailFlagUp);
            house.SetMailboxOpen(plot.MailboxOpen);
            foreach (var tile in plot.Tiles) ApplyTile(tile);
            RefreshLabel();
        }

        public void ApplyTile(Tile tile)
        {
            if (tiles.TryGetValue((tile.X, tile.Y), out var view)) view.Apply(tile.Crop);
        }

        /// <summary>Whether the owner is online: their porch light is on.</summary>
        public void SetOwnerHome(bool home)
        {
            ownerHome = home;
            house.SetPorchLight(home);
        }

        /// <summary>Swaps the house for one of another size. Apply sets the rest of its state again.</summary>
        void RebuildHouse(HouseSize size)
        {
            HouseSize = size;
            Destroy(house.gameObject);
            house = HouseView.Create(transform, HouseSizes.Footprint(size));
            house.SetPorchLight(ownerHome);
        }

        public HouseView House => house;

        void RefreshLabel()
        {
            var who = string.IsNullOrEmpty(OwnerId) ? "Vacant" : IsHome ? $"{OwnerName} (you)" : OwnerName;
            label.text = $"{Address}\n{who}\nHouses up to {MaxHouseSize}";
        }
    }
}
