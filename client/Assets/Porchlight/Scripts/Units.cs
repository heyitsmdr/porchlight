using System.Globalization;

namespace Porchlight.Client
{
    /// <summary>
    /// How sizes are shown to players: US customary units (pounds and
    /// ounces, and later feet, miles, gallons for liquids and degrees
    /// Fahrenheit). The server keeps exact metric integers, such as grams;
    /// only the display converts. See "Units" in docs/game-design.md.
    /// </summary>
    public static class Units
    {
        const double GramsPerOunce = 28.349523125;
        const double GramsPerPound = 453.59237;

        /// <summary>A weight in grams as pounds, or ounces under a pound: "30 lb", "2.6 lb", "6 oz", "0.04 oz".</summary>
        public static string Weight(long grams)
        {
            var inv = CultureInfo.InvariantCulture;
            if (grams >= GramsPerPound - 0.5)
                return (grams / GramsPerPound).ToString("0.#", inv) + " lb";
            var oz = grams / GramsPerOunce;
            return grams == 0 ? "0 lb" : oz.ToString(oz < 1 ? "0.##" : "0.#", inv) + " oz";
        }
    }
}
