using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverInventoryConditionSmokeTest
    {
        private sealed class KnownAbsentInventory : ILovePlusLoverDreamConditionInput
        {
            public bool TryRead(LovePlusLoverDreamField field, int index, out long value)
            { value = 0; return field == LovePlusLoverDreamField.GiftStatus1Count; }
            public bool TryWrite(LovePlusLoverDreamField field, int index, long value) => false;
        }

        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_inventory_condition_native.json"));
            var states = new Dictionary<string, LovePlusProgressionState>();
            var state = new ScenarioGameState(); var count = 0;
            foreach (var row in proof["rows"])
            {
                var items = row["items"].Select(value => (int)value).ToArray();
                var key = string.Join(",", items);
                if (!states.TryGetValue(key, out var progression))
                {
                    progression = new LovePlusProgressionState();
                    progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                    foreach (var item in items) progression.LoverMode.Inventory.RecordPurchase(item, 2026, 12, 24);
                    progression = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                        LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch)))).Progression;
                    states.Add(key, progression);
                }
                ILovePlusLoverDreamConditionInput input = (string)row["owner"] == "present"
                    ? new LovePlusLoverDreamProgressionInput(progression, new DateTime(2026, 12, 24), scenarioState: state)
                    : (ILovePlusLoverDreamConditionInput)new KnownAbsentInventory();
                var before = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch).progression);
                var actual = new LovePlusLoverDreamConditionContext(state, input).Evaluate(233,
                    (uint)row["argument"], (uint)row["auxiliary"], (short)row["operand"]);
                Need(actual == (bool)row["result"], "Original inventory selector233 differs: " + row);
                Need(JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch).progression) == before, "Read-only inventory predicate changed state.");
                count++;
            }
            foreach (var missing in new[] { "owned", "status" })
            {
                var original = states["0"];
                JObject document;
                using (var reader = new JsonTextReader(new StringReader(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(original, state, 1, DateTimeOffset.UnixEpoch))))
                    { DateParseHandling = DateParseHandling.None }) document = JObject.Load(reader);
                ((JObject)document.SelectToken("progression.lover_mode.inventory")).Remove(missing);
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(document.ToString()));
                var before = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(restored.Progression, restored.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression);
                foreach (var operand in new short[] { 0, 1, -1 })
                {
                    var rejected = false;
                    try { new LovePlusLoverDreamConditionContext(restored.ScenarioState,
                        new LovePlusLoverDreamProgressionInput(restored.Progression, new DateTime(2026, 12, 24),
                            scenarioState: restored.ScenarioState)).Evaluate(233, 0, 0, operand); }
                    catch (NotSupportedException) { rejected = true; }
                    Need(rejected && JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(restored.Progression, restored.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression) == before,
                        "Missing legacy inventory was guessed as a known absent native owner.");
                }
            }
            RenewalVoiceConditionsSmokeTest.RunFromCommandLine();
            LoverHomeRtcSmokeTest.RunFromCommandLine();
            Debug.Log("LOVER_INVENTORY_CONDITION_OK cases=" + count + " original inversion + real serialized purchases + known absent boundary + unknown old banks + voice/RTC regressions");
        }

        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
