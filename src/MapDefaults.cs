using System;

namespace MainTimezones
{
    internal sealed class MapDefault
    {
        public readonly string Id;
        public readonly string Name;
        public readonly double Hours;
        public MapDefault(string id, string name, double hours) { Id = id; Name = name; Hours = hours; }
    }

    internal static class MapDefaults
    {
        public static readonly MapDefault[] All =
        {
            new MapDefault("bigmap", "Customs", 0),
            new MapDefault("woods", "Woods", 2),
            new MapDefault("shoreline", "Shoreline", 4),
            new MapDefault("interchange", "Interchange", -2),
            new MapDefault("rezervbase", "Reserve", -4),
            new MapDefault("lighthouse", "Lighthouse", 6),
            new MapDefault("tarkovstreets", "Streets of Tarkov", -6),
            new MapDefault("sandbox", "Ground Zero (under level 21)", -8),
            new MapDefault("sandbox_high", "Ground Zero (level 21+)", -8),
            new MapDefault("factory4_day", "Factory day", 1),
            new MapDefault("factory4_night", "Factory night", 1),
            new MapDefault("laboratory", "The Lab", 3),
            new MapDefault("labyrinth", "Labyrinth", -3),
            new MapDefault("terminal", "Terminal", 8),
            new MapDefault("icebreaker", "Icebreaker (backport)", -10)
        };

        public static string CanonicalId(string id) { return (id ?? string.Empty).Trim().ToLowerInvariant(); }

        public static double Normalize(double hours)
        {
            if (double.IsNaN(hours) || double.IsInfinity(hours)) return 0;
            return Math.Max(-23.99, Math.Min(23.99, hours));
        }

        public static DateTime Shift(DateTime time, double hours)
        {
            return time.AddHours(Normalize(hours));
        }
    }
}
