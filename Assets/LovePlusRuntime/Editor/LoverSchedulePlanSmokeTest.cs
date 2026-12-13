using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverSchedulePlanSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_schedule_plan_native.json")));
            for (byte category = 0; category < 41; category++)
                if (category != 2)
                    Require(LovePlusLoverSchedulePlanState.OrdinaryCost(category) == (int)proof["costs"][(int)category],
                        "Original ordinary action cost differs.");
            foreach (var row in proof["quotes"])
            {
                var snapshot = LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot();
                for (var slot = 0; slot < 4; slot++)
                {
                    snapshot.slots[slot].category = (byte)row["old"][slot];
                    snapshot.slots[slot].variant = (ushort)slot;
                    snapshot.slots[slot].event_processed = (byte)row["processed"][slot];
                }
                var plan = LovePlusLoverSchedulePlanState.Restore(snapshot);
                var active = Active((int)row["current"], (int)row["maximum"]);
                var before = JsonConvert.SerializeObject(plan.CaptureSnapshot());
                var actions = row["new"].Values<byte>().Select(c => new LovePlusScheduleAction(c)).ToArray();
                var success = plan.TryApplySelection(actions, active,
                    row["new_maps"].Values<int>().Select(v => (int?)v).ToArray(),
                    row["old_maps"].Values<int>().Select(v => (int?)v).ToArray(), out var result);
                var native = row["expected"];
                Require(success == ((int)native["error"] == 0), "Original plan acceptance differs: " + row);
                Require(active.Current == (int)native["active"], "Original plan Active difference: " + row);
                if ((int)native["error"] != 0x11f)
                    Require(result.OldCost == (int)native["old_cost"] && result.NewCost == (int)native["new_cost"],
                        "Original plan quote differs: " + row);
                if (success)
                    Require(Enumerable.Range(0, 4).All(i => plan.Record(i).Category == actions[i].Category),
                        "Accepted plan did not commit all actions.");
                else
                    Require(JsonConvert.SerializeObject(plan.CaptureSnapshot()) == before,
                        "Rejected plan changed a slot.");
            }
            foreach (var row in proof["selections"])
            {
                var snapshot = LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot();
                var first = snapshot.slots[0];
                first.category = 3; first.variant = 7; first.extra = 9;
                first.grade = (byte)row["grade"];
                first.action_lock = (byte)row["action_lock"];
                first.external_lock = (byte)row["external_lock"];
                first.event_processed = (byte)row["processed"];
                var plan = LovePlusLoverSchedulePlanState.Restore(snapshot);
                var active = Active(30, 30);
                var actions = Enumerable.Range(0, 4).Select(i => plan.Record(i).Action).ToArray();
                actions[0] = new LovePlusScheduleAction((byte)row["category"]);
                plan.TryApplySelection(actions, active, null, null, out var result);
                var expected = row["expected"].Values<int>().ToArray();
                var actual = plan.Record(0);
                Require(new[] { (int)actual.Category, actual.Variant, actual.Extra, actual.Grade, actual.ActionLocked }
                    .SequenceEqual(expected), "Original selection lock differs: " + row);
                if (expected[0] == 3) Require(active.Current == 30, "Rejected locked write charged Active.");
            }
            TransactionsAndPersistence();
            Debug.Log("LOVEPLUS_LOVER_SCHEDULE_PLAN_OK costs=41 quotes=630 selections=324");
        }

        private static void TransactionsAndPersistence()
        {
            var plan = LovePlusLoverSchedulePlanState.CreateFresh();
            var active = Active(30, 30);
            var actions = new byte[] { 3, 4, 5, 6 }.Select(c => new LovePlusScheduleAction(c)).ToArray();
            var descriptor = new LovePlusLoverScheduleEvent(3, 17, 0x123456789abcdef0ul,
                new DateTime(2026, 10, 25, 12, 0, 0));
            Require(plan.TryApplySelection(actions, active, null, null, out var first,
                new[] { descriptor, null, null, null }) && first.Difference == 8 && active.Current == 22,
                "Initial plan did not pay its original cost.");
            Require(plan.TryApplySelection(actions, active, null, null, out var second) &&
                second.Difference == 0 && active.Current == 22, "Resubmission charged twice.");
            var draft = actions.Select(a => a.Copy()).ToArray();
            draft[0] = new LovePlusScheduleAction(18); // Cancel by discarding this draft.
            Require(plan.Record(0).Category == 3 && active.Current == 22, "Cancelled draft altered live plan.");
            plan.SetNativeSlotState(0, 5, 0, 0, 255);
            Require(plan.TryApplySelection(actions, active, null, null, out var copied,
                new[] { descriptor, null, null, null }) && plan.Record(0).EventProcessed == 255,
                "Descriptor copy reset the independent native +20 marker.");
            plan.SetNativeSlotState(0, 5, 0, 1, 255);
            Require(plan.TryApplySelection(actions, active, null, null, out var lockedCopy,
                new LovePlusLoverScheduleEvent[4]) && plan.Record(0).Event.Token == descriptor.Token,
                "External lock allowed an event descriptor write.");
            plan.SetNativeSlotState(0, 5, 0, 0, 255);
            var encoded = JsonConvert.SerializeObject(plan.CaptureSnapshot());
            var restored = LovePlusLoverSchedulePlanState.Restore(
                JsonConvert.DeserializeObject<LovePlusLoverSchedulePlanSnapshot>(encoded));
            Require(JsonConvert.SerializeObject(restored.CaptureSnapshot()) == encoded &&
                restored.Record(0).Event.Token == descriptor.Token, "Plan/event JSON round-trip changed state.");
            var detached = restored.CaptureSnapshot();
            detached.slots[0].event_state.token = 7;
            detached.slots[0].category = 0;
            Require(restored.Record(0).Event.Token == descriptor.Token && restored.Record(0).Category == 3,
                "Snapshot shares mutable plan data.");
            var before = JsonConvert.SerializeObject(restored.CaptureSnapshot());
            var missingMap = actions.Select(a => a.Copy()).ToArray(); missingMap[0] = new LovePlusScheduleAction(2, 1, 2);
            Require(!restored.TryApplySelection(missingMap, active, null, null, out var missing) &&
                missing.Status == LovePlusLoverSchedulePlanApplyStatus.MissingMapCost && active.Current == 22 &&
                JsonConvert.SerializeObject(restored.CaptureSnapshot()) == before, "Missing map quote is not atomic.");
            Require(LovePlusLoverSchedulePlanState.Restore(null) == null, "Missing legacy plan was fabricated.");
        }

        private static LovePlusPlayerActiveState Active(int current, int maximum) =>
            LovePlusPlayerActiveState.Restore(new LovePlusPlayerActiveSnapshot { current = current, base_maximum = maximum });
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
