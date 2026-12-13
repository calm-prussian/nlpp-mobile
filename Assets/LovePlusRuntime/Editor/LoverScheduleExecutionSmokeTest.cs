using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverScheduleExecutionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var directory = Path.Combine(Path.GetTempPath(), "lover-due-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(directory);
                var persistent = new LovePlusPersistentSession(store);
                persistent.StartNewGame();
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    persistent.Progression.Calendar.OriginalDate);
                persistent.StoryMode.CompleteFriendMode();
                var host = Host(persistent);
                var now = new DateTime(2026, 10, 25, 9, 0, 0);
                host.InitializeLoverHome(observedTime: now);
                var planning = new LovePlusLoverSchedulePlanningSession(persistent.Progression,
                    persistent.ScenarioState, host.LoverCurrentDay, (state, plan) =>
                    {
                        var rows = new IReadOnlyList<LovePlusLoverScheduleCandidate>[4];
                        for (var slot = 0; slot < 4; slot++)
                            rows[slot] = new[] { new LovePlusLoverScheduleCandidate((byte)(3 + slot)) };
                        return rows;
                    });
                Require(planning.TryCommit(null, null, out _), "Plan failed.");
                var baseline = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
                var planBaseline = JsonConvert.SerializeObject(host.LoverCurrentDay.CaptureSnapshot());
                try
                {
                    host.TryBeginDueLoverAction(now, (state, day, slot, time) =>
                    {
                        Require(day.Grade(slot) < 5 && day.Plan.Record(slot).EventProcessed == 1,
                            "Main picker did not see the original begin/grade mutations.");
                        state.WriteGlobal(43, 999);
                        throw new NotSupportedException("fixture missing owner");
                    }, out _, out _);
                    throw new Exception("Missing condition owner was swallowed.");
                }
                catch (NotSupportedException) { }
                Require(baseline == JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) &&
                    planBaseline == JsonConvert.SerializeObject(host.LoverCurrentDay.CaptureSnapshot()),
                    "Failed picker leaked grade, RNG, marker or script state.");
                Require(host.TryBeginDueLoverAction(now, (state, day, slot, time) =>
                    new LovePlusLoverScheduleEvent(3, 10, 0, time), out var selected, out var result) &&
                    selected == null && result != null && host.LoverCurrentDay.Grade(0) == result.Grade &&
                    LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState,
                        persistent.Revision, storyMode: persistent.StoryMode).story_mode.pending_lover_action_result == null,
                    "Empty-token ordinary action failed.");
                var settled = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
                Require(!host.TryBeginDueLoverAction(now, (state, day, slot, time) =>
                    throw new Exception("Repeated action queried again."), out _, out _) &&
                    settled == JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()), "Action repeated.");
                Require(host.TryBeginDueLoverAction(now.Date.AddHours(12), (state, day, slot, time) =>
                    new LovePlusLoverScheduleEvent(3, 10, 0x10005b000a000000, time), out selected, out result) &&
                    host.IsExecutingLoverAction, "Visible action did not acquire a script boundary.");
                var ready = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
                persistent.BeginLoverActionCheckpoint(); persistent.Save();
                persistent.BeginEvent("action-checkpoint-fixture");
                persistent.ScenarioState.WriteGlobal(43, 77);
                persistent.AbortEvent(); persistent.Save();
                var restored = new LovePlusPersistentSession(store);
                Require(restored.TryLoad() && Host(restored).IsExecutingLoverAction &&
                    ready == JsonConvert.SerializeObject(restored.ScenarioState.CaptureSnapshot()),
                    "Restart lost selected action/abilities or leaked partial script effects.");
                var estimate = store.Load(restored.SlotName).story_mode.pending_lover_action_result;
                Require(estimate != null && estimate.grade == result.Grade && estimate.action_id == "original-04" &&
                    estimate.ability_deltas.SequenceEqual(result.AbilityDeltas) &&
                    estimate.resulting_abilities.SequenceEqual(result.ResultingAbilities),
                    "RTM restart lost or changed the already-applied Estimate result.");
                Require(persistent.RollbackScheduledEventCheckpoint(), "Action checkpoint failed to restore.");
                persistent.BeginLoverActionCheckpoint();
                persistent.BeginEvent("action-checkpoint-fixture"); persistent.CompleteEvent();
                Host(persistent).CompleteScheduledEvent(); persistent.CommitScheduledEventCheckpoint(); persistent.Save();
                Require(store.Load(persistent.SlotName).story_mode.pending_lover_action_result == null,
                    "RTM left a retired Estimate in the Home save.");
                Require(persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                    !Host(persistent).TryBeginDueLoverAction(now.Date.AddHours(12), (state, day, slot, time) =>
                        throw new Exception("Completed action rerolled."), out _, out _), "Completed action replayed.");
                host = Host(persistent);
                var beforeRollover = JsonConvert.SerializeObject(host.LoverCurrentDay.CaptureSnapshot());
                try
                {
                    host.ObserveLoverClock(now.AddDays(1));
                    throw new Exception("Unprocessed afternoon actions were discarded by rollover.");
                }
                catch (NotSupportedException) { }
                Require(beforeRollover == JsonConvert.SerializeObject(host.LoverCurrentDay.CaptureSnapshot()),
                    "Rejected rollover mutated the day.");
                foreach (var hour in new[] { 15, 18 })
                    Require(host.TryBeginDueLoverAction(now.Date.AddHours(hour), (state, day, slot, time) =>
                        new LovePlusLoverScheduleEvent(3, 10, 0, time), out _, out _), "Afternoon did not settle.");
                var previous = host.LoverCurrentDay.CaptureSnapshot();
                host.ObserveLoverClock(now.AddDays(1));
                var next = host.LoverCurrentDay.CaptureSnapshot();
                Require(host.LoverCurrentDay.Date == now.AddDays(1).Date && host.LoverCurrentDay.IsEmpty &&
                    JsonConvert.SerializeObject(next.previous_categories) == JsonConvert.SerializeObject(previous.categories) &&
                    JsonConvert.SerializeObject(next.previous_grades) == JsonConvert.SerializeObject(previous.grades),
                    "Settled ordinary plan failed to become the original previous-day results.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
            Debug.Log("LOVEPLUS_LOVER_SCHEDULE_EXECUTION_OK failed-picker atomicity/empty-token/selected-restart/commit/no-repeat/settled-rollover");
        }

        private static LovePlusStoryModeSession Host(LovePlusPersistentSession persistent) =>
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
        private static void Require(bool condition, string detail)
        { if (!condition) throw new InvalidOperationException(detail); }
    }
}
