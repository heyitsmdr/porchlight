using System.Collections.Generic;
using Porchlight.Client.Networking;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Draws the player's plot from server state. Rebuilt on every Welcome,
    /// updated tile by tile on TileUpdate. Holds no game rules.
    /// </summary>
    public sealed class PlotView : MonoBehaviour
    {
        public const float TileSize = 1f;

        NeighborhoodClient client;
        readonly Dictionary<(int, int), TileView> tiles = new Dictionary<(int, int), TileView>();

        public int Width { get; private set; }
        public int Height { get; private set; }

        public void Bind(NeighborhoodClient neighborhoodClient)
        {
            client = neighborhoodClient;
            client.WelcomeReceived += OnWelcome;
            client.TileUpdated += OnTileUpdated;
        }

        void OnDestroy()
        {
            if (client == null) return;
            client.WelcomeReceived -= OnWelcome;
            client.TileUpdated -= OnTileUpdated;
        }

        void OnWelcome(Welcome welcome)
        {
            foreach (var t in tiles.Values) Destroy(t.gameObject);
            tiles.Clear();

            Width = welcome.Plot.Width;
            Height = welcome.Plot.Height;
            foreach (var tile in welcome.Plot.Tiles)
            {
                var view = TileView.Create(transform, tile.X, tile.Y, TileToLocal(tile.X, tile.Y), client);
                view.Apply(tile.Crop);
                tiles[(tile.X, tile.Y)] = view;
            }
        }

        void OnTileUpdated(TileUpdate update)
        {
            if (tiles.TryGetValue((update.Tile.X, update.Tile.Y), out var view))
                view.Apply(update.Tile.Crop);
        }

        /// <summary>Centres the plot on this transform. Tile y runs along world z.</summary>
        Vector3 TileToLocal(int x, int y) =>
            new Vector3((x - (Width - 1) * 0.5f) * TileSize, 0f, (y - (Height - 1) * 0.5f) * TileSize);
    }
}
