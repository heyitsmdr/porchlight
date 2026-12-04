using System;
using System.Globalization;
using Porchlight.Client.World;

namespace Porchlight.Client.DevTools
{
    /// <summary>
    /// The console's admin commands. Each one registers itself with
    /// <see cref="DevConsole"/>. These only change what this client shows;
    /// commands that change the world will need the server's say-so.
    /// </summary>
    public static class AdminCommands
    {
        public static void Register(TimeOfDay timeOfDay)
        {
            DevConsole.Register("time", "time [day|dusk|night|HH:MM|hour] [now]",
                "Forces the time of day for the lighting. \"now\" skips the blend.",
                args => Time(timeOfDay, args));
            DevConsole.Register("uiscale", "uiscale [auto|0.5 to 4]",
                "Sets how big the UI and text are. Saved between sessions.", UiScale);
        }

        static string UiScale(string[] args)
        {
            string Current() => Hud.ScaleSetting > 0f
                ? $"UI scale: {Hud.Scale:0.##}"
                : $"UI scale: auto ({Hud.Scale:0.##} at this window size)";
            if (args.Length == 0) return Current();
            if (args.Length > 1) throw new ArgumentException("Too many words.");

            if (args[0].Equals("auto", StringComparison.OrdinalIgnoreCase)) Hud.ScaleSetting = 0f;
            else if (float.TryParse(args[0].TrimEnd('x', 'X'), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) &&
                     s >= Hud.MinScale && s <= Hud.MaxScale) Hud.ScaleSetting = s;
            else throw new ArgumentException($"\"{args[0]}\" isn't auto or a number from {Hud.MinScale} to {Hud.MaxScale}.");
            return Current();
        }

        static string Time(TimeOfDay tod, string[] args)
        {
            if (args.Length == 0) return $"Time of day: {tod.Describe()}";
            var instant = args.Length > 1 && args[1].Equals("now", StringComparison.OrdinalIgnoreCase);
            if (args.Length > 2 || (args.Length == 2 && !instant)) throw new ArgumentException("Too many words.");

            if (Enum.TryParse<TimeOfDay.Phase>(args[0], true, out var phase) && !int.TryParse(args[0], out _))
            {
                tod.Set(phase, instant);
                return $"Time of day set to {phase}.";
            }
            if (TryParseHour(args[0], out var hour))
            {
                tod.SetHour(hour, instant);
                return $"Time of day set to {tod.Describe()}.";
            }
            throw new ArgumentException($"\"{args[0]}\" isn't day, dusk, night or a time like 18:30.");
        }

        /// <summary>Reads "18:30", "6:05", "18.5" or "7" as an hour from 0 to 24.</summary>
        static bool TryParseHour(string text, out float hour)
        {
            hour = 0f;
            var parts = text.Split(':');
            if (parts.Length == 2)
            {
                if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var h) ||
                    !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var m) ||
                    h > 24 || m > 59 || parts[1].Length != 2) return false;
                hour = h + m / 60f;
                return hour <= 24f;
            }
            return parts.Length == 1 &&
                   float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out hour) &&
                   hour >= 0f && hour <= 24f;
        }
    }
}
