using System;
using System.Collections;
using System.Collections.Generic;
using Porchlight.Client.Maps;
using Porchlight.Client.Networking;
using Porchlight.Protocol;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Shows the neighborhood. On every Welcome it loads the map scene the
    /// server names (additively, next to the boot scene), finds each plot's
    /// marker by its address, and builds the plot there. Then it updates
    /// plots and tiles as the server reports them. Porch lights follow who
    /// is online. Holds no game rules.
    /// </summary>
    public sealed class NeighborhoodView : MonoBehaviour
    {
        NeighborhoodClient client;
        readonly Dictionary<int, PlotView> plots = new Dictionary<int, PlotView>();
        readonly Dictionary<string, BuildingView> buildings = new Dictionary<string, BuildingView>();
        readonly Dictionary<string, int> onlineHomes = new Dictionary<string, int>(); // player ID to home plot
        readonly Dictionary<string, int> insideOf = new Dictionary<string, int>();    // online player ID to the plot whose house they are in
        readonly Dictionary<int, string> streets = new Dictionary<int, string>();      // street ID to name
        // Updates that arrive while the map scene is still loading, replayed once it has.
        readonly List<Action> waiting = new List<Action>();
        bool building;
        string loadedMap;

        /// <summary>Raised when the map is loaded and every plot is built.</summary>
        public event Action Built;

        /// <summary>The loaded map, once Built has been raised.</summary>
        public NeighborhoodMap Map { get; private set; }

        public PlotView Home => plots.TryGetValue(client.HomePlotId, out var p) ? p : null;
        public int OnlineCount => onlineHomes.Count;
        public IEnumerable<PlotView> Plots => plots.Values;

        /// <summary>The plot with this ID, or null (also while the map is loading).</summary>
        public PlotView Plot(int id) => plots.TryGetValue(id, out var p) ? p : null;

        /// <summary>The town buildings anyone can walk into, such as the post office.</summary>
        public IEnumerable<BuildingView> Buildings => buildings.Values;

        /// <summary>The town building with this ID, or null (also while the map is loading).</summary>
        public BuildingView Building(string id) =>
            !string.IsNullOrEmpty(id) && buildings.TryGetValue(id, out var b) ? b : null;

        /// <summary>This neighborhood's name for one of its map's streets.</summary>
        public string StreetName(int id) =>
            streets.TryGetValue(id, out var name) && !string.IsNullOrEmpty(name) ? name : $"Street {id}";

        public void Bind(NeighborhoodClient neighborhoodClient)
        {
            client = neighborhoodClient;
            client.WelcomeReceived += OnWelcome;
            client.PlotUpdated += OnPlotUpdated;
            client.TileUpdated += OnTileUpdated;
            client.PlayerJoined += OnPlayerJoined;
            client.PlayerLeft += OnPlayerLeft;
            client.PlayerInside += OnPlayerInside;
        }

        void OnDestroy()
        {
            if (client == null) return;
            client.WelcomeReceived -= OnWelcome;
            client.PlotUpdated -= OnPlotUpdated;
            client.TileUpdated -= OnTileUpdated;
            client.PlayerJoined -= OnPlayerJoined;
            client.PlayerLeft -= OnPlayerLeft;
            client.PlayerInside -= OnPlayerInside;
        }

        void OnWelcome(Welcome welcome)
        {
            StopAllCoroutines();
            foreach (var p in plots.Values)
                if (p != null) Destroy(p.gameObject);
            plots.Clear();
            foreach (var b in buildings.Values)
                if (b != null) Destroy(b.gameObject);
            buildings.Clear();
            onlineHomes.Clear();
            insideOf.Clear();
            waiting.Clear();
            streets.Clear();
            foreach (var s in welcome.Streets) streets[s.Id] = s.Name;
            StartCoroutine(Build(welcome));
        }

        IEnumerator Build(Welcome welcome)
        {
            building = true;
            Map = null;

            var scene = SceneManager.GetSceneByName(welcome.Map);
            if (!scene.isLoaded)
            {
                if (!string.IsNullOrEmpty(loadedMap) && loadedMap != welcome.Map)
                    yield return SceneManager.UnloadSceneAsync(loadedMap);
                if (!Application.CanStreamedLevelBeLoaded(welcome.Map))
                {
                    Debug.LogError($"The server's neighborhood uses map \"{welcome.Map}\", but no scene of that name is in Build Settings.");
                    yield break;
                }
                yield return SceneManager.LoadSceneAsync(welcome.Map, LoadSceneMode.Additive);
                scene = SceneManager.GetSceneByName(welcome.Map);
            }
            loadedMap = welcome.Map;

            Map = NeighborhoodMap.In(scene);
            if (Map == null)
            {
                Debug.LogError($"Scene \"{welcome.Map}\" has no NeighborhoodMap.");
                yield break;
            }
            var version = MapData.Version(MapData.ToJson(Map));
            if (version != welcome.MapVersion)
                Debug.LogWarning($"Map {welcome.Map} differs from the server's copy (scene {version}, server {welcome.MapVersion}). " +
                                 "Save the scene to re-export it and restart the server, or pull the latest map.");

            foreach (var sign in NeighborhoodMap.FindAll<StreetSign>(scene))
                sign.SetName(StreetName(sign.street));

            foreach (var plot in welcome.Plots)
            {
                var marker = Map.FindPlot(plot.StreetId, plot.HouseNumber);
                if (marker == null)
                {
                    Debug.LogError($"Map {welcome.Map} has no plot marker for house {plot.HouseNumber} on street {plot.StreetId}.");
                    continue;
                }
                plots[plot.Id] = PlotView.Create(marker, plot, this, client);
            }
            foreach (var building in welcome.Buildings)
            {
                var marker = Map.FindBuilding(building.Id);
                if (marker == null)
                {
                    Debug.LogError($"Map {welcome.Map} has no building marker for \"{building.Id}\".");
                    continue;
                }
                buildings[building.Id] = BuildingView.Create(marker, transform, building.Id, building.Name);
            }
            foreach (var player in welcome.Players)
                OnPlayerJoined(player);

            building = false;
            foreach (var replay in waiting) replay();
            waiting.Clear();
            Built?.Invoke();
        }

        void OnPlotUpdated(PlotUpdate update)
        {
            if (building) { waiting.Add(() => OnPlotUpdated(update)); return; }
            if (plots.TryGetValue(update.Plot.Id, out var view)) view.Apply(update.Plot);
        }

        void OnTileUpdated(TileUpdate update)
        {
            if (building) { waiting.Add(() => OnTileUpdated(update)); return; }
            if (plots.TryGetValue(update.PlotId, out var view)) view.ApplyTile(update.Tile);
        }

        void OnPlayerJoined(Player player)
        {
            if (building && plots.Count == 0) { waiting.Add(() => OnPlayerJoined(player)); return; }
            onlineHomes[player.Id] = player.HomePlotId;
            if (plots.TryGetValue(player.HomePlotId, out var view)) view.SetOwnerHome(true);
            SetInside(player.Id, player.InsidePlotId);
        }

        void OnPlayerLeft(string playerId)
        {
            if (building) { waiting.Add(() => OnPlayerLeft(playerId)); return; }
            SetInside(playerId, 0); // signed out: the chimney stops
            if (!onlineHomes.Remove(playerId, out var home)) return;
            if (plots.TryGetValue(home, out var view)) view.SetOwnerHome(false);
        }

        void OnPlayerInside(PlayerInside inside)
        {
            if (building) { waiting.Add(() => OnPlayerInside(inside)); return; }
            if (onlineHomes.ContainsKey(inside.PlayerId)) SetInside(inside.PlayerId, inside.PlotId);
        }

        // A chimney smokes while anyone online is inside its house.
        void SetInside(string playerId, int plotId)
        {
            insideOf.TryGetValue(playerId, out var was);
            if (plotId == 0) insideOf.Remove(playerId);
            else insideOf[playerId] = plotId;
            if (was == plotId) return;
            RefreshSmoke(was);
            RefreshSmoke(plotId);
        }

        void RefreshSmoke(int plotId)
        {
            if (plotId == 0 || !plots.TryGetValue(plotId, out var view)) return;
            view.SetChimneySmoke(insideOf.ContainsValue(plotId));
        }
    }
}
