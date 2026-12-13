using System;
using System.IO;
using LovePlus.Demo;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverHomeRtcSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RtcConditionReadersSmokeTest.RunFromCommandLine();
            var directory = Path.Combine(Path.GetTempPath(), "lover-home-rtc-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (var anniversary in new[] { false, true })
                for (var girl = 0; girl < 3; girl++)
                {
                    var store = new LovePlusJsonSaveStore(Path.Combine(directory, (anniversary ? "annual-g" : "birthday-g") + girl));
                    var now = new DateTime(2026, 10, 30, 18, 37, 0);
                    var persistent = new LovePlusPersistentSession(store);
                    persistent.StartNewGame(new LovePlusPlayerProfile("测试", "玩家", "てすと", "たろう", anniversary ? 1 : 10, anniversary ? 1 : 30), now);
                    persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                    persistent.Progression.Relationship((uint)girl).SetCharacterType(0);
                    persistent.Progression.FriendMode.Complete(girl);
                    persistent.Progression.LoverMode.CompleteConfession(girl, persistent.Progression.Relationship((uint)girl), persistent.Progression.Calendar.OriginalDate);
                    persistent.StoryMode.CompleteFriendMode();
                    var host = Host(persistent); host.InitializeLoverHome(observedTime: now);
                    persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(persistent.ScenarioState);
                    //Explicit initial fixture date; ordinary gameplay writes
                    //Profile+38 only after its real confession coda.
                    var fixture = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1,
                        DateTimeOffset.UtcNow, persistent.StoryMode);
                    fixture.progression.profile_confession_date = (anniversary ? now.AddYears(-1) : now.AddDays(-7)).ToString("O");
                    store.Save(persistent.SlotName, fixture);
                    Need(persistent.TryLoad(), "Initial RTC fixture did not restore.");
                    host = Host(persistent);
                    var calls = 0;
                    Func<ScenarioGameState, LovePlusLoverScheduleEvent> resolve = state =>
                    {
                        calls++;
                        var calendar = new LovePlusLoverCalendar(persistent.StoryMode.Profile, persistent.Progression.ProfileConfessionDate, girl);
                        var weather = LovePlusLoverWeatherResolver.TryApply(state, now, calendar.ForcedSunny(now));
                        var input = new LovePlusLoverDreamProgressionInput(persistent.Progression, now,
                            bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                            scenarioState: state, playerProfile: persistent.StoryMode.Profile, weatherAvailable: weather,
                            currentDay: host.LoverCurrentDay, calendarEnabled: true)
                        { IsFriendContext = false, IgnoreFixedStudySessionCapacity = true, NativeClockTime = now,
                            StorageTaskPresent = true, StorageTaskError = 0 };
                        var context = new LovePlusLoverDreamConditionContext(state, input);
                        return LovePlusLoverHomeInterruptResolver.Resolve(state, now, 0x38, 0,
                            LovePlusLoverSleepEventResolver.LoadFromResources(), context.Evaluate, n => (int)state.NextRandom((uint)n));
                    };
                    var selected = host.TryBeginLoverHomeInterrupt(now, resolve);
                    Need(selected?.Type == 5 && selected.Subtype == 8, "Original RTC event did not win, annual=" + anniversary + " girl=" + girl + " token=" + selected?.Token.ToString("x16"));
                    if (anniversary)
                    {
                        var prefix = girl == 0 ? 0x14UL : girl == 1 ? 0x0bUL : 0x01UL;
                        // Original selector59..61 maps raw CharacterType0 to
                        // condition value2, selecting STAT's third variant.
                        Need(selected.Token == (prefix << 56 | 0x00250140030001UL), "Annual anniversary selected a different original parent: " + selected.Token.ToString("x16"));
                    }
                    Debug.Log("LOVER_HOME_RTC_EVENT_SELECTED annual=" + anniversary + " girl=" + girl + " token=" + selected.Token.ToString("x16"));
                    Need(host.TryBeginLoverHomeInterrupt(now, resolve).Token == selected.Token && calls == 1,
                        "Pending RTC selection rerolled on retry.");
                    persistent.BeginLoverInterruptCheckpoint(); persistent.Save();
                    persistent.BeginEvent("rtc-checkpoint-fixture"); persistent.ScenarioState.WriteGlobal(43, 77);
                    persistent.AbortEvent(); persistent.Save();
                    var restored = new LovePlusPersistentSession(store);
                    Need(restored.TryLoad() && restored.ScenarioState.ReadGlobal(43) == 0 && Host(restored).IsExecutingLoverHomeInterrupt &&
                        restored.StoryMode.PendingFollowupEvent.Token == selected.Token, "RTC checkpoint lost selection or exposed unfinished writes.");
                    Need(persistent.RollbackScheduledEventCheckpoint(), "RTC checkpoint rollback failed.");
                    persistent.BeginLoverInterruptCheckpoint(); persistent.BeginEvent("rtc-checkpoint-fixture"); persistent.CompleteEvent();
                    Host(persistent).CompleteScheduledEvent(); persistent.CommitScheduledEventCheckpoint(); persistent.Save();
                    Need(persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome, "Ordinary RTC required the tutorial flag or did not return Home.");
                    //Selection exceptions must not publish their probe writes or RNG.
                    var before = Newtonsoft.Json.JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
                    try { Host(persistent).TryBeginLoverHomeInterrupt(now, state => { state.WriteGlobal(43, 123); state.NextRandom(3); throw new FormatException("unknown owner"); });
                        throw new Exception("Failed RTC query accepted."); }
                    catch (FormatException) { }
                    Need(Newtonsoft.Json.JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) == before, "Failed RTC query leaked staged writes/RNG.");
                }
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
            LoverInterruptCheckpointSmokeTest.RunFromCommandLine();
            Debug.Log("LOVER_HOME_RTC_OK 3 birthday + 3 annual anniversary selections, pending/save/rollback/commit/query-failure and tutorial regression");
        }
        private static LovePlusStoryModeSession Host(LovePlusPersistentSession value) => new LovePlusStoryModeSession(
            value.Progression, value.ScenarioState, value.StoryMode, LovePlusStoryModeDemoContent.Create());
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
