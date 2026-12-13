using System;
using System.IO;
using System.Globalization;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverLoginClockSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_LOGIN_CLOCK_OK:324 original49a430 cases,05:00 boundary, rollback baseline, saturation and Home/save/reload.");
        }
        public static void RunAll(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_login_native.json")));
            var epoch = new DateTime(2000, 1, 1);
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState(); var statistics = new LovePlusLoverStatisticsState(state); statistics.InitializeNewSave();
                var old = row["old"].ToObject<DateTime>();
                var now = row["now"].ToObject<DateTime>();
                var raw = (ulong)((old.Ticks - epoch.Ticks) / TimeSpan.TicksPerMillisecond);
                state.WriteNativeValue(LovePlusLoverStatisticsState.LoginCountKey, (uint)row["count"]);
                state.WriteNativeValue(LovePlusLoverStatisticsState.LoginClockLowKey, (uint)raw);
                state.WriteNativeValue(LovePlusLoverStatisticsState.LoginClockHighKey, (uint)(raw >> 32));
                Need(statistics.TryObserveLogin(now, out var incremented) && incremented == ((int)row["incremented"] != 0), "Original login return differs.");
                Need(statistics.TryReadLogin(out var count, out var observed) && count == (uint)row["count_after"] &&
                    (observed.Ticks - epoch.Ticks) / TimeSpan.TicksPerMillisecond == (long)row["clock_after"], "Original login owner differs count=" + count + " observed=" + observed.ToString("O") + " now=" + now.ToString("O") + ": " + row);
            }
            var unknown = new LovePlusLoverStatisticsState(new ScenarioGameState());
            Need(!unknown.TryObserveLogin(new DateTime(2026, 10, 25), out _) && !unknown.TryReadLogin(out _, out _), "Unknown login history was fabricated.");
            var directory = Path.Combine(Path.GetTempPath(), "lover-login-" + Guid.NewGuid().ToString("N"));
            try
            {
                var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                    "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
                var now = new DateTime(2026, 10, 25, 4, 0, 0);
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), localNowProvider: () => now);
                persistent.StartNewGame(); persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0); persistent.Progression.LoverMode.CompleteConfession(0,
                    persistent.Progression.Relationship(0), new LovePlusOriginalCalendarDate(2025, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
                persistent.StoryMode.CompleteFriendMode(); var host = Host(persistent, database); host.InitializeLoverHome(observedTime: now);
                var stats = new LovePlusLoverStatisticsState(persistent.ScenarioState);
                Need(stats.TryReadLogin(out var count, out _) && count == 1, "Initial Home did not observe original login owner.");
                host.ObserveLoverClock(now.AddHours(1)); Need(stats.TryReadLogin(out count, out _) && count == 2, "05:00 login boundary was not observed.");
                host.ObserveLoverClock(now); Need(stats.TryReadLogin(out count, out var observed) && count == 2 && observed == now, "Backward login changed count or retained the wrong baseline.");
                persistent.Save(); Need(persistent.TryLoad(), "Login save did not load."); host = Host(persistent, database);
                host.ObserveLoverClock(now); stats = new LovePlusLoverStatisticsState(persistent.ScenarioState);
                Need(stats.TryReadLogin(out count, out observed) && count == 2 && observed == now, "Reload repeated login.");
                host.ObserveLoverClock(now.AddHours(1)); Need(stats.TryReadLogin(out count, out _) && count == 3, "Re-entering a forward operational day did not follow49a430.");
                host.ObserveLoverClock(now.AddDays(10).AddHours(1)); Need(stats.TryReadLogin(out count, out _) && count == 4, "Long absence incremented login by days rather than one observation.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
        private static LovePlusStoryModeSession Host(LovePlusPersistentSession session, LovePlusFriendConditionDatabase database) =>
            new LovePlusStoryModeSession(session.Progression, session.ScenarioState, session.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
        private static void Need(bool result, string label) { if (!result) throw new InvalidOperationException(label); }
    }
}
