using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverQuestFinishedSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_quest_finished_native.json")));
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState();
                var id = (uint)row["record"];
                // Explicit original-format fixture; avoids legacy enum migration.
                state.WriteNativeValue(0xa5f26000u + id, 1);
                state.WriteNativeValue(0xa5f20000u + id, (uint)row["flags"]);
                var actual = LovePlusLoverQuestPredicates.AnyFinished(state, (uint)row["argument"]);
                var operand = (int)row["operand"];
                var compared = operand == 0 || operand == 2 ? actual :
                    operand == 1 || operand == 5 ? !actual : operand == 3;
                Require(compared == (bool)row["result"], "Native finished quest predicate differs: " + row);
            }
            var live = new ScenarioGameState();
            LovePlusFriendQuestState.Activate(live, 116);
            Require(!LovePlusLoverQuestPredicates.AnyFinished(live, 1000), "Active quest became finished.");
            LovePlusFriendQuestState.Complete(live, 116);
            var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(
                JsonConvert.SerializeObject(live.CaptureSnapshot())));
            Require(LovePlusLoverQuestPredicates.AnyFinished(restored, 1000) &&
                LovePlusLoverQuestPredicates.AnyFinished(restored, 1002) &&
                !LovePlusLoverQuestPredicates.AnyFinished(restored, 1001), "Real quest completion lost its native group membership.");
            Debug.Log("LOVEPLUS_LOVER_QUEST_FINISHED_OK native=7252 lifecycle=save-roundtrip");
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
