using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverEconomyRecoverySmokeTest
    {
        private static int checks;
        private static void Need(bool ok, string message)
        { checks++; if (!ok) throw new InvalidOperationException(message); }

        public static void RunFromCommandLine() => RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));

#if UNITY_EDITOR
        public static void RunRegressionFromCommandLine()
        {
            RunFromCommandLine();
            LoverClockEffectiveDaysSmokeTest.RunFromCommandLine();
            LoverClockCrossDaySmokeTest.RunFromCommandLine();
            LoverClockRollbackSmokeTest.RunFromCommandLine();
            LoverClockSynchronizationTransactionSmokeTest.RunFromCommandLine();
            LoverOfflineScheduleSmokeTest.RunFromCommandLine();
            LoverSchedulePlanSmokeTest.RunFromCommandLine();
            LoverShopSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_ECONOMY_REGRESSION_OK");
        }
#endif

        public static void RunAll(string root, bool includeResourceSynchronization = true)
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_economy_recovery_native.json")));
            foreach (var row in proof["recovery"])
            {
                var active = LovePlusPlayerActiveState.Restore(new LovePlusPlayerActiveSnapshot
                { current = (int)row["current"], base_maximum = 30, relationship_bonus = (int)row["bonus"],
                    daily_bonus = (int)row["daily"], daily_flags = (uint)row["flags"] });
                active.RecoverRealtime((DateTime)row["previous"], (DateTime)row["now"], (uint?)row["friendship"], (int?)row["level"]);
                Need(active.Current == (int)row["after"] && active.RelationshipBonus == (int)row["bonus_after"] &&
                    active.DailyFlags == (uint)row["flags_after"], "Active differs from3df8e0/3df654: " + row);
            }
            foreach (var row in proof["work"])
            {
                var wallet = LovePlusLoverWallet.CreateNew(); wallet.work_count_2c = (byte)row["current"];
                foreach (var call in row["calls"])
                {
                    var slot = (int)call[0];
                    wallet.RecordWork(slot < 4 ? (byte)row["categories"][slot] : (byte)0, (int)call[1] != 0);
                }
                Need(wallet.work_count_2c == (byte)row["after"] && wallet.work_previous_2d == (byte)row["previous_after"],
                    "Work counter differs from complete4d0a9c: " + row);
            }
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var folder = Path.Combine(Path.GetTempPath(), "lover-economy-" + Guid.NewGuid().ToString("N"));
            try
            {
                VerifyRecovery(Path.Combine(folder, "recovery"), database);
                VerifyWork(Path.Combine(folder, "work"), database);
                VerifyFailure(Path.Combine(folder, "failure"), database);
                VerifySynchronization(Path.Combine(folder, "sync"), database, includeResourceSynchronization);
                if (includeResourceSynchronization) VerifyIdleHomePoll(Path.Combine(folder, "idle"), database);
            }
            finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            Console.WriteLine("LOVEPLUS_ECONOMY_RECOVERY_OK checks=" + checks + " ARM recovery=414 RTC work=224; formal Home/Due/save/reload/rollback");
        }

        private static LovePlusStoryModeSession Host(LovePlusPersistentSession persistent, LovePlusFriendConditionDatabase database) =>
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));

        private static LovePlusPersistentSession Create(string path, DateTime now, LovePlusFriendConditionDatabase database)
        {
            var store = new LovePlusJsonSaveStore(path);
            var p = new LovePlusPersistentSession(store, localNowProvider: () => now);
            p.StartNewGame(); p.StoryMode.BeginOpening(); p.StoryMode.CompleteOpening();
            p.Progression.FriendMode.Complete(0);
            p.Progression.LoverMode.CompleteConfession(0, p.Progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2026, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
            p.StoryMode.CompleteFriendMode(); Host(p, database).InitializeLoverHome(observedTime: now);
            var save = p.Save(); save.progression.profile_confession_date = new DateTime(2026, 1, 1).ToString("O");
            store.Save(p.SlotName, save); Need(p.TryLoad(), "Fixture did not reload.");
            return p;
        }

        private static string Snapshot(LovePlusPersistentSession p) => JsonConvert.SerializeObject(
            LovePlusSaveCodec.Capture(p.Progression, p.ScenarioState, 1, DateTimeOffset.UnixEpoch, p.StoryMode));

        private static void Load(LovePlusPersistentSession p, string path, LovePlusSaveDocument save)
        {
            new LovePlusJsonSaveStore(path).Save(p.SlotName, save);
            Need(p.TryLoad(), "Test state did not reload.");
        }

        private static void VerifyRecovery(string path, LovePlusFriendConditionDatabase database)
        {
            var start = new DateTime(2026, 11, 11, 8, 0, 0);
            var p = Create(path, start, database);
            p.Progression.PlayerActive.Add(10 - p.Progression.PlayerActive.Current);
            Host(p, database).ObserveLoverClock(start.AddMinutes(29));
            Need(p.Progression.PlayerActive.Current == 10, "Recovered before the boundary.");
            Host(p, database).ObserveLoverClock(start.AddMinutes(30));
            Need(p.Progression.PlayerActive.Current == 11, "First due tick missing.");
            Host(p, database).ObserveLoverClock(start.AddMinutes(31));
            Need(p.Progression.PlayerActive.Current == 11, "Minute polling repeated a tick.");
            Host(p, database).ObserveLoverClock(start.AddMinutes(90));
            Need(p.Progression.PlayerActive.Current == 13, "Offline half-hour catch-up missing.");
            p.Save(); Need(p.TryLoad(), "Recovery save did not reload.");
            var before = Snapshot(p); Host(p, database).ObserveLoverClock(start.AddMinutes(90));
            Need(before == Snapshot(p), "Reload repeated recovery.");
            var save = p.Save(); save.progression.lover_mode.friendship = 100;
            Load(p, path, save); Host(p, database).ObserveLoverClock(start.AddMinutes(90));
            Need(p.Progression.PlayerActive.Maximum == 38 && p.Progression.PlayerActive.Current == 13,
                "Same-clock relationship increase did not refresh capacity independently of ticks.");
            save = p.Save(); save.progression.lover_mode.friendship = 0; save.progression.player_active.current = 38;
            Load(p, path, save); Host(p, database).ObserveLoverClock(start.AddMinutes(90));
            Need(p.Progression.PlayerActive.Maximum == 34 && p.Progression.PlayerActive.Current == 34,
                "Relationship decrease did not clamp current points.");
            save = p.Save(); save.progression.player_active = null; Load(p, path, save);
            Host(p, database).ObserveLoverClock(start.AddMinutes(91));
            Need(p.Progression.PlayerActive == null, "Legacy absence fabricated Active.");
        }

        private static void SeedPlan(LovePlusPersistentSession p, string path, byte[] categories, byte processed = 0)
        {
            var save = p.Save();
            for (var slot = 0; slot < 4; ++slot)
            {
                save.story_mode.lover_current_day.categories[slot] = categories[slot];
                var row = save.story_mode.lover_current_day.plan.slots[slot];
                row.category = categories[slot]; row.event_processed = processed;
            }
            Load(p, path, save);
        }

        private static void VerifyWork(string path, LovePlusFriendConditionDatabase database)
        {
            var start = new DateTime(2026, 11, 11, 8, 0, 0);
            var p = Create(path, start, database);
            SeedPlan(p, path, new byte[] { 12, 0, 0, 0 });
            var host = Host(p, database);
            Need(host.TryBeginDueLoverAction(start, (state, day, slot, time) => new LovePlusLoverScheduleEvent(3, 0, 0, time),
                out _, out _), "Real work action did not begin.");
            Need(p.Progression.LoverMode.Wallet.work_count_2c == 1 && p.Progression.LoverMode.Wallet.balance == 50,
                "RTM work must count once without paying immediately.");
            Need(!host.TryBeginDueLoverAction(start, (state, day, slot, time) => null, out _, out _), "Repeated work action began.");
            p.Save(); Need(p.TryLoad(), "Work result did not reload.");
            Need(p.Progression.LoverMode.Wallet.work_count_2c == 1, "Work count lost after reload.");
            foreach (var hour in new[] { 0, 8, 15, 21 })
            {
                var sub = Path.Combine(path, "catchup" + hour);
                p = Create(sub, start.Date.AddHours(hour), database);
                SeedPlan(p, sub, new byte[] { 12, 13, 16, 17 });
                Host(p, database).ObserveLoverClock(start.Date.AddDays(1).AddHours(9),
                    (progression, state, day, slot, time, recent) => new LovePlusLoverScheduleEvent(3, 0, 0, time));
                var expected = hour < 8 ? 20 : hour < 12 ? 15 : hour < 18 ? 5 : 0;
                Need(p.Progression.LoverMode.Wallet.work_count_2c == expected && p.Progression.LoverMode.Wallet.balance == 50,
                    "Old-day work catch-up used the wrong units or added offline +1.");
                p.Save(); Need(p.TryLoad(), "Catch-up did not reload.");
                Host(p, database).ObserveLoverClock(start.Date.AddDays(1).AddHours(9));
                Need(p.Progression.LoverMode.Wallet.work_count_2c == expected, "Reload recounted old-day work.");
                var paid = p.Progression.LoverMode.Wallet.ReceiveMonthlyAllowance(new LovePlusPlayerEventCounterState(p.ScenarioState));
                Need(paid == 50 + expected && p.Progression.LoverMode.Wallet.work_count_2c == 0,
                    "Monthly allowance did not consume actual work count.");
            }
        }

        private static void VerifyFailure(string path, LovePlusFriendConditionDatabase database)
        {
            var start = new DateTime(2026, 11, 11, 8, 0, 0);
            var p = Create(path, start, database); SeedPlan(p, path, new byte[] { 12, 13, 0, 0 });
            var before = Snapshot(p);
            try
            {
                Host(p, database).ObserveLoverClock(start.AddDays(1), (progression, state, day, slot, time, recent) =>
                    throw new InvalidOperationException("Injected late offline picker failure."));
                throw new Exception("Failed picker was accepted.");
            }
            catch (InvalidOperationException) { checks++; }
            Need(before == Snapshot(p), "Late clock failure leaked work/AP/clock/RNG.");
            try
            {
                Host(p, database).TryBeginDueLoverAction(start, (state, day, slot, time) =>
                    throw new InvalidOperationException("Injected live picker failure."), out _, out _);
                throw new Exception("Failed live picker was accepted.");
            }
            catch (InvalidOperationException) { checks++; }
            Need(before == Snapshot(p), "Live action failure leaked work/abilities/marker.");
        }

        private static void VerifySynchronization(string path, LovePlusFriendConditionDatabase database, bool includeResources)
        {
            var start = new DateTime(2026, 11, 11, 8, 0, 0);
            var p = Create(path, start, database); SeedPlan(p, path, new byte[] { 12, 13, 16, 17 });
            p.Progression.PlayerActive.Add(10 - p.Progression.PlayerActive.Current);
            var fashion = new LovePlusLoverHomeFashionState(0);
            Need(Host(p, database).SynchronizeLoverClock(start.AddMinutes(30), fashion), "Same-day sync did not run.");
            Need(p.Progression.PlayerActive.Current == 11 && p.Progression.LoverMode.Wallet.work_count_2c == 0,
                "Same-day sync recovered AP incorrectly or counted cross-day work.");
            // Cross-day explicit synchronization rebuilds clothing through
            // actual Unity resources; exercised by RunFromCommandLine in Editor.
            if (!includeResources) return;
            Need(Host(p, database).SynchronizeLoverClock(start.AddDays(1), fashion), "Forward sync did not run.");
            Need(p.Progression.LoverMode.Wallet.work_count_2c == 15, "Explicit clock prelude omitted old-day work.");
        }

        private static void VerifyIdleHomePoll(string path, LovePlusFriendConditionDatabase database)
        {
            var start = new DateTime(2026, 11, 11, 8, 0, 0);
            var now = start.AddMinutes(30);
            var p = Create(path, start, database); p.Progression.PlayerActive.Add(10 - p.Progression.PlayerActive.Current);
            var root = new GameObject("Economy clock poll fixture"); root.SetActive(false);
            try
            {
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, flags).SetValue(host, value);
                object Get(string name) => typeof(LovePlusDemoBootstrap).GetField(name, flags).GetValue(host);
                void Poll() => typeof(LovePlusDemoBootstrap).GetMethod("PollLoverHomeEconomyClock", flags).Invoke(host, null);
                var textType = Type.GetType("UnityEngine.UI.Text, UnityEngine.UI", true);
                Component Text(string name)
                {
                    var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(root.transform);
                    return go.AddComponent(textType);
                }
                var activeText = Text("Active");
                Set("persistentSession", p); Set("storyModeSession", Host(p, database));
                Set("loverEditorClock", (Func<DateTime>)(() => now));
                Set("loverHomeNativeActionsAvailable", true); Set("loverHomeActive", activeText);
                Set("loverHomeStatus", Text("Status"));
                Set("eventGalleryReplay", true); // Keep unrelated gallery files outside this fixture.
                Poll();
                Need(p.Progression.PlayerActive.Current == 11 && (bool)Get("loverHomeNativeActionsAvailable"),
                    "Actual idle Home poll did not recover and save.");
                Need(((string)textType.GetProperty("text").GetValue(activeText)).Contains("11"), "Home HUD retained old AP.");
                Poll(); Need(p.Progression.PlayerActive.Current == 11, "Repeated UI poll recovered twice.");
                Set("applicationPaused", true); now = start.AddHours(1); Poll();
                Need(p.Progression.PlayerActive.Current == 11 && p.StoryMode.LoverCurrentDay.ObservedAt == start.AddMinutes(30),
                    "Paused UI consumed the clock.");
                Set("applicationPaused", false); LovePlusFriendTimeFlags.SetClockFrozen(p.ScenarioState, true); Poll();
                Need(p.Progression.PlayerActive.Current == 11 && p.StoryMode.LoverCurrentDay.ObservedAt == start.AddMinutes(30),
                    "Frozen Home clock consumed recovery.");
                LovePlusFriendTimeFlags.SetClockFrozen(p.ScenarioState, false); Poll();
                Need(p.Progression.PlayerActive.Current == 12, "Resume failed to catch up.");
                var primary = Path.Combine(path, p.SlotName + ".json"); var disk = File.ReadAllBytes(primary);
                var blocked = Path.Combine(path, p.SlotName + ".tmp"); Directory.CreateDirectory(blocked);
                now = start.AddMinutes(90); Poll();
                Need(!(bool)Get("loverHomeNativeActionsAvailable") && p.Progression.PlayerActive.Current == 13 &&
                    disk.SequenceEqual(File.ReadAllBytes(primary)), "Failed idle save changed disk or lost RAM result.");
                Poll(); Need(p.Progression.PlayerActive.Current == 13, "Failed-save guard repeated recovery.");
                Directory.Delete(blocked); p.Save(); Need(p.TryLoad(), "Idle recovery retry did not reload.");
                Host(p, database).ObserveLoverClock(now);
                Need(p.Progression.PlayerActive.Current == 13, "Saved idle recovery repeated on load.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
