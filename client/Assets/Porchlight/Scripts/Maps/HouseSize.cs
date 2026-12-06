using UnityEngine;

namespace Porchlight.Client.Maps
{
    /// <summary>
    /// A house's size class, smallest first. Each plot allows houses up to
    /// one (PlotMarker.maxHouse), and the server keeps every house within
    /// its plot's class. The names match the map file and the server
    /// (server/internal/maps).
    /// </summary>
    public enum HouseSize
    {
        S,
        M,
        L,
        /// <summary>A mansion.</summary>
        XL,
    }

    public static class HouseSizes
    {
        /// <summary>
        /// The cells a house of this class covers: width across the front and
        /// depth back from the front wall. Widths are even so houses centre on
        /// a plot's grid. Keep in step with HouseSize.Footprint on the server.
        /// </summary>
        public static Vector2Int FootprintCells(HouseSize size) => size switch
        {
            HouseSize.S => new Vector2Int(4, 3),
            HouseSize.M => new Vector2Int(6, 4),
            HouseSize.L => new Vector2Int(8, 5),
            _ => new Vector2Int(12, 7),
        };

        /// <summary>The same footprint in metres (cells are 1 m).</summary>
        public static Vector2 Footprint(HouseSize size) => FootprintCells(size);

        /// <summary>A plain name for the class, for players.</summary>
        public static string Describe(HouseSize size) => size switch
        {
            HouseSize.S => "small",
            HouseSize.M => "medium",
            HouseSize.L => "large",
            _ => "mansion",
        };

        /// <summary>Reads a class the server sent. Unknown or empty reads as small.</summary>
        public static HouseSize Parse(string name) =>
            System.Enum.TryParse<HouseSize>(name, false, out var size) && System.Enum.IsDefined(typeof(HouseSize), size)
                ? size
                : HouseSize.S;
    }
}
