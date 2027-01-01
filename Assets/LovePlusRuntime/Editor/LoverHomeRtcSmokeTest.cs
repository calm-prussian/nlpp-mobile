using System;
using System.IO;
using System.Linq;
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
                VerifyNewYearEveScheduleAndCountdown(Path.Combine(directory, "new-year-eve"));
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
            LoverInterruptCheckpointSmokeTest.RunFromCommandLine();
            Debug.Log("LOVER_HOME_RTC_OK 3 birthday + 3 annual anniversary selections, 3 New Year's Eve schedule+countdown chains, pending/save/rollback/commit/query-failure and tutorial regression");
        }

        public static void VerifyNewYearEveScheduleAndCountdown(string directory,
            LovePlusLoverSleepEventResolver sleepResolver = null,
            LovePlusFriendConditionDatabase database = null)
        {
            var sleep = sleepResolver ?? LovePlusLoverSleepEventResolver.LoadFromResources();
            LovePlusStoryModeSession CreateHost(LovePlusPersistentSession value) =>
                database == null
                    ? Host(value)
                    : new LovePlusStoryModeSession(value.Progression, value.ScenarioState, value.StoryMode,
                        LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
            var scheduleResolver = new LovePlusLoverScheduleEventResolver(sleep);
            var prefixes = new ulong[] { 0x14UL, 0x0bUL, 0x01UL };
            var sobaFlags = new uint[] { 0x94001f65u, 0x8b001f83u, 0x81001f64u };
            var venueFlags = new uint[] { 0x94001f68u, 0x8b001f86u, 0x81001f67u };
            var wait30Flags = new uint[] { 0x94001f6au, 0x8b001f88u, 0x81001f69u };
            var countdownFlags = new uint[] { 0x94001f6cu, 0x8b001f8au, 0x81001f6bu };

            for (var girl = 0; girl < 3; girl++)
            {
                var prefix = prefixes[girl];
                var morning = new DateTime(2026, 12, 31, 8, 0, 0);
                var store = new LovePlusJsonSaveStore(Path.Combine(directory, "nye-g" + girl));
                var persistent = new LovePlusPersistentSession(store, localNowProvider: () => morning);
                persistent.StartNewGame(new LovePlusPlayerProfile("测试", "玩家", "てすと", "たろう", 5, 5), morning);
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.Relationship((uint)girl).SetCharacterType(0);
                persistent.Progression.FriendMode.Complete(girl);
                persistent.Progression.LoverMode.CompleteConfession(girl, persistent.Progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2026, 6, 1, LovePlusOriginalCalendarDateSeed.Id));
                persistent.StoryMode.CompleteFriendMode();
                var host = CreateHost(persistent);
                host.InitializeLoverHome(observedTime: morning);
                persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1);
                LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(persistent.ScenarioState);
                var fixture = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1,
                    DateTimeOffset.UtcNow, persistent.StoryMode);
                fixture.progression.profile_confession_date = new DateTime(2026, 6, 1).ToString("O");
                store.Save(persistent.SlotName, fixture);
                Need(persistent.TryLoad(), "New Year's Eve fixture did not restore.");
                host = CreateHost(persistent);

                var calendar = new LovePlusLoverCalendar(persistent.StoryMode.Profile,
                    persistent.Progression.ProfileConfessionDate, girl);
                Need(calendar.TryMatches(morning, 102, out var isNewYearEve) && isNewYearEve,
                    "12/31 must satisfy calendar special day descriptor 102.");

                LovePlusLoverDreamConditionContext EvalAt(ScenarioGameState state, DateTime clock)
                {
                    var weather = LovePlusLoverWeatherResolver.TryApply(state, clock, calendar.ForcedSunny(clock));
                    var input = new LovePlusLoverDreamProgressionInput(persistent.Progression, clock,
                        bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                        scenarioState: state, playerProfile: persistent.StoryMode.Profile, weatherAvailable: weather,
                        currentDay: host.LoverCurrentDay, calendarEnabled: true)
                    {
                        IsFriendContext = false,
                        IgnoreFixedStudySessionCapacity = true,
                        NativeClockTime = clock,
                        StorageTaskPresent = false
                    };
                    return new LovePlusLoverDreamConditionContext(state, input);
                }

                // 1. On 12/31 schedule directory, only NIGHT (18:00..20:59) has the 0x0076 New Year's Eve fixed_icon (057a soba).
                var candidates = LovePlusLoverScheduleDirectory.Build(morning, calendar.ScheduleDayKind(morning),
                    persistent.Progression.LoverMode.Appointments, _ => false,
                    slot => default,
                    (slot, time) => scheduleResolver.ResolveForced(time, EvalAt(persistent.ScenarioState, time).Evaluate,
                        null, n => (int)persistent.ScenarioState.NextRandom((uint)n)),
                    (slot, time, subtype) => scheduleResolver.ResolveOptional(time, subtype,
                        EvalAt(persistent.ScenarioState, time).Evaluate, null,
                        n => (int)persistent.ScenarioState.NextRandom((uint)n)),
                    false, calendar.SchoolCalendarClass(morning));
                var expectedSoba = (prefix << 56) | 0x0076057a000000UL;
                for (var slot = 0; slot < 3; slot++)
                    Need(candidates[slot].All(c => ((c.Event?.Token ?? 0UL) & 0x00ffff0000000000UL) != 0x00760000000000UL),
                        "Slots 0..2 must not schedule 12/31 0x0076 countdown events.");
                var nightSoba = candidates[3].FirstOrDefault(c => c.Event?.Token == expectedSoba);
                Need(nightSoba.Category == 0x1d && nightSoba.Event?.Subtype == 9,
                    "12/31 NIGHT schedule must offer [t/k/a]118.object[144] (057a, category 0x1d, subtype 9) for girl=" + girl);

                // Apply 12/31 schedule plan with NIGHT soba and execute 18:10 due action -> 1 red L! badge (BadgeIndex == 3) in NIGHT.
                var selections = new[]
                {
                    new LovePlusScheduleAction(0, 0, 0),
                    new LovePlusScheduleAction(0, 0, 0),
                    new LovePlusScheduleAction(0, 0, 0),
                    new LovePlusScheduleAction(nightSoba.Category, 0, 0)
                };
                var selectedEvents = new LovePlusLoverScheduleEvent[] { null, null, null, nightSoba.Event };
                Need(host.LoverCurrentDay.Plan.TryApplySelection(selections, persistent.Progression.PlayerActive,
                    null, null, out _, selectedEvents), "12/31 schedule plan failed to apply.");
                var eveningClock = new DateTime(2026, 12, 31, 18, 10, 0);
                // Settle slots 0..2 at 18:10 or begin due actions up through slot 3.
                for (var step = 0; step < 4; step++)
                {
                    Need(host.TryBeginDueLoverAction(eveningClock,
                        (state, day, slot, time) => scheduleResolver.ResolveAction(persistent.Progression, state, day,
                            slot, time, eveningClock, persistent.StoryMode.Profile, null),
                        out var dueSelected, out _), "Expected due action on 12/31.");
                    if (dueSelected != null)
                    {
                        if (dueSelected.Token == expectedSoba)
                        {
                            var curDay = persistent.StoryMode.LoverDiary.RequireCurrent(eveningClock);
                            curDay.TryGetArchiveOwners(out _, out var sobaArchive, out _);
                            var sobaRoot = sobaArchive.BeginRecord();
                            var sobaCtx = LovePlusLoverDiaryContextSnapshot.Capture(persistent.StoryMode.Profile,
                                persistent.Progression, persistent.ScenarioState);
                            var sobaSummary = LovePlusLoverArchiveSummaryState.CreateCaptured(
                                LovePlusLoverArchiveSummaryState.EncodeClock(eveningClock),
                                LovePlusLoverArchiveSummaryState.EncodeClock(
                                    LovePlusLoverArchiveSummaryState.NormalizeObservedHour(eveningClock)),
                                9, sobaRoot, 0, sobaCtx);
                            sobaSummary.flags |= 0x02000000u;
                            curDay.CommitExecutedEvent(eveningClock, expectedSoba, 9, sobaCtx, sobaSummary,
                                sobaArchive, host.LoverCurrentDay.Plan.CaptureSnapshot());
                            persistent.ScenarioState.WriteBitFlag(sobaFlags[girl], 1);
                        }
                        host.CompleteScheduledEvent();
                    }
                    if (host.LoverCurrentDay.Plan.Record(3).EventProcessed != 0) break;
                }

                var diaryDay = persistent.StoryMode.LoverDiary.RequireCurrent(morning);
                var diaryCtx = LovePlusLoverDiaryContextSnapshot.Capture(persistent.StoryMode.Profile,
                    persistent.Progression, persistent.ScenarioState);

                int CountNightRedLBadges(DateTime observed)
                {
                    var view = new LovePlusLoverDiaryPresentation(morning.Date, diaryDay.CaptureSnapshot(),
                        observed, host.LoverCurrentDay.Plan, persistent.Progression.LoverMode.Appointments);
                    return view.Slots[3].Events.Count(e =>
                        e.BadgeIndex == 3 &&
                        e.BaseTexture == "Scd_TimeLine_Btn_Base01" &&
                        e.OverlayTexture == "Scd_TimeLine_Btn03_Obj01");
                }
                Need(CountNightRedLBadges(eveningClock) == 1, "12/31 18:10 NIGHT must show 1 red L! badge.");

                LovePlusLoverScheduleEvent QueryRtc(DateTime clock)
                {
                    var probe = ScenarioGameState.FromSnapshot(persistent.ScenarioState.CaptureSnapshot());
                    return LovePlusLoverHomeInterruptResolver.Resolve(probe, clock, 0x38, 0, sleep,
                        EvalAt(probe, clock).Evaluate, n => (int)probe.NextRandom((uint)n));
                }

                void RecordRtcSummary(DateTime clock)
                {
                    diaryDay.TryGetArchiveOwners(out _, out var archive, out _);
                    var root = archive.BeginRecord();
                    var encoded = LovePlusLoverArchiveSummaryState.EncodeClock(clock);
                    var normalized = LovePlusLoverArchiveSummaryState.EncodeClock(
                        LovePlusLoverArchiveSummaryState.NormalizeObservedHour(clock));
                    var summary = LovePlusLoverArchiveSummaryState.CreateCaptured(encoded, normalized, 9, root, 0, diaryCtx);
                    summary.flags |= 0x02000000u;
                    Need(diaryDay.TryCommitCapturedSummary(summary, archive, out _), "Failed to record NIGHT RTC summary.");
                }

                // 2. 21:00..23:59 RTC interrupt -> object[145] (057b venue arrival) -> 2 red L! badges in NIGHT (matching Issue #51 screenshot).
                var expectedVenue = (prefix << 56) | 0x0076057b000000UL;
                var at2105 = new DateTime(2026, 12, 31, 21, 5, 0);
                var rtcVenue = QueryRtc(at2105);
                Need(rtcVenue?.Type == 5 && rtcVenue.Subtype == 9 && rtcVenue.Token == expectedVenue,
                    "12/31 21:05 RTC must select [t/k/a]118.object[145] (057b) for girl=" + girl + ", got=" + rtcVenue?.Token.ToString("x16"));
                persistent.ScenarioState.WriteBitFlag(venueFlags[girl], 1);
                RecordRtcSummary(at2105);
                Need(CountNightRedLBadges(at2105) == 2, "After 18:00 soba + 21:05 venue arrival, NIGHT must show 2 red L! badges.");

                // 3. 23:29 -> no further 0x0076 RTC interrupt yet; 23:30 -> object[147] (057d 30-min wait).
                var at2329 = new DateTime(2026, 12, 31, 23, 29, 0);
                var rtc2329 = QueryRtc(at2329);
                Need(rtc2329 == null || (rtc2329.Token & 0x00ffff0000000000UL) != 0x00760000000000UL,
                    "12/31 23:29 must not trigger 23:30 or 23:55 countdown early.");

                var expectedWait30 = (prefix << 56) | 0x0076057d000000UL;
                var at2330 = new DateTime(2026, 12, 31, 23, 30, 0);
                var rtc2330 = QueryRtc(at2330);
                Need(rtc2330?.Type == 5 && rtc2330.Subtype == 9 && rtc2330.Token == expectedWait30,
                    "12/31 23:30 RTC must select [t/k/a]118.object[147] (057d) for girl=" + girl);

                // 4. 23:55..23:59 -> object[149] (057f New Year Countdown, prio 120) overrides object[147] (prio 40) even if 147 wasn't seen!
                var expectedCountdown = (prefix << 56) | 0x0076057f000000UL;
                foreach (var minute in new[] { 55, 59 })
                {
                    var atCountdown = new DateTime(2026, 12, 31, 23, minute, 0);
                    var rtcCountdown = QueryRtc(atCountdown);
                    Need(rtcCountdown?.Type == 5 && rtcCountdown.Subtype == 9 && rtcCountdown.Token == expectedCountdown,
                        "12/31 23:" + minute + " RTC must select [t/k/a]118.object[149] (057f countdown) for girl=" + girl);
                }

                // 5. At 00:00 on 1/1 (even if countdown flag is still 0), 12/31 countdown window has closed in original 3DS.
                var atMidnight = new DateTime(2027, 1, 1, 0, 0, 0);
                var rtcMidnight = QueryRtc(atMidnight);
                Need(rtcMidnight == null || rtcMidnight.Token != expectedCountdown,
                    "01/01 00:00 must not trigger 12/31 23:55..23:59 countdown after midnight.");

                // 6. Completing 147 + 149 records 4 red L! badges in NIGHT and prevents re-entry.
                persistent.ScenarioState.WriteBitFlag(wait30Flags[girl], 1);
                RecordRtcSummary(at2330);
                var at2356 = new DateTime(2026, 12, 31, 23, 56, 0);
                persistent.ScenarioState.WriteBitFlag(countdownFlags[girl], 1);
                RecordRtcSummary(at2356);
                Need(CountNightRedLBadges(at2356) == 4, "Completing all 4 night events on 12/31 must show 4 red L! badges in NIGHT.");
                var afterCountdown = QueryRtc(new DateTime(2026, 12, 31, 23, 58, 0));
                Need(afterCountdown == null || (afterCountdown.Token & 0x00ffff0000000000UL) != 0x00760000000000UL,
                    "Completed 12/31 countdown must not repeat.");
            }
        }
        private static LovePlusStoryModeSession Host(LovePlusPersistentSession value) => new LovePlusStoryModeSession(
            value.Progression, value.ScenarioState, value.StoryMode, LovePlusStoryModeDemoContent.Create());
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
