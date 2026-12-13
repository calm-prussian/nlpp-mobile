using System;
using System.Diagnostics;

namespace LovePlus.Models
{
    /// <summary>Opt-in load phase timings. Async phases report wall time, not CPU time.</summary>
    public static class LovePlusModelLoadTiming
    {
        public static event Action<string, double> Sampled;

        public static Stopwatch Start() => Sampled == null ? null : Stopwatch.StartNew();

        public static void Mark(Stopwatch clock, string phase)
        {
            if (clock == null) return;
            var milliseconds = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            Sampled?.Invoke(phase, milliseconds);
        }
    }
}
