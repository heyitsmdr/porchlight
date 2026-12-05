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
        public const int Format = 2;

        [Serializable] public sealed class File
        {
            public int format = Format;
            public string name;
            public Area bounds;
            public List<StreetEntry> streets = new List<StreetEntry>();
            public List<PlotEntry> plots = new List<PlotEntry>();
            public List<ShopEntry> shops = new List<ShopEntry>();
        }

        [Serializable] public sealed class Area { public double x, z, width, depth; }
        [Serializable] public sealed class StreetEntry { public int id; public string name; }
        [Serializable] public sealed class Spot { public double x, z, heading; }
        [Serializable] public sealed class Garden { public int width, height; }

        [Serializable] public sealed class PlotEntry
        {
            public int street, house;
            public Spot door, mailbox;
            public Garden garden;
            public string maxHouse;   // the biggest house size class allowed: S, M, L or XL
        }

        [Serializable] public sealed class ShopEntry { public string id; public double x, z; }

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
                    garden = new Garden { width = p.gardenSize.x, height = p.gardenSize.y },
                    maxHouse = p.maxHouse.ToString(),
                });
            }
            foreach (var s in map.Shops().OrderBy(s => s.shopId, StringComparer.Ordinal))
            {
                var at = s.transform.position;
                file.shops.Add(new ShopEntry { id = s.shopId, x = R(at.x), z = R(at.z) });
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
                if (p.gardenSize.x <= 0 || p.gardenSize.y <= 0) problems.Add($"{p.name}: the garden is empty.");
                if (seen.TryGetValue((p.street, p.house), out var other))
                    problems.Add($"{p.name} and {other.name} are both house {p.house} on street {p.street}.");
                else
                    seen[(p.street, p.house)] = p;
            }
            return problems;
        }

        static Spot SpotOf(Vector3 at, float heading) =>
            new Spot { x = R(at.x), z = R(at.z), heading = R(Mathf.Repeat(heading, 360f)) };

        // Rounded to the millimetre, so tiny float noise doesn't change the file.
        static double R(float v) => Math.Round((double)v, 3);
    }
}
