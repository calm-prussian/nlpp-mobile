using System;
using System.IO;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverAttendanceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_LOVER_ATTENDANCE_OK:168 original constructor/4cf018 rows; Home+1/+2, save/reload, selector7/8 and legacy availability.");
        }
        public static void RunAll(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_attendance_native.json")));
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state);
                stats.InitializeNewSave(); state.WriteNativeValue(LovePlusLoverStatisticsState.AttendanceKnownKey, 63);
                state.WriteNativeValue(LovePlusLoverStatisticsState.ConsecutiveDaysKey, (uint)row["old"]);
                state.WriteNativeValue(LovePlusLoverStatisticsState.AbsentDaysKey, 17);
                state.WriteNativeValue(LovePlusLoverStatisticsState.MaximumAbsentDaysKey, 7);
                state.WriteNativeValue(LovePlusLoverStatisticsState.MaximumConsecutiveDaysKey, 9);
                state.WriteNativeValue(LovePlusLoverStatisticsState.ClockChangeCooldownKey, 30);
                state.WriteNativeValue(LovePlusLoverStatisticsState.ApplicationAbsentDaysKey, 99);
                stats.AdvanceRtcAttendance((int)row["days"], (int)row["adjusted"] != 0);
                var expected = row["result"];
                Need(stats.TryRead(7, 0, out var absent) && absent == (uint)expected["absent"] &&
                    stats.TryRead(8, 0, out var consecutive) && consecutive == (uint)expected["consecutive"], "Original selector7/8 differs: " + row);
                var names = new[] { "max_absent", "max_consecutive", "cooldown", "application_absent" };
                for (uint i = 0; i < names.Length; i++)
                    Need(state.ReadNativeValue(LovePlusLoverStatisticsState.MaximumAbsentDaysKey + i) == (uint)expected[names[i]],
                        "Original attendance " + names[i] + " differs: " + row);
            }
            var legacy = new LovePlusLoverStatisticsState(new ScenarioGameState());
            Need(!legacy.TryRead(7, 0, out _) && !legacy.TryRead(8, 0, out _), "Missing history became zero.");
            legacy.AdvanceRtcAttendance(1);
            Need(legacy.TryRead(7, 0, out var zero) && zero == 0 && !legacy.TryRead(8, 0, out _), "One observed day invented the previous streak.");
            legacy.AdvanceRtcAttendance(2);
            Need(legacy.TryRead(7, 0, out var two) && two == 2 && legacy.TryRead(8, 0, out zero) && zero == 0,
                "Exact original overwrite failed to establish legacy counters.");
            var directory = Path.Combine(Path.GetTempPath(), "lover-attendance-" + Guid.NewGuid().ToString("N"));
            try
            {
                var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                    "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
                var now = new DateTime(2026, 10, 25, 18, 0, 0);
                var store = new LovePlusJsonSaveStore(directory);
                var persistent = new LovePlusPersistentSession(store, localNowProvider: () => now); persistent.StartNewGame();
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2025, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
                persistent.StoryMode.CompleteFriendMode(); var host = Host(persistent, database);
                host.InitializeLoverHome(observedTime: now);
                var stats = new LovePlusLoverStatisticsState(persistent.ScenarioState);
                Need(stats.TryRead(7, 0, out zero) && zero == 0 && stats.TryRead(8, 0, out zero) && zero == 0,
                    "Original constructor defaults unavailable.");
                host.ObserveLoverClock(now.AddDays(1));
                Need(stats.TryRead(7, 0, out zero) && zero == 0 && stats.TryRead(8, 0, out var one) && one == 1,
                    "One-day natural RTC did not update attendance.");
                persistent.Save(); Need(persistent.TryLoad(), "Attendance save did not load."); host = Host(persistent, database);
                stats = new LovePlusLoverStatisticsState(persistent.ScenarioState);
                host.ObserveLoverClock(now.AddDays(1));
                Need(stats.TryRead(8, 0, out one) && one == 1, "Reload repeated the streak increment.");
                host.ObserveLoverClock(now.AddDays(3));
                Need(stats.TryRead(7, 0, out two) && two == 2 && stats.TryRead(8, 0, out zero) && zero == 0,
                    "Two-day natural RTC did not reset streak and record absence.");
                Need(persistent.ScenarioState.ReadNativeValue(LovePlusLoverStatisticsState.MaximumAbsentDaysKey) == 2 &&
                    persistent.ScenarioState.ReadNativeValue(LovePlusLoverStatisticsState.MaximumConsecutiveDaysKey) == 1,
                    "Natural RTC maximum records disagree.");
                persistent.Save(); Need(persistent.TryLoad(), "Second attendance save did not load.");
                Need(new LovePlusLoverStatisticsState(persistent.ScenarioState).TryRead(7, 0, out two) && two == 2,
                    "Saved selector7 owner was lost.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
        private static LovePlusStoryModeSession Host(LovePlusPersistentSession session, LovePlusFriendConditionDatabase database) =>
            new LovePlusStoryModeSession(session.Progression, session.ScenarioState, session.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
        private static void Need(bool result, string label) { if (!result) throw new InvalidOperationException(label); }
    }
}
