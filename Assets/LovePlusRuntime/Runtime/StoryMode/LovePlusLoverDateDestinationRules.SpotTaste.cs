using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverDateDestinationRules
    {
        //869 rejects unsupported girls and malformed personalities before362d90.
        public static uint DiningTaste(uint spot, uint girl, uint character)
            => girl >= 3 || character > 3 ? 0 : NextSpotTaste(spot, girl, character);

        //149 ->362d90. Reuse the original MapParam bytes, including detailed
        //spots. This returns all three preference levels;175 only tests dislike.
        public static uint NextSpotTaste(uint rawSpot, uint girl, uint character)
        {
            var spot = unchecked((short)rawSpot);
            if (spot == -1 || !MapPreferences.TryGetValue(spot, out var packed)) return 1;
            //362310/363ba0 append a computed flag after the three preference bytes.
            // Selector3 reads that flag; higher selectors leave the local buffer.
            if (girl >= 4) throw new ArgumentOutOfRangeException(nameof(girl));
            var bits = girl == 3 ? DecodedMapFlag(spot) : (packed >> ((int)girl * 8)) & 255u;
            var like = ArmBit(character);
            var dislike = ArmBit(unchecked(character + 4));
            if ((bits & dislike) != 0) return 0;
            return (bits & like) != 0 ? 2u : 1u;
        }

        private static uint DecodedMapFlag(short spot)
        {
            // Original362310 and363ba0 both append this byte at output+19.
            switch (spot)
            {
                case 209: case 213: case 403:
                case 11601: case 11602: case 11603: case 11903: return 0;
                default: return 1;
            }
        }

        private static uint ArmBit(uint count)
        {
            // ARM register LSL uses the low byte; C# instead masks to five bits.
            count &= 255;
            return count < 32 ? 1u << (int)count : 0;
        }
    }
}
