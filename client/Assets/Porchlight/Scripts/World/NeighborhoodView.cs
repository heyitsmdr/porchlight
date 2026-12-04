using System.Collections.Generic;
using Porchlight.Client.Networking;
using Porchlight.Protocol;
using UnityEngine;
using Rect = Porchlight.Protocol.Rect;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Draws the street and every plot on it. Rebuilt on every Welcome, then
    /// updated plot by plot and tile by tile. Porch lights follow who is
    /// online. Holds no game rules.
    /// </summary>
    public sealed class NeighborhoodView : MonoBehaviour
    {
        static readonly Color StreetColor = new Color(0.3f, 0.3f, 0.32f);
        static readonly Color LineColor = new Color(0.85f, 0.8f, 0.5f);
        static readonly Color GrassColor = new Color(0.42f, 0.58f, 0.33f);

        NeighborhoodClient client;
        readonly Dictionary<int, PlotView> plots = new Dictionary<int, PlotView>();
        readonly Dictionary<string, int> onlineHomes = new Dictionary<string, int>(); // player ID to home plot
        GameObject scenery;

        public PlotView Home => plots.TryGetValue(client.HomePlotId, out var p) ? p : null;
        public int OnlineCount => onlineHomes.Count;
        public IEnumerable<PlotView> Plots => plots.Values;

        public void Bind(NeighborhoodClient neighborhoodClient)
        {
            client = neighborhoodClient;
            client.WelcomeReceived += OnWelcome;
            client.PlotUpdated += OnPlotUpdated;
            client.TileUpdated += OnTileUpdated;
            client.PlayerJoined += OnPlayerJoined;
            client.PlayerLeft += OnPlayerLeft;
        }

        void OnDestroy()
        {
            if (client == null) return;
            client.WelcomeReceived -= OnWelcome;
            client.PlotUpdated -= OnPlotUpdated;
            client.TileUpdated -= OnTileUpdated;
            client.PlayerJoined -= OnPlayerJoined;
            client.PlayerLeft -= OnPlayerLeft;
        }

        void OnWelcome(Welcome welcome)
        {
            foreach (var p in plots.Values) Destroy(p.gameObject);
            plots.Clear();
            onlineHomes.Clear();
            if (scenery != null) Destroy(scenery);

            scenery = new GameObject("Street");
            scenery.transform.SetParent(transform, false);
            var b = welcome.Bounds;
            var grass = new Rect { X = b.X - 20f, Z = b.Z - 20f, Width = b.Width + 40f, Depth = b.Depth + 40f };
            Shapes.Slab(scenery.transform, "Grass", grass, -0.05f, 0.1f, GrassColor);
            Shapes.Slab(scenery.transform, $"{welcome.StreetName}", welcome.Street, 0.01f, 0.06f, StreetColor);
            var s = welcome.Street;
            Shapes.Slab(scenery.transform, "Centre line",
                new Rect { X = s.X + 1f, Z = s.Z + s.Depth * 0.5f - 0.06f, Width = s.Width - 2f, Depth = 0.12f },
                0.02f, 0.01f, LineColor);
            var sign = Label.Create(scenery.transform, new Vector3(s.X + 1.5f, 1.5f, s.Z + s.Depth * 0.5f), 0.09f);
            sign.text = welcome.StreetName;
            PlaceStreetLamps(welcome);

            foreach (var plot in welcome.Plots)
                plots[plot.Id] = PlotView.Create(transform, plot, welcome.StreetName, client);
            foreach (var player in welcome.Players)
                OnPlayerJoined(player);
        }

        /// <summary>
        /// Street lamps between neighbouring houses, alternating sides of the
        /// street, lit from dusk to dawn. Placed by the client for now; once
        /// the power grid exists they belong to the town and draw power.
        /// </summary>
        void PlaceStreetLamps(Welcome welcome)
        {
            var s = welcome.Street;
            var houses = new List<float>();
            foreach (var p in welcome.Plots)
            {
                var x = p.House.X + p.House.Width * 0.5f;
                if (!houses.Exists(h => Mathf.Abs(h - x) < 0.5f)) houses.Add(x);
            }
            houses.Sort();
            for (var i = 0; i + 1 < houses.Count; i++)
            {
                var x = (houses[i] + houses[i + 1]) * 0.5f;
                var north = i % 2 == 0;
                var z = north ? s.Z + s.Depth + 0.6f : s.Z - 0.6f;
                var lamp = Art.Spawn("StreetLamp", scenery.transform, new Vector3(x, 0f, z), Quaternion.identity);
                if (lamp == null) return;
                // Light centre matches art/blender/models/street_lamp.py (LIGHT_HEIGHT).
                LampLight.Add(lamp, new Vector3(0f, 2.9f, 0f), 11f, 3.5f).LightsUpFrom = 0.3f;
            }
        }

        void OnPlotUpdated(PlotUpdate update)
        {
            if (plots.TryGetValue(update.Plot.Id, out var view)) view.Apply(update.Plot);
        }

        void OnTileUpdated(TileUpdate update)
        {
            if (plots.TryGetValue(update.PlotId, out var view)) view.ApplyTile(update.Tile);
        }

        void OnPlayerJoined(Player player)
        {
            onlineHomes[player.Id] = player.HomePlotId;
            if (plots.TryGetValue(player.HomePlotId, out var view)) view.SetOwnerHome(true);
        }

        void OnPlayerLeft(string playerId)
        {
            if (!onlineHomes.Remove(playerId, out var home)) return;
            if (plots.TryGetValue(home, out var view)) view.SetOwnerHome(false);
        }
    }
}
