using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateStageClockComparison
    {
        public static int Verify(string root)
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_stage_clock_native.json")));
            var count = 0;
            foreach (var row in doc["backgrounds"])
            {
                var classification = (int)row["classification"];
                var group = classification == 3 ? 2 : classification == 4 ? 1 : classification == 6 ? 3 : 0;
                Require(LovePlusLoverDateStageRules.WarmthGroup((int)row["background"]) == group &&
                    LovePlusLoverDateStageRules.IsExcluded((int)row["background"]) == ((int)row["excluded"] != 0), "Background classification", row);
                count++;
            }
            foreach (var row in doc["warmth_cases"])
            {
                Require(LovePlusLoverDateStageRules.Warmth((int)row["background"], (byte)row["month_byte"],
                    (byte)row["scheduled_hour_byte"]) == (uint)row["result"], "Warmth", row);
                count++;
            }
            foreach (var row in doc["warmth_owner_boundaries"])
            {
                var actual = (bool)row["date_present"] && (bool)row["context_present"]
                    ? LovePlusLoverDateStageRules.Warmth((int)row["background"], (byte)row["month_byte"], (byte)row["scheduled_hour_byte"]) : 0u;
                Require(actual == (uint)row["result"], "Warmth owner", row);
                count++;
            }
            foreach (var row in doc["clock_cases"])
            {
                var input = row["source"].ToObject<LovePlusLoverDateStageRules.Clock>();
                var actual = LovePlusLoverDateStageRules.ScriptClock(input, (int)row["scheduled_hour"]);
                Require(JToken.DeepEquals(JObject.FromObject(actual), row["after"]), "Stage clock", row);
                Require(JToken.DeepEquals(JObject.FromObject(input), row["source"]), "Stage clock mutated input", row);
                var restored = JsonConvert.DeserializeObject<LovePlusLoverDateStageRules.Clock>(JsonConvert.SerializeObject(actual));
                Require(JToken.DeepEquals(JObject.FromObject(restored), row["after"]), "Clock persistence", row);
                count++;
            }
            foreach (var row in doc["get_hour_dispatcher"]["cases"])
            {
                LovePlusLoverDateStageRules.Clock? clock = (bool)row["script_present"]
                    ? new LovePlusLoverDateStageRules.Clock { hour = (byte)row["hour_byte"] } : (LovePlusLoverDateStageRules.Clock?)null;
                Require(LovePlusLoverDateStageRules.GetHour(clock) == (uint)row["result"], "Signed process hour", row);
                count++;
            }
            return count;
        }

        private static void Require(bool value, string label, JToken row)
        { if (!value) throw new InvalidOperationException(label + " differs from original ARM: " + row); }
    }
}
