using System;
using System.IO;
using System.Reflection;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusMorningScheduleSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunSuiteFromCommandLine()
        {
            RunFromCommandLine();
            LovePlusEarlyGameAbilitySmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.StoryModeSchedulerSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.FriendModeHomeLifecycleSmokeTest.RunFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            var root = new GameObject("Friend morning schedule regression");
            root.SetActive(false);
            var path = Path.Combine(Path.GetTempPath(), "loveplus-morning-" + Guid.NewGuid().ToString("N"));
            try
            {
                var bootstrap = root.AddComponent<LovePlusDemoBootstrap>();
                var saved = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path),
                    localNowProvider: () => new DateTime(2026, 10, 21));
                typeof(LovePlusDemoBootstrap).GetField("persistentSession", Private).SetValue(bootstrap, saved);
                var actual = (int)typeof(LovePlusDemoBootstrap).GetMethod("CurrentStoryDayKind", Private)
                    .Invoke(bootstrap, null);
                Require(actual == 1, $"Friend day 1 must be Monday (1), not RTC exam-week kind {actual}.");
                var content = LovePlusStoryModeDemoContent.Create();
                saved.StoryMode.BeginOpening();
                saved.StoryMode.CompleteOpening();
                var session = new LovePlusStoryModeSession(saved.Progression, saved.ScenarioState, saved.StoryMode, content);
                var schedule = session.BuildSchedule(actual);
                Require(schedule.Slots[0].Candidates.Where(candidate => candidate.Source == LovePlusScheduleCandidateSource.Normal)
                    .Select(candidate => (int)candidate.Action.Category).SequenceEqual(new[] { 7, 8, 11 }),
                    "Native Monday morning must offer the three school actions, not category 0x21.");

                // Reproduce an old saved Planning directory; exercise the same
                // refresh seam used by StartOrContinueStory after loading it.
                session.BuildSchedule(9);
                var legacy = JObject.Parse(JsonConvert.SerializeObject(saved.Save()));
                ((JObject)legacy["progression"]["calendar"]).Remove("friend_day_kind_plus_one");
                var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(legacy.ToString()));
                session = new LovePlusStoryModeSession(loaded.Progression, loaded.ScenarioState, loaded.StoryMode, content);
                Require(session.RefreshPlanningScheduleIfEventSetChanged(LovePlusFriendModeDayKindResolver.Resolve(loaded.Progression.Calendar)),
                    "Legacy exam-week planning directory must refresh on load.");
                Require(loaded.StoryMode.CurrentDaySchedule.DayKind == 1 &&
                    loaded.StoryMode.CurrentDaySchedule.Slots[0].Candidates.All(candidate => candidate.Action.Category != 0x21),
                    "Legacy morning clipboard must disappear without restarting the save.");
                Require(!session.RefreshPlanningScheduleIfEventSetChanged(1), "Repeated refresh must be stable.");

                foreach (var start in new[] { new DateTime(2026, 10, 21), new DateTime(2026, 4, 6), new DateTime(2026, 11, 15) })
                {
                    var calendar = new LovePlusCalendarState(originalDate: LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(start));
                    var state = new ScenarioGameState();
                    for (var day = 0; day < 100; day++)
                    {
                        Require(LovePlusFriendModeDayKindResolver.Resolve(calendar) == (day + 1) % 7,
                            "Friend weekday must be independent of RTC holidays/exam weeks.");
                        LovePlusFriendModeDayKindResolver.AdvanceDay(calendar, state);
                    }
                }
                var cal = loaded.Progression.Calendar;
                var flags = loaded.ScenarioState;
                foreach (var flag in new uint[] { 0x01000010, 0x0200000f, 0x0300000f })
                {
                    flags.WriteBitFlag(flag, 1);
                    LovePlusFriendModeDayKindResolver.AdvanceDay(cal, flags);
                    Require(cal.FriendDayKind == 0, "Pending date must reset next day to Sunday.");
                    flags.WriteBitFlag(flag, 0);
                }
                var roundTrip = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(JsonConvert.SerializeObject(
                    LovePlusSaveCodec.Capture(loaded.Progression, flags, 2, DateTimeOffset.UtcNow, storyMode: new LovePlusStoryModeState()))));
                Require(roundTrip.Progression.Calendar.FriendDayKind == 0, "Forced Sunday must survive saving independently of elapsed days.");
                LovePlusFriendModeDayKindResolver.AdvanceDay(roundTrip.Progression.Calendar, roundTrip.ScenarioState);
                Require(roundTrip.Progression.Calendar.FriendDayKind == 1, "The day after forced Sunday must be Monday.");
                LovePlusNaturalDreamTransaction.DeferDayAdvance(roundTrip.ScenarioState, roundTrip.Progression.Calendar.Day);
                roundTrip.ScenarioState.WriteBitFlag(0x01000010, 1);
                Require(LovePlusNaturalDreamTransaction.CompleteDeferredDayAdvance(roundTrip.ScenarioState, roundTrip.Progression) &&
                    roundTrip.Progression.Calendar.FriendDayKind == 0, "Deferred dream boundary must use the same native Sunday reset.");
                var fixture = JObject.Parse(File.ReadAllText("build/morning-schedule-fix-20261022/day-axis.json"));
                Require((string)fixture["schema"] == "loveplus-friend-day-axis-native-v1", "Native weekday fixture schema.");
                var sundayRtc = new LovePlusProgressionState(originalDate:
                    LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(new DateTime(2026, 10, 18)));
                foreach (var row in fixture["rows"])
                {
                    var context = new LovePlusFriendConditionContext(sundayRtc, flags,
                        new LovePlusPlayerAbilityState(flags), (int)row["day_kind"], 0, 7, -1);
                    var result = (bool)typeof(LovePlusFriendConditionContext).GetMethod("DayAxis", Private)
                        .Invoke(context, new object[] { (uint)row["argument"], (short)row["operand"] });
                    Require(result == ((int)row["result"] != 0), "Friend weekday conditions must match original ARM independently of RTC Sunday.");
                }
                Debug.Log("LOVEPLUS_MORNING_SCHEDULE_OK: Monday school actions, old Planning refresh, 300 calendar days, date reset/save/dream boundary");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
