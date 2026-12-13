using System;

namespace LovePlus.Scenario
{
    /// <summary>Per-owner history; never shared with model/material resource caches.</summary>
    public sealed class LovePlusCoordinateHistory
    {
        public LovePlusCoordinateAppearance Temporary;
        public LovePlusCoordinateAppearance Casual;
        public int BathSelector = -1;
        public uint BathVariant;
        public int LookKind = -1;
        public readonly int[] RecentSelectors = { -1, -1, -1 };
        public readonly uint[] RecentVariants = new uint[3];

        public void Remember(int selector, uint variant)
        {
            for (var index = 2; index > 0; index--)
            {
                RecentSelectors[index] = RecentSelectors[index - 1];
                RecentVariants[index] = RecentVariants[index - 1];
            }
            RecentSelectors[0] = selector;
            RecentVariants[0] = variant;
        }

        public bool IsRecent(int selector, uint variant)
        {
            for (var index = 0; index < 3; index++)
                if (RecentSelectors[index] == selector && RecentVariants[index] == variant) return true;
            return false;
        }
    }
}
