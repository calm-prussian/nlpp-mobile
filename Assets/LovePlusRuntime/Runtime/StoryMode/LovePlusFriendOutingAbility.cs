using System;

namespace LovePlus.Scenario
{
    public static class LovePlusFriendOutingAbility
    {
        public static int EffectIndex(int gameDay, int birthMonth, int birthDay, int slot)
        {
            if (gameDay < 0) throw new ArgumentOutOfRangeException(nameof(gameDay));
            if (birthMonth < 1 || birthMonth > 12)
                throw new ArgumentOutOfRangeException(nameof(birthMonth));
            if (birthDay < 1 || birthDay > DateTime.DaysInMonth(2000, birthMonth))
                throw new ArgumentOutOfRangeException(nameof(birthDay));
            if (slot < 0 || slot >= 4) throw new ArgumentOutOfRangeException(nameof(slot));

            // 4b0d00 and 4b0cd4 supply one-based game day and the profile's
            // normalized birthday. 4df010..4df048 combines them with OR.
            var seed = unchecked((uint)gameDay + 1u) | (2000u << 16) |
                ((uint)birthMonth << 12) | ((uint)birthDay << 7);
            var x = seed;
            var y = unchecked(x * 0x6c078965u + 1u);
            var z = unchecked(y * 0x6c078965u + 1u);
            var w = unchecked(z * 0x6c078965u + 1u);
            var result = 0;
            // 54a114 stores four consecutive draws. This local generator
            // leaves the live scenario RNG unchanged when previewing a plan.
            for (var index = 0; index < 4; index++)
            {
                var t = x ^ (x << 11);
                x = y;
                y = z;
                z = w;
                w = w ^ (w >> 19) ^ t ^ (t >> 8);
                if (index == slot) result = (int)(w % 12u);
            }
            return result;
        }

        public static int[] EffectsForIndex(int index)
        {
            if (index < 0 || index >= 12) throw new ArgumentOutOfRangeException(nameof(index));
            // 54a09c -> 1ff7f4 uses a freshly constructed 3e3530 container.
            // Its minimum is zero, so the attempted -2 on another axis is
            // clamped away by the original setter before settlement.
            var result = new int[4];
            result[index % 4] = 10;
            return result;
        }
    }
}
