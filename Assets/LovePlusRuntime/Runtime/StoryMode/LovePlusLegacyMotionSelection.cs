using System;
using System.Collections.Generic;
using System.IO;

namespace LovePlus.Scenario
{
    /// <summary>Original556994 ordered FF0 candidates. Its early low-mask inclusion
    /// intentionally bypasses the later region/condition filters.</summary>
    public static class LovePlusLegacyMotionSelection
    {
        public static int[] Candidates(byte[] normalizedMotions, uint category, uint reaction,
            uint region, byte conditionMode, int variant)
        {
            if (normalizedMotions == null || normalizedMotions.Length % 16 != 0)
                throw new InvalidDataException("Original normalized FF0 motion rows are required.");
            var result = new List<int>();
            for (var index = 0; index < normalizedMotions.Length / 16; index++)
            {
                var offset = index * 16;
                if (normalizedMotions[offset] != reaction) continue;
                var mask = U32(normalizedMotions, offset + 8);
                if ((mask & 0x1fe) != 0) { result.Add(index); continue; }
                if (region == 15) region = 4;
                var regions = U32(normalizedMotions, offset + 4);
                var allowed = regions == 0 || unchecked(region - 1) > 11 || (regions & (1u << (int)(region & 255))) != 0;
                if (region >= 1 && region <= 4 && (mask & 0x200) != 0) allowed = true;
                if ((region == 6 || region == 7) && (mask & 0x400) != 0) allowed = true;
                if (category == 0 || category == 6 || category == 7 || category == 9)
                {
                    if ((mask & 0x380000) != 0) allowed = false;
                }
                else if (conditionMode == 0)
                {
                    if ((mask & 0x280000) != 0) allowed = false;
                }
                else if (conditionMode == 1 && (mask & 0x280000) == 0) allowed = false;
                if (variant == 0 && (mask & 0x280000) != 0) allowed = false;
                else if (variant == 1 && (mask & 0x280000) == 0) allowed = false;
                else if (variant == 2 && (mask & 0x20000) == 0) allowed = false;
                else if (variant == 3 && (mask & 0x40000) == 0) allowed = false;
                if (allowed) result.Add(index);
            }
            return result.ToArray();
        }

        public static int Select(byte[] normalizedMotions, uint category, uint reaction,
            uint region, byte conditionMode, int variant, Func<ushort, uint> randomBelow)
        {
            if (randomBelow == null) throw new ArgumentNullException(nameof(randomBelow));
            var candidates = Candidates(normalizedMotions, category, reaction, region, conditionMode, variant);
            if (candidates.Length == 0) return -1;
            var selected = randomBelow(unchecked((ushort)candidates.Length));
            if (selected >= candidates.Length) throw new InvalidOperationException("Original random source exceeded its supplied bound.");
            return candidates[selected];
        }
        private static uint U32(byte[] value, int offset) => (uint)(value[offset] | value[offset + 1] << 8 | value[offset + 2] << 16 | value[offset + 3] << 24);
    }
}
