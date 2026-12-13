using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Process-owned native RNG. Save owners do not serialize this stream;
    /// explicit scenario checkpoints may capture and restore its four words.
    /// </summary>
    public sealed class ScenarioRandomStream
    {
        internal uint[] StateWords { get; }

        public ScenarioRandomStream(uint seed)
        {
            StateWords = CreateState(seed);
        }

        public static ScenarioRandomStream FromLocalClock(DateTime localNow)
        {
            // 0x6ebdb8 packs the original calendar fields into a single seed.
            // Weekday is deliberately absent; milliseconds occupy bits 16+.
            var seed = unchecked((uint)(localNow.Year + localNow.Month + localNow.Hour +
                localNow.Day * 256 + localNow.Second) +
                ((uint)localNow.Minute << 26) + ((uint)localNow.Millisecond << 16));
            return new ScenarioRandomStream(seed);
        }

        internal static uint[] CreateState(uint seed)
        {
            var words = new uint[4];
            words[0] = seed;
            for (var index = 1; index < words.Length; index++)
            {
                words[index] = unchecked(words[index - 1] * 1812433253u + 1u);
            }
            return words;
        }
    }
}
