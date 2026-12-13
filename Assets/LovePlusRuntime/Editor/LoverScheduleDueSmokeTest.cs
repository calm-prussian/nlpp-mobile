using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverScheduleDueSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_schedule_due_native.json")));
            foreach (var row in proof["rows"])
            {
                var snapshot = LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot();
                snapshot.active_slot = (byte)row["active"];
                for (var index = 0; index < 4; index++)
                {
                    snapshot.slots[index].category = (byte)row["categories"][index];
                    snapshot.slots[index].event_processed = (byte)((int)row["mask"] >> index & 1);
                }
                var plan = LovePlusLoverSchedulePlanState.Restore(snapshot);
                var now = new DateTime(2026, 10, (int)row["day"], (int)row["hour"], (int)row["minute"], (int)row["second"]);
                var found = plan.TrySelectDue(new DateTime(2026, 10, 25), now, out var selected);
                var expected = row["expected"];
                Require(found == (bool)expected["found"], "Original due readiness differs: " + row);
                Require(selected == (found ? (int)expected["selected"] : -1), "Original due order differs: " + row);
                Require(plan.ActiveSlot == (found ? selected : (int)expected["active"]),
                    "Original due reservation differs: " + row);
                for (var index = 0; index < 4; index++)
                    Require(plan.Record(index).Grade == 5 && plan.Record(index).EventProcessed == snapshot.slots[index].event_processed,
                        "Selecting due action changed its outcome.");
                var restored = LovePlusLoverSchedulePlanState.Restore(
                    JsonConvert.DeserializeObject<LovePlusLoverSchedulePlanSnapshot>(JsonConvert.SerializeObject(plan.CaptureSnapshot())));
                Require(restored.ActiveSlot == plan.ActiveSlot, "Active slot was not persisted.");
            }
            foreach (var row in proof["begin"])
            {
                var snapshot = LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot();
                snapshot.active_slot = 0;
                snapshot.slots[0].category = (byte)row["category"];
                snapshot.slots[0].grade = (byte)row["grade"];
                var plan = LovePlusLoverSchedulePlanState.Restore(snapshot);
                var stateSnapshot = new ScenarioGameState().CaptureSnapshot();
                const uint raw = 0xffffffff;
                stateSnapshot.random_state_words = new[] { 0u, 1u, 0u, raw ^ raw >> 19 };
                var state = ScenarioGameState.FromSnapshot(stateSnapshot);
                var before = state.CaptureRandomState();
                Require(plan.TryBeginDue(state, out var slot, out var grade) && slot == 0 &&
                    grade == (int)row["after_grade"] && plan.Record(0).EventProcessed == (byte)row["processed"],
                    "Original begin/grade marker differs: " + row);
                Require(state.CaptureRandomState().SequenceEqual((int)row["calls"] == 1
                    ? new[] { 1u, 0u, before[3], raw } : before), "Begin RNG count differs.");
                var after = state.CaptureRandomState();
                Require(!plan.TryBeginDue(state, out slot, out grade) && state.CaptureRandomState().SequenceEqual(after),
                    "Repeated begin rolled or processed twice.");
            }
            Debug.Log("LOVEPLUS_LOVER_SCHEDULE_DUE_OK selections=1507 begin=36");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
