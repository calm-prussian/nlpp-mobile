using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverEventGiftSelectionSmokeTest
    {
        public static int Verify()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_event_gift_native.json"));
            var count = 0;
            foreach (var row in doc["rows"])
            {
                var date = row["date"].Values<int>().ToArray();
                var owned = row["owned"].Values<int>().ToHashSet();
                var actual = LovePlusLoverEventGiftSelection.Select((uint)row["girl"], (uint)row["kind"],
                    new DateTime(date[0], date[1], date[2], date[3], 0, 0),
                    (int)row["birthday"][0], (int)row["birthday"][1], 0, owned.Contains);
                if (actual != (uint)row["result"]) throw new InvalidOperationException("Original1009 result differs: " + row);
                count++;
                var inventory = LovePlusLoverItemInventory.CreateNew();
                foreach (var item in owned) inventory.specialAccessoryOwned[item] = true;
                var profile = new LovePlusPlayerProfile("A", "B", "あ", "い", (int)row["birthday"][0], (int)row["birthday"][1]);
                var state = new ScenarioGameState();
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot());
                var registry = new NativeCommandRegistry();
                LovePlusLoverEventGiftSelection.ConfigureDate(registry, inventory, profile,
                    () => new DateTime(date[0], date[1], date[2], date[3], 0, 0));
                var runtime = new ScenarioRuntime(state, registry);
                var result = LoverDateScriptSmokeTest.Execute(runtime,
                    LoverDateScriptSmokeTest.Call(1009, (uint)row["kind"], (uint)row["girl"]));
                if (result != actual || before != Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot()))
                    throw new InvalidOperationException("Original1009 VM binding/result/RNG differs.");
                count++;
            }
            Debug.Log("LOVER_EVENT_GIFT_SELECTION_PASS " + count);
            return count;
        }
        public static void RunFromCommandLine() => Verify();
    }
}
