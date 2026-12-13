using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverQuestAgeSmokeTest
    {
        private sealed class Input : ILovePlusLoverDreamConditionInput
        {
            public DateTime Now;
            public bool TryRead(LovePlusLoverDreamField field, int index, out long value)
            { value = Now.Ticks; return field == LovePlusLoverDreamField.NativeClockTicks; }
            public bool TryWrite(LovePlusLoverDreamField field, int index, long value) => false;
        }
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/lover_quest_age_native.json")));
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState();
                foreach (var record in row["records"])
                {
                    var id = (int)record[0];
                    LovePlusFriendQuestState.Activate(state, id);
                    LovePlusFriendQuestState.CompleteFromScenario(state, id, new DateTime(2026, 10, (int)record[1]));
                }
                var now = new DateTime(2026, 10, 25, (int)row["hour"], 0, 0);
                Require(unchecked((uint)LovePlusLoverQuestPredicates.MinimumFinishedAge(state, (uint)row["argument"], now)) == (uint)row["actual"],
                    "Native quest age differs: " + row);
                var context = new LovePlusLoverDreamConditionContext(state, new Input { Now = now });
                Require(context.Evaluate(248, (uint)row["argument"], (uint)row["auxiliary"], (short)row["operand"]) == (bool)row["result"],
                    "Native quest age comparison differs: " + row);
            }
            var live = new ScenarioGameState();
            var date = new DateTime(2026, 10, 24);
            LovePlusFriendQuestState.Activate(live, 116);
            LovePlusFriendQuestState.CompleteFromScenario(live, 116, date);
            LovePlusFriendQuestState.CompleteFromScenario(live, 116, date.AddDays(1));
            live = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(JsonConvert.SerializeObject(live.CaptureSnapshot())));
            Require(LovePlusFriendQuestState.TryGetCompletionDate(live, 116, out var saved) && saved == date,
                "Completion date did not survive reload or inactive replay rewrote it.");
            LovePlusFriendQuestState.Activate(live, 13);
            LovePlusFriendQuestState.Complete(live, 13);
            try { LovePlusLoverQuestPredicates.MinimumFinishedAge(live, 13, date); throw new Exception("Missing legacy completion date fabricated."); }
            catch (NotSupportedException) { }
            Debug.Log("LOVEPLUS_LOVER_QUEST_AGE_OK native=" + ((JArray)proof["rows"]).Count + " date/roundtrip/inactive-replay/legacy");
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
