#if UNITY_EDITOR
using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using LovePlus.Demo;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelClockOwnersSmokeTest
    {
        public static int Verify(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_travel_clock_owners_native.json")));
            var count = 0;
            foreach (var row in proof["rows"])
            {
                var before = DateTime.Parse((string)row["previous"]);
                var target = DateTime.Parse((string)row["target"]);
                var state = new ScenarioGameState();
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                var progression = new LovePlusProgressionState();
                var day = LovePlusLoverDayState.CreateFreshClock(before);
                LovePlusLoverTravelClock.Observe(state, progression, day, target);
                var restored = LovePlusLoverDayState.Restore(day.CaptureSnapshot());
                Need(restored.ObservedAt == before && restored.Date == before.Date && restored.CalendarObservedAt == target,
                    "Original494dc8 changed the independent494e80 observation during travel/save.");
                var again = LovePlusLoverTravelClock.Observe(state, progression, restored, target);
                Need(again == 0, "Repeated TripHome observation used the stale RTM date.");
                count++;
            }
            var legacy = LovePlusLoverDayState.CreateFreshClock(new DateTime(2026, 10, 25, 18, 0, 0)).CaptureSnapshot();
            legacy.calendar_observed_at = null;
            var migrated = LovePlusLoverDayState.Restore(legacy);
            Need(migrated.CalendarObservedAt == migrated.ObservedAt, "Normal legacy RTM clock failed lossless migration.");
            legacy.calendar_observed_at = "invalid";
            try { LovePlusLoverDayState.Restore(legacy); throw new Exception("Malformed calendar clock accepted."); }
            catch (FormatException) { }
            VerifyReturnToRtm(root);
            return count + 3;
        }
        private static void VerifyReturnToRtm(string root)
        {
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json")));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var before = new DateTime(2026, 10, 25, 18, 0, 0); var target = before.AddDays(1);
            var directory = Path.Combine(Path.GetTempPath(), "lover-trip-clock-" + Guid.NewGuid().ToString("N"));
            try
            {
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), localNowProvider: () => before);
                persistent.StartNewGame(); persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2026, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
                persistent.StoryMode.CompleteFriendMode();
                var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
                Func<LovePlusStoryModeSession> host = () => new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                    persistent.StoryMode, LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                host().InitializeLoverHome(observedTime: before);
                var diary = JsonConvert.SerializeObject(persistent.StoryMode.LoverDiary.CaptureCurrentSnapshot());
                LovePlusLoverTravelClock.Observe(persistent.ScenarioState, persistent.Progression, persistent.StoryMode.LoverCurrentDay, target);
                persistent.Save(); Need(persistent.TryLoad(), "Travel advanced-calendar save failed.");
                Need(JsonConvert.SerializeObject(persistent.StoryMode.LoverDiary.CaptureCurrentSnapshot()) == diary,
                    "Travel save rewrote Current Diary before RTM startup.");
                host().ObserveLoverClock(target, homeFashion: new LovePlusLoverHomeFashionState(0));
                Need(persistent.StoryMode.LoverCurrentDay.ObservedAt == target &&
                    persistent.StoryMode.LoverCurrentDay.CalendarObservedAt == target &&
                    persistent.StoryMode.LoverDiary.Current.Date == target.Date,
                    "RTM startup skipped its real daily settlement after travel.");
                persistent.Save(); Need(persistent.TryLoad(), "Settled RTM return did not reload.");
                var baseline = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(persistent.Progression,
                    persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode));
                host().ObserveLoverClock(target);
                Need(baseline == LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(persistent.Progression,
                    persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch, persistent.StoryMode)),
                    "Repeated RTM observation settled the travel day twice.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
        private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        public static void RunFromCommandLine() => Debug.Log("TRAVEL_CLOCK_OWNERS_SMOKE_PASS checks=" + Verify(Directory.GetCurrentDirectory()));
    }
}
#endif
