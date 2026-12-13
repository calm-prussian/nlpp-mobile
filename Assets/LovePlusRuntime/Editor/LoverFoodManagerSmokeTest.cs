using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodManagerSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_manager_data_native.json"));
            for (uint girl = 0; girl < 3; girl++)
            for (uint food = 0; food < 704; food++)
            {
                var dishes = LovePlusLoverFoodManagerData.Create(food, girl, null);
                var expected = doc["sets"][(int)food];
                Require(dishes.Count == expected["dishes"].Count(), "Original dish count.");
                for (var i = 0; i < dishes.Count; i++)
                {
                    var dish = dishes[i]; var e = expected["dishes"][i];
                    var metadata = doc["elements"][(int)dish.Element];
                    Require(dish.Element == (uint)e["element"] && dish.Metadata.SequenceEqual(metadata["metadata"].Values<uint>()) &&
                        dish.Nodes.SequenceEqual(metadata["nodes"].Values<uint>()) &&
                        dish.Position.SequenceEqual(e["position"].Values<float>()) && dish.Rotation.SequenceEqual(e["rotation"].Values<float>()) &&
                        dish.Scale.SequenceEqual(e["scale"].Values<float>()), "Original element/transform data.");
                    var parts = metadata["parts"].Select(p => p.Values<uint>().ToArray()).ToList();
                    var genre = (uint)metadata["genre"];
                    if (genre != 0) parts.Add(doc["models"][checked((int)((((genre < 33 ? genre : 33) * 29 + (uint)expected["category"]) * 3 + girl) * 3))].Values<uint>().ToArray());
                    Require(parts.Count == dish.Parts.Count, "Original model count.");
                    for (var p = 0; p < parts.Count; p++)
                        Require(parts[p].SequenceEqual(new[] { dish.Parts[p].ModelId, dish.Parts[p].MetadataId, dish.Parts[p].TextureId }), "Original model IDs.");
                }
            }
            foreach (var row in JObject.Parse(File.ReadAllText("tools/data/lover_food_manager_portions_native.json"))["rows"])
                Require(LovePlusLoverFoodManagerState.EvaluatePortion((int)row["count"], (int)row["initial"],
                    (uint)row["amount"], (bool)row["present"]) == (int)row["result"], "Original25ecec portion mutation.");
            foreach (var row in JObject.Parse(File.ReadAllText("tools/data/lover_food_material_variants_native.json"))["rows"])
            {
                var inventory = LovePlusLoverItemInventory.CreateNew();
                for (var i = 0; i < inventory.status.Length; i++) inventory.status[i] = (byte)row["status"];
                inventory.specialAccessoryOwned[12] = (bool)row["owned"];
                Require(LovePlusLoverFoodManagerData.ResolveMaterialVariant((bool)row["special"] ? 1u : 316u,
                    (uint)row["genre"], inventory) == (uint)row["result"], "Original264998 material variant.");
            }
            var clears = 0;
            var manager = new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(), 0, _ => { }, _ => { }, () => clears++);
            manager.BeginInitialize(); var first = manager.PendingTicket;
            Require(first != null && manager.State == 3 && manager.CompleteInitialLoad(first), "Initial loading explicit completion.");
            manager.BeginFoodset(316); var next = manager.PendingTicket;
            Require(next != null && manager.State == 6 && !manager.CompleteInitialLoad(next) && !manager.CompleteFoodsetPresentation(first), "Stale and wrong lifecycle rejected.");
            Require(manager.VisibleCount == 1 && manager.ReadDish(0, 1) == 2, "Original visible/metadata.");
            //266a14 checks the logical part/node collections, not the later
            //whole resource-ready flag. State8 resets these portions below.
            manager.Consume(0, 1); Require(manager.Dishes[0].Consumed == 1, "Original descriptor portion before overall ready.");
            Require(manager.CompleteFoodsetPresentation(next), "Actual presentation completion.");
            manager.Consume(0, 1); Require(manager.Dishes[0].Consumed == 1, "Original portion increment.");
            manager.Consume(0, 500); Require(manager.Dishes[0].Consumed == 3, "Original upper bound.");
            manager.Consume(0, 65535); Require(manager.Dishes[0].Consumed == 0, "Original portion reset.");
            manager.BeginInitialize(); Require(manager.TryReadProcessValue(LovePlusLoverFoodManagerState.FoodsetHash, out var retained) && retained == 1 && clears == 0, "564 preserves registered old values.");
            manager.Release(); Require(clears == 1 && manager.PendingTicket == null && manager.VisibleCount == 0 && manager.HasFoodOwner, "565 clears meal but keeps constructed owner.");
            Debug.Log("LoverFoodManagerSmokeTest passed: 2112 original food/girl descriptor sets,96 original portions,4488 original material variants; actual-ticket loading, stale completion, portion collection gate, KVS lifetime.");
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
