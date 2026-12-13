using System;
using System.IO;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverShopSmokeTest
    {
        [Serializable] private sealed class Fixture { public StatusRow[] status; public OfferRow[] offers; }
        [Serializable] private sealed class StatusRow { public int old; public int @new; public int value; public int[] selected; public int count; }
        [Serializable] private sealed class OfferRow
        { public int shop, season, time, girl, variant; public int[] indices; public uint[] random_values; }
        public static void RunFromCommandLine()
        {
            var fixture = JsonUtility.FromJson<Fixture>(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_shop_native.json")));
            foreach (var row in fixture.status)
            {
                var state = new LovePlusLoverItemInventory();
                state.RecordPurchase(464, 2026, 10, 16);
                state.SetStatus(464, row.old); state.SetStatus(464, row.@new);
                var actual = new[] { state.selected2, state.selected3, state.selected5, state.selected7 };
                if (state.GetStatus(464) != row.value || state.CountStatus((uint)row.value) != row.count)
                    throw new InvalidOperationException("Native item status/count differs.");
                for (var i = 0; i < 4; i++) if (actual[i] != row.selected[i])
                    throw new InvalidOperationException("Native equipped slot differs.");
            }
            foreach (var row in fixture.offers)
            {
                var state = new LovePlusLoverItemInventory();
                var shop = LovePlusLoverShopCatalog.Shops[row.shop];
                if (row.variant != 0) foreach (var product in shop.Products)
                {
                    state.RecordPurchase(product.ItemId, 2026, 10, 16);
                    state.SetStatus((uint)product.ItemId, row.variant == 2 ? 2 : 1);
                }
                var cursor = 0;
                var hour = row.time == 0 ? 0 : row.time == 4 ? 15 : 21;
                var month = new[] { 3, 6, 9, 12 }[row.season];
                var result = LovePlusLoverShopCatalog.BuildOffers(row.shop,
                    new DateTime(2026, month, 16, hour, 0, 0), row.girl, 3, 20,
                    state, null, bound => row.random_values[cursor++]);
                if (result.Count != row.indices.Length) throw new InvalidOperationException("Native offer count differs.");
                for (var i = 0; i < result.Count; i++)
                    if (!ReferenceEquals(result[i], shop.Products[row.indices[i]]))
                        throw new InvalidOperationException("Native offer order differs.");
            }
            Debug.Log("LOVEPLUS_LOVER_SHOP_OK status=" + fixture.status.Length + " offers=" + fixture.offers.Length);
        }
    }
}
