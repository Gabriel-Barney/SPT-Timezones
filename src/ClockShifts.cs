using System;
using System.Runtime.CompilerServices;

namespace MainTimezones
{
    // Reference identity matters: two raids on the same map have two different clocks.
    // Weak keys allow Unity to release a completed raid normally.
    internal sealed class ClockShifts<T> where T : class
    {
        private sealed class Marker { }
        private readonly ConditionalWeakTable<T, Marker> applied = new ConditionalWeakTable<T, Marker>();
        private readonly object gate = new object();

        public bool ApplyOnce(T clock, double hours, Action<double> apply)
        {
            if (clock == null) return false;
            lock (gate)
            {
                if (applied.TryGetValue(clock, out _)) return false;
                apply(MapDefaults.Normalize(hours));
                applied.Add(clock, new Marker());
                return true;
            }
        }
    }
}
