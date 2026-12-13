using System;

namespace LovePlus.Scenario
{
    // Original55dcd8 classification. The caller supplies the actual old
    // hit-test region (57b55c), never a Renewal region substituted by name.
    public static class LovePlusLegacyKissTouchRules
    {
        private static readonly byte[] Regions = { 0, 1, 2, 6, 8, 4, 10, 0, 0, 4, 5, 5, 3, 3, 11, 11, 0, 0, 0, 0, 0, 0, 12, 12 };
        private static readonly byte[] Codes = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };
        private static readonly byte[] Indices = { 2, 5, 6, 7, 3, 5, 4, 5, 6, 7, 8, 6, 8, 4, 2, 4, 5, 6, 2, 3, 10, 2, 5, 10, 4, 5, 6, 10, 3, 7, 8, 10, 1, 8, 4, 2, 3, 6, 10, 5, 7, 10, 2, 5, 7, 8, 6, 8, 10, 2, 3, 6, 10, 5, 8, 4, 2, 3, 6, 7, 5, 8, 10, 2, 3, 5, 7, 6, 8, 10, 2, 3, 7, 8, 2, 3, 10, 2, 5, 10, 4, 5, 6, 10, 5, 6, 7, 10, 1, 8, 4, 5, 6, 8, 10, 1, 7, 4, 5, 6, 7, 8, 1, 8, 4, 3, 5, 6, 10, 1, 7, 4, 5, 6, 7, 10, 3, 8, 4, 2, 5, 7, 10, 3, 6, 4, 2, 5, 6, 8, 3, 7, 4, 2, 3, 5, 6, 3, 7, 4, 2, 3, 6, 7, 5, 8, 10, 2, 3, 5, 7, 6, 8, 10, 2, 3, 7, 8, 5, 6, 10, 2, 5, 6, 7, 3, 8, 10 };

        public static byte Target(int girl, byte mode, int tier, int target)
        {
            if (girl < 0 || girl > 2 || tier < 0 || tier > 3 || target < 0 || target > 6) throw new ArgumentOutOfRangeException();
            return Codes[Indices[girl * 56 + (mode == 1 ? 28 : 0) + tier * 7 + target]];
        }

        public readonly struct Result
        {
            public readonly byte Reaction;
            public readonly byte Region;
            public readonly bool FirstAxis;
            public Result(byte reaction, byte region, bool firstAxis)
            { Reaction = reaction; Region = region; FirstAxis = firstAxis; }
        }

        public static Result Classify(int girl, byte mode, int actualModePoints,
            ushort goodTargetIndex, ushort badTargetIndex, uint nativeHitRegion, bool alternate)
        {
            if (girl < 0 || girl > 2 || goodTargetIndex > 3 || badTargetIndex > 2)
                throw new ArgumentOutOfRangeException("Original old kiss target indices are required.");
            var region = nativeHitRegion > 0 && nativeHitRegion < 24 ? Regions[nativeHitRegion] : (byte)0;
            if (alternate && (region == 6 || region == 8)) region = 7;
            var firstAxis = mode == 1;
            var points = unchecked((byte)actualModePoints);
            var tier = points >= 213 ? 1 : points >= 117 ? 2 : 3;
            var offset = girl * 56 + (firstAxis ? 28 : 0) + tier * 7;
            var good = Codes[Indices[offset + goodTargetIndex]];
            var bad = Codes[Indices[offset + badTargetIndex + 4]];
            return new Result(good == region ? (byte)4 : bad == region ? (byte)6 : (byte)5, region, firstAxis);
        }
    }
}
