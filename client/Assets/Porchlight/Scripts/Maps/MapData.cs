using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Porchlight.Client.Maps
{
    /// <summary>
    /// The gameplay data the server needs from a map scene, in the format
    /// of maps/&lt;name&gt;.json (read by server/internal/maps). The editor
    /// writes it when a map scene is saved; the client builds it again from
    /// the loaded scene to check its scene matches the server's file.
    /// </summary>
    public static class MapData
    {
        public const int Format = 5;

        [Serializable] public sealed class File
        {
            public int format = Format;
            public string name;
            public Area bounds;
            public List<StreetEntry> streets = new List<StreetEntry>();
            public List<PlotEntry> plots = new List<PlotEntry>();
            public List<ShopEntry> shops = new List<ShopEntry>();
            public List<ObstacleEntry> obstacles = new List<ObstacleEntry>();
            public List<BuildingEntry> buildings = new List<BuildingEntry>();
        }

        [Serializable] public sealed class Area { public double x, z, width, depth; }
        [Serializable] public sealed class StreetEntry { public int id; public string name; }
        [Serializable] public sealed class Spot { public double x, z, heading; }
        [Serializable] public sealed class Size { public int width, depth; }
        [Serializable] public sealed class Cells { public int x, y, width, depth; }

        [Serializable] public sealed class PlotEntry
        {
            public int street, house;
            public Spot door, mailbox;
            public Size lot;          // the plot's grid in cells
            public int frontYard;     // rows of cells in front of the house
            public Cells soil;        // the soil bed a new plot starts with; empty for none
            public string maxHouse;   // the biggest house size class allowed: S, M, L or XL
        }

        [Serializable] public sealed class ShopEntry { public string id; public double x, z; }

        /// <summary>A town building: the middle of its front wall, its door spot, and its footprint in metres.</summary>
        [Serializable] public sealed class BuildingEntry
        {
            public string id;
            public Spot front, door;
            public double width, depth;
        }

        /// <summary>A solid prop: a circle when radius is set, otherwise a box (half sizes) facing heading.</summary>
        [Serializable] public sealed class ObstacleEntry { public double x, z, radius, halfWidth, halfDepth, heading; }

        /// <summary>Collects a map's data, sorted so the file only changes when the map does.</summary>
        public static File Build(NeighborhoodMap map)
        {
            var w = map.Walkable;
            var file = new File
            {
                name = map.MapName,
                bounds = new Area { x = R(w.x), z = R(w.y), width = R(w.width), depth = R(w.height) },
            };
            foreach (var s in map.streets.OrderBy(s => s.id))
                file.streets.Add(new StreetEntry { id = s.id, name = s.defaultName });
            foreach (var p in map.Plots().OrderBy(p => p.street).ThenBy(p => p.house))
            {
                file.plots.Add(new PlotEntry
                {
                    street = p.street,
                    house = p.house,
                    door = SpotOf(p.DoorWorld, p.Heading),
                    mailbox = SpotOf(p.MailboxWorld, p.Heading),
                    lot = new Size { width = p.lotSize.x, depth = p.lotSize.y },
                    frontYard = p.frontYard,
                    soil = new Cells { x = p.startingSoil.x, y = p.startingSoil.y, width = p.startingSoil.width, depth = p.startingSoil.height },
                    maxHouse = p.maxHouse.ToString(),
                });
            }
            foreach (var s in map.Shops().OrderBy(s => s.shopId, StringComparer.Ordinal))
            {
                var at = s.transform.position;
                file.shops.Add(new ShopEntry { id = s.shopId, x = R(at.x), z = R(at.z) });
            }
            foreach (var s in map.Solids())
            {
                var at = s.CenterWorld;
                var o = new ObstacleEntry { x = R(at.x), z = R(at.z) };
                if (s.shape == SolidProp.Shape.Circle) o.radius = R(s.radius);
                else
                {
                    o.halfWidth = R(s.size.x * 0.5f);
                    o.halfDepth = R(s.size.y * 0.5f);
                    o.heading = R(Mathf.Repeat(s.Heading, 360f));
                }
                file.obstacles.Add(o);
            }
            file.obstacles = file.obstacles.OrderBy(o => o.x).ThenBy(o => o.z).ToList();
            foreach (var b in map.Buildings().OrderBy(b => b.buildingId, StringComparer.Ordinal))
            {
                file.buildings.Add(new BuildingEntry
                {
                    id = b.buildingId,
                    front = SpotOf(b.transform.position, b.Heading),
                    door = SpotOf(b.DoorWorld, b.Heading),
                    width = R(b.size.x),
                    depth = R(b.size.y),
                });
            }
            return file;
        }

        /// <summary>The map file's text, exactly as written to maps/.</summary>
        public static string ToJson(NeighborhoodMap map) =>
            JsonUtility.ToJson(Build(map), true).Replace("\r\n", "\n") + "\n";

        /// <summary>
        /// A short hash of a map file's text. The server works out the same
        /// hash from the file it loads and sends it in Welcome.map_version.
        /// </summary>
        public static string Version(string json)
        {
            using var sha = SHA256.Create();
            var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(json.Replace("\r\n", "\n")));
            var hex = new StringBuilder();
            for (var i = 0; i < 6; i++) hex.Append(hash[i].ToString("x2"));
            return hex.ToString();
        }

        /// <summary>Problems that would stop the server using the map. Empty when it is fine.</summary>
        public static List<string> Problems(NeighborhoodMap map)
        {
            var problems = new List<string>();
            if (map.walkableSize.x <= 0f || map.walkableSize.y <= 0f) problems.Add("The walkable area is empty.");
            var streets = new HashSet<int>();
            foreach (var s in map.streets)
            {
                if (s.id <= 0) problems.Add($"Street IDs start at 1, got {s.id}.");
                else if (!streets.Add(s.id)) problems.Add($"Street {s.id} is listed twice.");
            }
            var plots = map.Plots();
            if (plots.Count == 0) problems.Add("The map has no plots.");
            var seen = new Dictionary<(int, int), PlotMarker>();
            foreach (var p in plots)
            {
                if (!streets.Contains(p.street)) problems.Add($"{p.name}: street {p.street} isn't in the map's street list.");
                if (p.house <= 0) problems.Add($"{p.name}: house numbers start at 1.");
                problems.AddRange(GridProblems(p));
                if (seen.TryGetValue((p.street, p.house), out var other))
                    problems.Add($"{p.name} and {other.name} are both house {p.house} on street {p.street}.");
                else
                    seen[(p.street, p.house)] = p;
            }
            var buildings = new HashSet<string>();
            foreach (var b in map.Buildings())
            {
                if (string.IsNullOrEmpty(b.buildingId)) problems.Add($"{b.name}: the building has no ID.");
                else if (!buildings.Add(b.buildingId)) problems.Add($"{b.name}: building \"{b.buildingId}\" is placed twice.");
                if (b.size.x <= 0f || b.size.y <= 0f) problems.Add($"{b.name}: the building has no size.");
            }
            foreach (var s in map.Solids())
                if (s.shape == SolidProp.Shape.Circle ? s.radius <= 0f : s.size.x <= 0f || s.size.y <= 0f)
                    problems.Add($"{s.name}: its solid shape has no size.");
            return problems;
        }

        // The same checks as maps.Plot.validateGrid on the server.
        static IEnumerable<string> GridProblems(PlotMarker p)
        {
            var lot = new RectInt(0, 0, p.lotSize.x, p.lotSize.y);
            if (p.lotSize.x <= 0 || p.lotSize.y <= 0 || p.lotSize.x % 2 != 0)
            {
                yield return $"{p.name}: the lot is {p.lotSize.x} by {p.lotSize.y} cells; it needs an even width.";
                yield break;
            }
            if (p.frontYard < 1) yield return $"{p.name}: the front yard needs at least one row.";
            var house = p.HouseCells(p.maxHouse);
            if (!Inside(house, lot)) yield return $"{p.name}: a size {p.maxHouse} house doesn't fit on the lot.";
            var soil = p.startingSoil;
            if (soil.width <= 0 || soil.height <= 0) yield break; // the plot starts bare
            if (!Inside(soil, lot))
                yield return $"{p.name}: the starting soil bed is off the lot.";
            else if (soil.Overlaps(house) || soil.Overlaps(p.WalkCells))
                yield return $"{p.name}: the starting soil bed is under the house or the front walk.";
        }

        static bool Inside(RectInt r, RectInt lot) =>
            r.xMin >= lot.xMin && r.yMin >= lot.yMin && r.xMax <= lot.xMax && r.yMax <= lot.yMax;

        static Spot SpotOf(Vector3 at, float heading) =>
            new Spot { x = R(at.x), z = R(at.z), heading = R(Mathf.Repeat(heading, 360f)) };

        // Rounded to the millimetre, so tiny float noise doesn't change the file.
        static double R(float v) => Math.Round((double)v, 3);
    }
}
