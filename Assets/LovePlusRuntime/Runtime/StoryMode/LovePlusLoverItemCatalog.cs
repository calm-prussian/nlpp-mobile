using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Category 6 gift metadata from 48ffbc and 48fb7c, not food inventory.</summary>
    public static class LovePlusLoverItemCatalog
    {
        // 48ffbc. Preserve the original inclusive boundaries and fallback group.
        public static int Group(uint item)
        {
            if (item <= 35 || item >= 52 && item <= 234) return 0;
            if (item >= 235 && item <= 246) return 1;
            if (item >= 247 && item <= 387 || item >= 465 && item <= 467 ||
                item >= 36 && item <= 51) return 2;
            if (item >= 388 && item <= 402) return 3;
            if (item >= 403 && item <= 417) return 4;
            if (item >= 418 && item <= 429) return 5;
            if (item >= 430 && item <= 462) return 6;
            return 7;
        }

        // TRB 040d entry used by 48fb7c. A negative entry means no status label.
        // States 6/12 additionally interpolate the original received month/day;
        // callers lacking that owner must not invent those dates.
        public static int StatusTextEntry(int status)
        {
            switch (status)
            {
                case 1: case 2: case 3: case 4: case 5:
                case 13: case 14: case 15: case 16: return 0;
                case 6: case 12: return 5;
                case 7: return 6;
                case 8: return 7;
                case 9: return 8;
                case 10: return 9;
                case 11: return 10;
                case 17: return 15;
                case 18: return 16;
                case 19: return 17;
                case 20: return 18;
                case 29: return 26;
                case 30: return 27;
                case 31: return 28;
                case 32: return 29;
                default: return -1;
            }
        }

        public static IReadOnlyList<int> OwnedItems(LovePlusLoverItemInventory inventory, int group = -1)
        {
            if (inventory == null) throw new ArgumentNullException(nameof(inventory));
            if (group < -1 || group > 7) throw new ArgumentOutOfRangeException(nameof(group));
            inventory.ValidateSavedShape();
            var result = new List<int>();
            for (var id = 0; id < inventory.owned.Length; id++)
                if (inventory.owned[id] && (group < 0 || Group((uint)id) == group)) result.Add(id);
            return result;
        }

        //The original secondary category6 bitbank records gifts given to her.
        //This is a read-only projection; unavailable legacy bits are omitted
        //and reported, never represented as known not-owned.
        public static IReadOnlyList<int> GivenItems(LovePlusLoverItemInventory inventory, int group, out bool complete)
        {
            if (inventory == null) throw new ArgumentNullException(nameof(inventory));
            if (group < -1 || group > 7) throw new ArgumentOutOfRangeException(nameof(group));
            inventory.ValidateSavedShape();
            complete = true;
            var result = new List<int>();
            for (var id = 0; id < 513; id++)
            {
                if (group >= 0 && Group((uint)id) != group) continue;
                if (!inventory.TryReadSecondaryOwned(id, out var owned)) { complete = false; continue; }
                if (owned) result.Add(id);
            }
            return result;
        }
    }
}
