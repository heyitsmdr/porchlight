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
        /// The room a house of this class takes: width across the front and
        /// depth back from the front wall, in metres.
        /// </summary>
        public static Vector2 Footprint(HouseSize size) => size switch
        {
            HouseSize.S => new Vector2(4f, 3f),
            HouseSize.M => new Vector2(6f, 4f),
            HouseSize.L => new Vector2(8f, 5f),
            _ => new Vector2(11f, 7f),
        };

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
