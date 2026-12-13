using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodCollectionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/food_collection_native.json"));
            var count = 0;
            foreach (var row in fixture["rows"])
            {
                var state = new ScenarioGameState();
                foreach (var raw in row["foods"])
                {
                    var food = (uint)raw;
                    state.WriteBitFlag(food + (food <= 600 ? 0x0400013cu : 0x040003ebu), 1);
                    state.WriteU8Flag(food + (food <= 600 ? 0x04000248u : 0x040005f0u), food % 12 + 1);
                    state.WriteU8Flag(food + (food <= 600 ? 0x040004a0u : 0x0400060eu), food % 28 + 1);
                }
                var entries = LovePlusFoodCollection.Read(state);
                Need((int)row["count"] == (((int)row["presence"] & 1) != 0 ? entries.Count : 0), "Original bit-owner count differs.");
                if ((int)row["presence"] == 3)
                {
                    var index = (uint)row["index"];
                    var entry = index < entries.Count ? entries[(int)index] : null;
                    Need((uint)row["id"] == (entry?.Food ?? 0) && (byte)row["month"] == (entry?.Month ?? 0) &&
                        (byte)row["day"] == (entry?.Day ?? 0), "Original collection descriptor differs: " + row + " actual=" + (entry == null ? "null" : entry.Food+":"+entry.Month+":"+entry.Day));
                    if (entry != null)
                    {
                        Need((int)row["texts"][0][1] == 0x6300 && (int)row["texts"][1][1] == 0x6301 &&
                            (int)row["texts"][0][2] == entry.Food, "Original title/description TRB differs.");
                        var flag = LovePlusFoodCollection.ViewedFlag(entry.Index);
                        state.WriteBitFlag(flag, 1);
                        Need(LovePlusFoodCollection.Open(state, entry.Index, out var opened) && opened.Food == entry.Food &&
                            state.ReadBitFlag(flag) == 0, "Actual detail does not clear original dense-index bit.");
                    }
                }
                count++;
            }
            foreach (var row in fixture["viewed"])
            {
                var changed = row["changed"].Values<uint>().ToArray();
                var expected = (bool)row["present"] ? new[] { LovePlusFoodCollection.ViewedFlag(unchecked((int)(uint)row["index"])) } : Array.Empty<uint>();
                Need(changed.SequenceEqual(expected), "Original signed viewed-index ABI differs."); count++;
            }
            var live = new LovePlusProgressionState();
            var saveState = new ScenarioGameState();
            Need(LovePlusFoodCollection.Read(saveState).Count == 0, "Empty save invents foods.");
            // Actual producer879, not a synthetic collection grant.
            LovePlusLoverFoodRecord.Record(saveState, 1, 236, 11, 1, 99, 7);
            var before = JsonConvert.SerializeObject(saveState.CaptureSnapshot());
            var list = LovePlusFoodCollection.Read(saveState);
            Need(list.Select(e => e.Food).SequenceEqual(new ushort[] { 1, 236 }), "Real879 did not populate collection.");
            Need(list[0].Month == 0 && list[1].Month == 11 && list[1].Day == 1, "First meal dates were invented/lost.");
            Need(!LovePlusFoodCollection.Open(saveState, -1, out _) && !LovePlusFoodCollection.Open(saveState, 2, out _), "Invalid UI index accepted.");
            Need(before == JsonConvert.SerializeObject(saveState.CaptureSnapshot()), "Browsing or invalid selection mutated records.");
            saveState.WriteBitFlag(LovePlusFoodCollection.ViewedFlag(1), 1);
            Need(LovePlusFoodCollection.Open(saveState, 1, out _), "Detail rejected actual recorded food.");
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(live, saveState, 1, DateTimeOffset.UnixEpoch))));
            Need(LovePlusFoodCollection.Read(restored.ScenarioState).Count == 2 &&
                restored.ScenarioState.ReadBitFlag(LovePlusFoodCollection.ViewedFlag(1)) == 0, "Collection/read state lost on save.");
            Debug.Log("LoverFoodCollectionSmokeTest PASS " + count + " original ARM collection/read cases plus879/save roundtrip.");
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
