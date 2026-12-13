using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverShopCatalog
    {
        public sealed class Product
        {
            public readonly int Category, ItemId, Price, Mask, Variant, Gate;
            public Product(int category, int itemId, int price, int mask, int variant, int gate)
            { Category = category; ItemId = itemId; Price = price; Mask = mask; Variant = variant; Gate = gate; }
        }
        public sealed class Shop
        {
            public readonly int Limit, Mode;
            public readonly Product[] Products;
            public Shop(int limit, int mode, Product[] products)
            { Limit = limit; Mode = mode; Products = products; }
        }

        public static int Season(int month) => month < 1 || month > 12 ? 4 :
            month >= 3 && month < 6 ? 0 : month >= 6 && month < 9 ? 1 : month >= 9 && month < 12 ? 2 : 3;
        public static int TimeBand(int hour)
        {
            for (var i = 0; i < TimeThresholds.Length; i++) if (hour < TimeThresholds[i]) return i;
            return 6;
        }
        public static bool IsExclusiveCategory(int shop, int category)
        {
            if (shop < 0 || shop >= Shops.Length) return false;
            foreach (var row in Shops[shop].Products) if (row.Category != category) return false;
            return true; // 491d6c returns true for the empty descriptor too.
        }

        // 4917b0 retains the original groups/order and random removal. Parameters
        // are native owner values, not inferred from displayed appearance.
        public static IReadOnlyList<Product> BuildOffers(int shop, DateTime date, int loverGirl,
            int skillLevel, uint accessLevel, LovePlusLoverItemInventory inventory,
            Func<int, bool> category2Owned, Func<uint, uint> random)
        {
            if (shop < 0 || shop >= Shops.Length || loverGirl < -1 || loverGirl > 2)
                throw new ArgumentOutOfRangeException();
            if (inventory == null || random == null) throw new ArgumentNullException();
            inventory.ValidateSavedShape();
            var spec = Shops[shop];
            var mask = SeasonMasks[Season(date.Month)] | TimeMasks[TimeBand(date.Hour)] |
                (loverGirl < 0 ? 0 : GirlMasks[loverGirl]);
            var fresh = new List<Product>();
            var owned = new List<Product>();
            var equipped = new List<Product>();
            foreach (var product in spec.Products)
            {
                var gate = product.Gate;
                if ((gate == 0 && skillLevel <= 1) || (gate == 1 && skillLevel < 3) ||
                    (gate == 2 && skillLevel < 3 && accessLevel < 16) ||
                    (gate == 3 && skillLevel < 3 && accessLevel < 18) ||
                    (gate == 4 && skillLevel < 3 && accessLevel < 20) || (mask & ~product.Mask) != 0)
                    continue;
                var group = 0;
                if (product.Category == 6 && inventory.HasPurchaseRecord(product.ItemId))
                {
                    var value = inventory.GetStatus((uint)product.ItemId);
                    group = value >= 2 && value <= 5 || value >= 7 && value <= 11 ? 2 : 1;
                }
                else if (product.Category == 2)
                {
                    if (category2Owned == null) throw new InvalidOperationException("Category 2 inventory is required by this shop.");
                    if (category2Owned(product.ItemId)) group = 1;
                }
                (group == 0 ? fresh : group == 1 ? owned : equipped).Add(product);
            }
            if (spec.Limit == 0) { fresh.AddRange(owned); fresh.AddRange(equipped); return fresh; }
            var remaining = spec.Limit - fresh.Count;
            if (remaining <= 0) return fresh;
            if (remaining >= owned.Count)
            {
                fresh.AddRange(owned);
                remaining -= owned.Count;
                owned = equipped;
            }
            while (remaining-- > 0 && owned.Count != 0)
            {
                var index = checked((int)random((uint)owned.Count));
                if (index < 0 || index >= owned.Count) throw new InvalidOperationException("Native RNG exceeded bound.");
                fresh.Add(owned[index]);
                owned[index] = owned[owned.Count - 1];
                owned.RemoveAt(owned.Count - 1);
            }
            return fresh;
        }
    }
}
