using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Real fixed school-day directory and scripts; controlled date/relationship inputs.</summary>
    public static class LoverSpecialScheduleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_SPECIAL_SCHEDULE_OK: three original school-day routes, selected checkpoint/save, 15 special categories offline, group9/10 requery and persistent unlink.");
        }

        public static void RunAll(string root)
        {
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var resolver = new LovePlusLoverScheduleEventResolver(new LovePlusLoverSleepEventResolver(database,
                File.ReadAllBytes(Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime/LoverMode/sleep_refine.bytes"))));
            var directory = Path.Combine(Path.GetTempPath(), "lover-special-" + Guid.NewGuid().ToString("N"));
            try
            {
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContentFull/v1"));
                var scripts = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                for (var girl = 0; girl < 3; girl++)
                    VerifySchoolDay(Path.Combine(directory, "school" + girl), girl, database, resolver, scan, scripts);
                foreach (var category in Enumerable.Range(20, 4).Concat(Enumerable.Range(27, 11)))
                    VerifyOffline(Path.Combine(directory, "offline" + category), (byte)category, database);
                VerifyDiscardedDescriptors(Path.Combine(directory, "discard"), database);
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }

        private static LovePlusPersistentSession Create(string directory, int girl, DateTime now)
        {
            var store = new LovePlusJsonSaveStore(directory);
            var persistent = new LovePlusPersistentSession(store, localNowProvider: () => now);
            persistent.StartNewGame();
            persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            persistent.Progression.FriendMode.Complete(girl);
            persistent.Progression.LoverMode.CompleteConfession(girl, persistent.Progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2025, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
            persistent.StoryMode.CompleteFriendMode();
            var document = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 0,
                DateTimeOffset.UnixEpoch, persistent.StoryMode);
            document.progression.profile_confession_date = new DateTime(2025, 1, 1).ToString("O");
            store.Save(persistent.SlotName, document);
            Need(persistent.TryLoad(), "Controlled relationship save did not load.");
            return persistent;
        }

        private static LovePlusStoryModeSession Host(LovePlusPersistentSession persistent,
            LovePlusFriendConditionDatabase database) => new LovePlusStoryModeSession(persistent.Progression,
                persistent.ScenarioState, persistent.StoryMode, LovePlusStoryModeDemoContent.Create(),
                new LovePlusFriendScheduleEventResolver(database));

        private static LovePlusLoverDreamConditionContext Conditions(LovePlusPersistentSession persistent,
            ScenarioGameState state, LovePlusLoverDayState day, DateTime time) =>
            new LovePlusLoverDreamConditionContext(state, new LovePlusLoverDreamProgressionInput(
                persistent.Progression, time, bitFlagsAvailable: true, byteFlagsAvailable: true,
                spotCountsAvailable: true, scenarioState: state, playerProfile: persistent.StoryMode.Profile,
                currentDay: day, calendarEnabled: true)
            { IsFriendContext = false, IgnoreFixedStudySessionCapacity = true, NativeClockTime = day.ObservedAt });

        private static void VerifySchoolDay(string directory, int girl, LovePlusFriendConditionDatabase database,
            LovePlusLoverScheduleEventResolver resolver, LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument scripts)
        {
            var now = new DateTime(2026, 1, 7, 8, 0, 0);
            var persistent = Create(directory, girl, now);
            var host = Host(persistent, database);
            host.InitializeLoverHome(observedTime: now);
            var calendar = new LovePlusLoverCalendar(persistent.StoryMode.Profile,
                persistent.Progression.ProfileConfessionDate, girl);
            Need(calendar.TryIsDay(now, 141, out var sportsDay), "Original school calendar unavailable.");
            var planning = new LovePlusLoverSchedulePlanningSession(persistent.Progression, persistent.ScenarioState,
                host.LoverCurrentDay, (state, plan) => LovePlusLoverScheduleDirectory.Build(now,
                    calendar.ScheduleDayKind(now), persistent.Progression.LoverMode.Appointments, plan.IsSelectionLocked,
                    slot => new LovePlusLoverScheduleCandidate(plan.Record(slot).Category, plan.Record(slot).Event),
                    (slot, time) => resolver.ResolveForced(time, Conditions(persistent, state, host.LoverCurrentDay, time).Evaluate,
                        null, bound => (int)state.NextRandom((uint)bound)),
                    (slot, time, subtype) => resolver.ResolveOptional(time, subtype,
                        Conditions(persistent, state, host.LoverCurrentDay, time).Evaluate, null,
                        bound => (int)state.NextRandom((uint)bound)), sportsDay, calendar.SchoolCalendarClass(now)));
            Need(planning.Candidates[0].Count == 1 && planning.Selection(0).Category == 30 &&
                planning.Candidates[0][0].Event.Subtype == 37, "Original January7 school event was not naturally selected.");
            var expected = planning.Candidates[0][0].Event.Token;
            Need(planning.TryCommit(null, null, out _), "School event plan did not commit.");
            var abilities = new LovePlusPlayerAbilityState(persistent.ScenarioState).Snapshot();
            Need(host.TryBeginDueLoverAction(now, (_, __, ___, ____) =>
                throw new Exception("Saved fixed event was unnecessarily rerolled."), out var selected, out var result) &&
                selected.Token == expected && host.IsExecutingLoverAction && result.AbilityDeltas.All(value => value == 0),
                "School event did not enter its real script boundary.");
            persistent.BeginLoverActionCheckpoint(); persistent.Save();
            var restored = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), localNowProvider: () => now);
            Need(restored.TryLoad() && Host(restored, database).IsExecutingLoverAction &&
                restored.StoryMode.PendingFollowupEvent.Token == expected, "Selected school script checkpoint was lost.");
            persistent = restored; host = Host(persistent, database);
            persistent.BeginEvent("original-school-event");
            Play(selected.Token, persistent, now, scan, scripts);
            persistent.CompleteEvent(); host.CompleteScheduledEvent();
            persistent.CommitScheduledEventCheckpoint(); persistent.Save();
            Need(persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                new LovePlusPlayerAbilityState(persistent.ScenarioState).Snapshot().SequenceEqual(abilities),
                "School script failed to return or invented an ability reward.");
            Need(!host.TryBeginDueLoverAction(now, (_, __, ___, ____) =>
                throw new Exception("Completed school event was rerolled."), out _, out _), "School event replayed after END.");
        }

        private static void VerifyOffline(string directory, byte category, LovePlusFriendConditionDatabase database)
        {
            var now = new DateTime(2026, 1, 7, 8, 0, 0);
            var persistent = Create(directory, 0, now); var host = Host(persistent, database);
            host.InitializeLoverHome(observedTime: now);
            var planning = new LovePlusLoverSchedulePlanningSession(persistent.Progression, persistent.ScenarioState,
                host.LoverCurrentDay, (_, __) => Enumerable.Range(0, 4).Select(slot =>
                    (IReadOnlyList<LovePlusLoverScheduleCandidate>)new[] { new LovePlusLoverScheduleCandidate(slot < 2 ? category : (byte)35,
                        new LovePlusLoverScheduleEvent(3, 37, 0x14002500c8090000, LovePlusLoverScheduleDirectory.SlotTime(now, slot))) }).ToArray());
            Need(planning.TryCommit(null, null, out _), "Special offline plan failed.");
            var before = new LovePlusPlayerAbilityState(persistent.ScenarioState).Snapshot();
            host.ObserveLoverClock(now.AddDays(1), (_, __, ___, ____, _____, ______) =>
                throw new Exception("Saved special descriptor was discarded."));
            var diary = persistent.StoryMode.LoverDiary.GetOrCreate(now).CaptureSnapshot();
            Need(diary.slots.Select((row, slot) => row.category == (slot < 2 ? category : 35) && row.grade < 5).All(value => value) && diary.events.Length == 4 &&
                new LovePlusPlayerAbilityState(persistent.ScenarioState).Snapshot().SequenceEqual(before) &&
                host.LoverCurrentDay.IsEmpty && host.LoverCurrentDay.CaptureSnapshot().previous_categories.Select((value, slot) => value == (slot < 2 ? category : 35)).All(value => value),
                "Original special action failed to settle/archive/roll over.");
            persistent.Save();
            Need(persistent.TryLoad() && JsonConvert.SerializeObject(persistent.StoryMode.LoverDiary.GetOrCreate(now).CaptureSnapshot()) ==
                JsonConvert.SerializeObject(diary), "Offline special Diary was not persisted.");
            var state = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
            Host(persistent, database).ObserveLoverClock(now.AddDays(1));
            Need(JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) == state, "Offline special action settled twice.");
        }

        private static void VerifyDiscardedDescriptors(string directory, LovePlusFriendConditionDatabase database)
        {
            var now = new DateTime(2026, 1, 7, 8, 0, 0);
            var persistent = Create(directory, 0, now); var host = Host(persistent, database);
            host.InitializeLoverHome(observedTime: now);
            var planning = new LovePlusLoverSchedulePlanningSession(persistent.Progression, persistent.ScenarioState,
                host.LoverCurrentDay, (_, __) => Enumerable.Range(0, 4).Select(slot =>
                    (IReadOnlyList<LovePlusLoverScheduleCandidate>)new[] { new LovePlusLoverScheduleCandidate(34,
                        new LovePlusLoverScheduleEvent(3, (byte)(slot % 2 == 0 ? 48 : 32), (ulong)(100 + slot), now.AddHours(slot))) }).ToArray());
            Need(planning.TryCommit(null, null, out _), "Discarded descriptor fixture plan failed.");
            var diary = persistent.StoryMode.LoverDiary.GetOrCreate(now);
            diary.RecordOutcome(0, 34, 2);
            diary.RecordEvent(now, 48, 100, LovePlusLoverDiaryContextSnapshot.Capture(persistent.StoryMode.Profile,
                persistent.Progression, persistent.ScenarioState), host.LoverCurrentDay.Plan.CaptureSnapshot());
            host.LoverCurrentDay.Plan.SetNativeSlotState(0, 2, 0, 0, 1);
            var calls = 0;
            host.ObserveLoverClock(now.AddDays(1), (_, __, ___, slot, time, recent) =>
            { Need(slot > 0, "Completed special outcome was queried again."); calls++;
                return new LovePlusLoverScheduleEvent(3, 37, (ulong)(200 + slot), time); });
            var saved = persistent.StoryMode.LoverDiary.GetOrCreate(now).CaptureSnapshot();
            Need(calls == 3 && saved.events.Length == 4 && (saved.events[0].flags & 1) == 0 &&
                saved.slots[0].category == 34 && saved.slots[0].grade == 2 && saved.slots[0].event_index == ushort.MaxValue,
                "Original group9/10 descriptor cleanup erased outcome or retained a stale event link.");
            persistent.Save(); Need(persistent.TryLoad(), "Descriptor cleanup save failed.");
            Need((persistent.StoryMode.LoverDiary.GetOrCreate(now).CaptureSnapshot().events[0].flags & 1) == 0,
                "Invalidated event link returned on load.");
        }

        private static void Play(ulong token, LovePlusPersistentSession persistent, DateTime date,
            LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument scripts)
        {
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, scripts, token);
            var sink = new Presentation();
            var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: loaded.Presentations);
            commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("School fallback " + fallback.FunctionId);
            LovePlusFriendModePortableCommands.Register(commands, persistent.Progression, _ => { }, (_, __) => { }, _ => { }, _ => { });
            var runtime = new ScenarioRuntime(persistent.ScenarioState, commands,
                new SceneDataPresentationDispatchHandler(loaded.Presentations, sink), loaded.Scripts);
            runtime.SpotVisitContext = new LovePlusFriendSpotVisitContext(new LovePlusOriginalCalendarDate(
                date.Year, date.Month, date.Day, LovePlusOriginalCalendarDateSeed.Id),
                lover: persistent.Progression.LoverMode, nativeDateContextPresent: false);
            var status = runtime.Start(loaded.ScenarioObject, (int)(token & 65535));
            for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 10000; step++)
            {
                var ticket = runtime.PendingTicket;
                status = runtime.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice ? ticket.EncodeChoiceIndex(0) : 0);
            }
            Need(status == ScenarioRuntimeStatus.Completed, "Original school script failed: " + runtime.Error);
        }

        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private sealed class Presentation : IScenarioPresentationSink
        {
            public void PlayVoice(uint value) { } public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { } public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
