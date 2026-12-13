using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverOfflineScheduleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var directory = Path.Combine(Path.GetTempPath(), "lover-offline-" + Guid.NewGuid().ToString("N"));
            try
            {
                var now = new DateTime(2026, 10, 25, 9, 0, 0);
                var persistent = Create(directory, now);
                var host = Host(persistent);
                var baseline = Snapshot(persistent);
                var calls = 0;
                try
                {
                    host.ObserveLoverClock(now.AddDays(1), (progression, state, day, slot, time, recent) =>
                    {
                        calls++;
                        state.WriteGlobal(43, 999);
                        if (slot == 1) throw new NotSupportedException("fixture second-slot failure");
                        return new LovePlusLoverScheduleEvent(3, 10, 100, time);
                    });
                    throw new Exception("Offline picker failure was swallowed.");
                }
                catch (NotSupportedException) { }
                Require(calls == 2 && baseline == Snapshot(persistent), "Failed offline settlement leaked clock, Diary, RNG or abilities.");
                var initialAbilities = new LovePlusPlayerAbilityState(persistent.ScenarioState);
                var before = Enumerable.Range(0, 4).Select(initialAbilities.Get).ToArray();
                var subtypes = new byte[] { 10, 48, 32, 10 };
                var hours = new[] { 9, 13, 16, 19 };
                var priorFeeling = persistent.Progression.LoverMode.Feeling.Value;
                var feelingInput = new LovePlusLoverFeelingTickInput(0, 0, 0,
                    (now.AddDays(1).Date - new DateTime(2000, 1, 1)).Days, false, 0, 0, (flag, hour) => false);
                for (var unit = 3; unit <= 6; unit++)
                    priorFeeling = LovePlusLoverFeelingTick.Evaluate(priorFeeling,
                        (uint)persistent.Progression.LoverMode.Friendship.Value, 0, unit, feelingInput);
                calls = 0;
                host.ObserveLoverClock(now.AddDays(1), (progression, state, day, slot, time, recent) =>
                {
                    Require(!ReferenceEquals(progression, persistent.Progression), "Offline query used the live progression.");
                    Require(progression.LoverMode.Feeling == priorFeeling, "Offline picker ran before old-day feeling ticks.");
                    new LovePlusLoverStatisticsState(state).TryReadClockFeelingOwners(out var a4, out _, out _, out var contact, out _);
                    Require(a4 == 1 && contact == 1, "Offline picker ran before daily counters.");
                    Require(time == now.Date.AddHours(hours[slot]) && day.Grade(slot) < 5, "Offline query time/grade differs.");
                    Require(recent.Count == (slot == 0 ? 0 : 1), "Excluded Diary groups polluted duplicate filtering.");
                    calls++;
                    return new LovePlusLoverScheduleEvent(3, subtypes[slot], (ulong)(100 + slot), time);
                });
                Require(calls == 4 && host.LoverCurrentDay.IsEmpty && host.LoverCurrentDay.ElapsedDays == 1,
                    "Offline settlement failed to reset the plan.");
                var diary = persistent.StoryMode.LoverDiary.GetOrCreate(now);
                var saved = diary.CaptureSnapshot();
                Require(saved.events.Length == 2 && saved.events[0].token == 100 && saved.events[1].token == 103,
                    "Offline Diary did not exclude groups9/10.");
                Require(saved.events[0].context.abilities.SequenceEqual(before), "Diary captured post-action abilities.");
                for (var slot = 0; slot < 4; slot++)
                    Require(saved.slots[slot].category == 3 + slot && saved.slots[slot].grade < 5,
                        "An excluded event lost its ordinary action result.");
                persistent.Save();
                var restored = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory));
                Require(restored.TryLoad() &&
                    JsonConvert.SerializeObject(restored.StoryMode.LoverDiary.CaptureSnapshot()) ==
                    JsonConvert.SerializeObject(persistent.StoryMode.LoverDiary.CaptureSnapshot()), "Diary archive failed full save roundtrip.");
                baseline = Snapshot(restored);
                Host(restored).ObserveLoverClock(now.AddDays(1), (progression, state, day, slot, time, recent) =>
                    throw new Exception("Repeated offline settlement queried again."));
                Require(baseline == Snapshot(restored), "Repeated RTC boundary changed the save.");

                // A same-day missed action is archived; only the current slot
                // may enter the original visible VM. The native time is08:00.
                persistent = Create(Path.Combine(directory, "past"), now);
                host = Host(persistent);
                Require(host.TryBeginDueLoverAction(now.Date.AddHours(18), (state, day, slot, time) =>
                {
                    Require(slot == 0 && time == now.Date.AddHours(8), "Past action did not use native slot start.");
                    return new LovePlusLoverScheduleEvent(3, 10, 42, time);
                }, out var selected, out _) && selected == null && !host.IsExecutingLoverAction &&
                    persistent.StoryMode.LoverDiary.GetOrCreate(now).EventCount == 1,
                    "Past action entered a visible VM or lost its Diary record.");
                Debug.Log("LOVEPLUS_LOVER_OFFLINE_SCHEDULE_OK atomic-failure/order/4-slots/groups9-10/context/roundtrip/no-repeat/past-slot");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
        private static LovePlusPersistentSession Create(string directory, DateTime now)
        {
            var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory));
            persistent.StartNewGame();
            persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            persistent.Progression.FriendMode.Complete(0);
            persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                persistent.Progression.Calendar.OriginalDate);
            persistent.StoryMode.CompleteFriendMode();
            var host = Host(persistent);
            host.InitializeLoverHome(observedTime: now);
            var planner = new LovePlusLoverSchedulePlanningSession(persistent.Progression, persistent.ScenarioState,
                host.LoverCurrentDay, (state, plan) =>
                {
                    var rows = new IReadOnlyList<LovePlusLoverScheduleCandidate>[4];
                    for (var slot = 0; slot < 4; slot++) rows[slot] = new[] { new LovePlusLoverScheduleCandidate((byte)(3 + slot)) };
                    return rows;
                });
            Require(planner.TryCommit(null, null, out _), "Fixture plan failed.");
            return persistent;
        }
        private static string Snapshot(LovePlusPersistentSession persistent) => JsonConvert.SerializeObject(
            LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode));
        private static LovePlusStoryModeSession Host(LovePlusPersistentSession persistent) => new LovePlusStoryModeSession(
            persistent.Progression, persistent.ScenarioState, persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
