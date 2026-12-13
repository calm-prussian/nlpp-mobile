using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDeferredLiveSmokeTest
    {
        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine();
            LoverDeferredStateSmokeTest.RunRegressionsFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath("build/lover-deferred-live-20261101/sources");
            Directory.CreateDirectory(root);
            for (var girl = 0; girl < 3; girl++) { var path = Path.Combine(root, "girl-" + girl); Generate(path, girl); CheckAtomic(Path.Combine(root, "atomic-" + girl), path); }
            Debug.Log("LOVEPLUS_DEFERRED_OFFLINE_SOURCE_OK girls=3 actual-directory/refine/offline-settlement/disk-reload");
        }
        private static void Generate(string directory, int girl, bool outing = false, bool media = false,
            DateTime? sourceClock = null, bool ignoreStudyCapacity = true, int? outingSpot = null, int outingSlot = 0,
            int outingExperience = 10, Action<ScenarioGameState> prepareState = null)
        {
            Directory.CreateDirectory(directory);
            var old = sourceClock ?? new DateTime(2026, 10, outing ? 25 : 29, 9, 0, 0);
            var now = old.AddDays(1);
            var store = new LovePlusJsonSaveStore(directory);
            var persistent = new LovePlusPersistentSession(store, "save01", localNowProvider: () => now);
            persistent.StartNewGame(new LovePlusPlayerProfile("测试", "玩家", "てすと", "たろう", 2, 2), old);
            persistent.Progression.OpeningProfile.SetRoomStyle(1);
            persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            persistent.Progression.FriendMode.Complete(girl);
            var confession = sourceClock.HasValue ? old.AddDays(-7) : new DateTime(2026, 10, 22);
            persistent.Progression.LoverMode.CompleteConfession(girl, persistent.Progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(confession.Year, confession.Month, confession.Day, LovePlusOriginalCalendarDateSeed.Id));
            //The explicit post-guide fixture includes the player's observed
            //girlfriend calling-name choice. Missing old history stays unknown.
            persistent.Progression.LoverMode.SetCallingName(0);
            if (media)
            {
                persistent.Progression.LoverMode.Inventory.owned = null;
                persistent.Progression.LoverMode.Inventory.status = null;
                persistent.Progression.LoverMode.Inventory.purchaseRecord = null;
            }
            persistent.StoryMode.CompleteFriendMode();
            LovePlusLoverActivityStatistics.InitializeNewRelationship(persistent.ScenarioState);
            LovePlusRenewalRomanticStatistics.InitializeNewRelationship(persistent.ScenarioState, girl);
            persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(persistent.ScenarioState);
            if (outing)
            {
                //Explicit map-history fixture, as in the live RTM outing QA;
                //not proof of from-zero map unlock or travel experience.
                var locationIndex = outingSpot.HasValue ? LovePlusFriendSpotHistoryTable.SpotIndices[outingSpot.Value] : -1;
                for (var i = 0; i < 112; i++)
                    persistent.ScenarioState.WriteNativeValue(0xa5f60100u + (uint)i,
                        1u | ((uint)(i == locationIndex ? outingExperience : 10) << 8));
            }
            prepareState?.Invoke(persistent.ScenarioState);
            var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                LovePlusStoryModeDemoContent.Create());
            host.InitializeLoverHome(observedTime: old);
            persistent.Save();
            var initial = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, persistent.Revision, storyMode: persistent.StoryMode);
            initial.progression.profile_confession_date = old.AddDays(-7).ToString("O");
            store.Save(persistent.SlotName, initial); Need(persistent.TryLoad(), "Initial profile-date fixture did not reload.");
            host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
            ConfirmAndSettle(persistent, host, directory, girl, old, now, outing, media, ignoreStudyCapacity,
                outingSpot: outingSpot, outingSlot: outingSlot);
        }

        private static void ConfirmAndSettle(LovePlusPersistentSession persistent, LovePlusStoryModeSession host,
            string directory, int girl, DateTime old, DateTime now, bool outing = false, bool media = false,
            bool ignoreStudyCapacity = true, bool balanceMediaAbility = false, int? schoolEventSlot = null,
            int? outingSpot = null, int outingSlot = 0)
        {
            var calendar = new LovePlusLoverCalendar(persistent.StoryMode.Profile, persistent.Progression.ProfileConfessionDate, girl);
            var resolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
            var day = host.LoverCurrentDay;
            var planner = new LovePlusLoverSchedulePlanningSession(persistent.Progression, persistent.ScenarioState, day,
                (state, plan) => Build(persistent, state, day, plan, calendar, resolver, ignoreStudyCapacity));
            for (var slot = 0; slot < 4; slot++)
            {
                var candidate = planner.Candidates[slot].Select((row, index) => new { row, index })
                    .Where(v => v.row.Event == null && v.row.Category >= 3 && v.row.Category < 19)
                    .OrderByDescending(v => balanceMediaAbility && v.row.Category == 4).FirstOrDefault();
                if (candidate != null) planner.Select(slot, candidate.index);
            }
            if (schoolEventSlot.HasValue)
            {
                var slot = schoolEventSlot.Value;
                Need(!day.Plan.IsSelectionLocked(slot), "The optional school event cannot replace a locked slot.");
                var candidate = planner.Candidates[slot].Select((row, index) => new { row, index })
                    .Single(v => v.row.Category == 0x1e && v.row.Event?.Subtype == 0x25);
                planner.Select(slot, candidate.index);
            }
            if (outing)
            {
                var spot = outingSpot ?? (media ? 10 : 9);
                var destination = LovePlusLoverOutingMap.Candidates(planner.State, old, outingSlot, calendar)
                    .Single(c => c.Spot == spot);
                var candidate = Enumerable.Range(0, planner.Candidates[outingSlot].Count)
                    .Single(i => planner.Candidates[outingSlot][i].Category == 2);
                planner.Select(outingSlot, candidate, destination.Variant, destination.Extra);
            }
            var costs = outing ? Enumerable.Range(0, 4).Select(slot => LovePlusLoverOutingMap.Cost(planner.Selection(slot))).ToArray() : null;
            Need(planner.TryCommit(costs, null, out _), "Actual ordinary plan did not commit.");
            host.ObserveLoverClock(now, (progression, state, current, slot, clock, recent) =>
                resolver.ResolveAction(progression, state, current, slot, clock, now, persistent.StoryMode.Profile, recent));
            persistent.Save();
            Need(persistent.TryLoad(), "Settled source did not reload.");
            var selectedDay = LovePlusLoverDiaryDay.Restore(persistent.StoryMode.LoverDiary.FindArchivedDay(old));
            Need(selectedDay != null && selectedDay.TryGetArchiveOwners(out _, out _, out _), "Offline settlement did not archive its day.");
            selectedDay.TryGetArchiveOwners(out var summaries, out var archive, out var indices);
            var index = outingSpot.HasValue
                ? selectedDay.Slot(outingSlot).archive_summary_index.GetValueOrDefault(ushort.MaxValue)
                : indices.First(i => LovePlusLoverDeferredEventSession.CanExecute(summaries.Get(i)));
            Need(indices.Contains(index) && LovePlusLoverDeferredEventSession.CanExecute(summaries.Get(index)),
                "The selected outing slot did not produce an actual deferred summary.");
            var entry = summaries.Get(index);
            var baseline = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, persistent.Revision,
                storyMode: persistent.StoryMode);
            using (var activity = new LovePlusLoverDeferredEventSession(baseline, selectedDay.CaptureSnapshot(), index, now, 0, 5, -1))
            {
                Need(activity.Historical && activity.RootToken != 0 && (entry.flags & 1) == 1,
                    "Actual deferred entry was not selected as historical.");
            }
            var bytes = File.ReadAllBytes(Path.Combine(directory, "save01.json"));
            File.WriteAllText(Path.Combine(directory, "receipt.json"), JsonConvert.SerializeObject(new {
                girl, outing, media, electronics = outingSpot == 105, outingSpot, outingSlot,
                date = old, homeClock = now, index, token = archive.CaptureSnapshot().events[entry.root.Value].token.ToString("x16"),
                flags = entry.flags, sourceSha256 = Hash(bytes),
                scope = (outing ? "Explicit post-guide relationship and map-history fixture; actual map candidate, tuple/cost confirmation, directory/refine selection, offline settlement and disk reload. No injected event token/completion bit, no from-zero map unlock/qualification, confession/tutorial or device claim." :
                    "Explicit completed relationship fixture; actual original directory and refine selection, ordinary confirmed plan, offline clock settlement and formal save/reload. No injected event token/eligibility/completion bit, no from-zero confession/tutorial or device claim.") }, Formatting.Indented));
        }
        private static IReadOnlyList<LovePlusLoverScheduleCandidate>[] Build(LovePlusPersistentSession persistent,
            ScenarioGameState state, LovePlusLoverDayState day, LovePlusLoverSchedulePlanState plan,
            LovePlusLoverCalendar calendar, LovePlusLoverScheduleEventResolver resolver, bool ignoreStudyCapacity = true)
        {
            (LovePlusLoverDreamConditionContext, ScenarioGameState) Conditions(DateTime time)
            {
                var query = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                var weather = LovePlusLoverWeatherResolver.TryApply(query, time, calendar.ForcedSunny(time));
                return (new LovePlusLoverDreamConditionContext(query, new LovePlusLoverDreamProgressionInput(
                    persistent.Progression, time, bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                    scenarioState: query, playerProfile: persistent.StoryMode.Profile, weatherAvailable: weather,
                    currentDay: day, calendarEnabled: true) { NativeClockTime = day.ObservedAt, IsFriendContext = false,
                        IgnoreFixedStudySessionCapacity = ignoreStudyCapacity }), query);
            }
            Need(calendar.TryIsDay(day.Date, 141, out var sportsDay), "Calendar query is unavailable.");
            return LovePlusLoverScheduleDirectory.Build(day.Date, calendar.ScheduleDayKind(day.Date),
                persistent.Progression.LoverMode.Appointments, plan.IsSelectionLocked,
                slot => new LovePlusLoverScheduleCandidate(plan.Record(slot).Category, plan.Record(slot).Event),
                (slot, time) => { var q = Conditions(time); return resolver.ResolveForced(time, q.Item1.Evaluate, null,
                    count => (int)state.NextRandom((uint)count), q.Item2.ReadBitFlag); },
                (slot, time, subtype) => { var q = Conditions(time); return resolver.ResolveOptional(time, subtype, q.Item1.Evaluate, null,
                    count => (int)state.NextRandom((uint)count), q.Item2.ReadBitFlag); }, sportsDay, calendar.SchoolCalendarClass(day.Date));
        }
        private static string Hash(byte[] bytes) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
