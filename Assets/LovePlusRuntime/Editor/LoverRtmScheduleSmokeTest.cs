using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverRtmScheduleSmokeTest
    {
        private sealed class NativeFixture
        {
            public int[] category_by_subtype;
            public int[] slot_by_hour;
            public int[] hour_by_slot;
        }

        public static void RunFromCommandLine()
        {
            var fixture = JsonConvert.DeserializeObject<NativeFixture>(File.ReadAllText(
                Path.Combine(Application.dataPath, "../tools/data/lover_schedule_native.json")));
            for (var i = 0; i < 256; i++) Require(LovePlusLoverScheduleDirectory.CategoryForSubtype((byte)i) == fixture.category_by_subtype[i], "subtype " + i);
            var date = new DateTime(2026, 10, 24);
            for (var i = 0; i < 24; i++) Require(LovePlusLoverScheduleDirectory.SlotAt(date.AddHours(i)) == fixture.slot_by_hour[i], "hour " + i);
            for (var i = 0; i < 4; i++) Require(LovePlusLoverScheduleDirectory.SlotTime(date.AddMinutes(59), i) == date.AddHours(fixture.hour_by_slot[i]), "slot " + i);

            var appointments = new LovePlusLoverAppointmentState();
            appointments.BeginDraft(0);
            appointments.SelectDate(date.AddHours(8)); appointments.SelectSpot(201); appointments.CommitDraft(false);
            var calls = new List<string>();
            var current = new LovePlusLoverScheduleCandidate(7, new LovePlusLoverScheduleEvent(3, 5, 123, date));
            var directory = LovePlusLoverScheduleDirectory.Build(date, 6, appointments,
                slot => slot < 2, slot => current,
                (slot, time) => { calls.Add("forced" + slot); return slot == 2 ? new LovePlusLoverScheduleEvent(3, 7, 456, time) : null; },
                (slot, time, subtype) => { calls.Add("optional" + subtype); return new LovePlusLoverScheduleEvent(3, subtype, 789, time); }, false, 0);
            Require(directory[0].Count == 1 && directory[0][0].Category == 24, "appointment precedes fixed slot");
            Require(directory[0][0].Event.Token == 0 && directory[0][0].Event.Subtype == 1, "date descriptor is not a fixed script");
            Require(directory[1].Single() == current, "settled action preserved");
            Require(directory[2].Single().Category == 28, "forced event replaces ordinary actions");
            Require(directory[3].Select(row => row.Category).SequenceEqual(new byte[] { 30, 3, 4, 5, 6, 2, 20, 34 }), "optional order");
            Require(calls.SequenceEqual(new[] { "forced2", "forced3", "optional17", "optional32", "optional37" }), "resolver order/short-circuit");
            Require(LovePlusLoverScheduleDirectory.TransformCategory(11, DayOfWeek.Monday, true, 0) == 18, "calendar replacement");
            Require(LovePlusLoverScheduleDirectory.TransformCategory(12, DayOfWeek.Friday, false, 4) == 15, "Friday replacement");
            Require(LovePlusLoverScheduleDirectory.TransformCategory(13, DayOfWeek.Wednesday, false, 3) == 16, "Wednesday replacement");
            Require(LovePlusLoverScheduleDirectory.TransformCategory(14, DayOfWeek.Monday, false, 2) == 17, "Monday replacement");
            VerifyMyroomDebugCopies();
            Debug.Log("LOVEPLUS_RTM_SCHEDULE_DIRECTORY_OK: 284 native helper cases; appointment/fixed/forced/ordinary precedence");
        }

        public static void RunMyroomDebugCopiesFromCommandLine() => VerifyMyroomDebugCopies();

        private static void VerifyMyroomDebugCopies()
        {
            var root = Path.Combine(Application.temporaryCachePath, "LovePlusDebugCopyTest-" + Guid.NewGuid().ToString("N"));
            var liveRoot = Path.Combine(root, "live");
            try
            {
                var clock = new DateTime(2026, 11, 20, 20, 0, 0);
                var liveStore = new LovePlusJsonSaveStore(liveRoot);
                var live = new LovePlusPersistentSession(liveStore, localNowProvider: () => clock);
                live.Progression.LoverMode.CompleteConfession(0, live.Progression.Relationship(0), live.Progression.Calendar.OriginalDate);
                var document = LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, 1,
                    DateTimeOffset.UnixEpoch, live.StoryMode);
                document.progression.profile_confession_date = clock.AddDays(-7).ToString("O");
                document.story_mode.opening_completed = true;
                document.story_mode.phase = (int)LovePlusStoryModePhase.LoverHome;
                var day = LovePlusLoverDayState.CreateFreshClock(clock).CaptureSnapshot();
                day.elapsed_days = 7;
                day.previous_grades[0] = 1;
                day.previous_categories[0] = 3;
                day.plan.slots[0].event_processed = 1;
                day.plan.slots[0].grade = day.grades[0] = 2;
                day.plan.slots[0].category = day.categories[0] = 12;
                document.story_mode.lover_current_day = day;
                document.story_mode.lover_current_diary = LovePlusLoverDiaryDay.Create(clock).CaptureSnapshot();
                document.story_mode.lover_diary = Array.Empty<LovePlusLoverDiaryDaySnapshot>();
                document.story_mode.lover_diary_separated = true;
                liveStore.Save(live.SlotName, document);
                Require(live.TryLoad(), "settled-day debug fixture loads");
                var livePath = Path.Combine(liveRoot, live.SlotName + ".json");
                var liveBytes = File.ReadAllBytes(livePath);
                var liveDay = JsonConvert.SerializeObject(live.StoryMode.LoverCurrentDay.CaptureSnapshot());

                foreach (var girl in new int?[] { null, 0, 2 })
                {
                    var debugStore = new LovePlusJsonSaveStore(Path.Combine(root, girl?.ToString() ?? "camera"));
                    var copy = live.CreateMyroomDebugTestCopy(debugStore, girl);
                    var copiedDay = copy.StoryMode.LoverCurrentDay;
                    Require(copiedDay.IsEmpty && copiedDay.Plan?.ActiveSlot == 4, "debug copy starts with a fresh day plan");
                    var snapshot = copiedDay.CaptureSnapshot();
                    Require(snapshot.date == day.date && snapshot.observed_at == day.observed_at &&
                        snapshot.calendar_observed_at == day.calendar_observed_at && snapshot.elapsed_days == day.elapsed_days &&
                        snapshot.previous_grades.SequenceEqual(day.previous_grades) && snapshot.previous_categories.SequenceEqual(day.previous_categories),
                        "debug copy preserves the observed clock and previous day's outcomes");
                    Require(copy.Progression.LoverMode.GirlId == (girl ?? 0), "debug copy selects the requested heroine");
                    Require(copy.Progression.FriendMode.LoverGirlId == -1,
                        "debug copy preserves the absence of a completed Friend Mode record");
                }

                Require(liveBytes.SequenceEqual(File.ReadAllBytes(livePath)) &&
                    liveDay == JsonConvert.SerializeObject(live.StoryMode.LoverCurrentDay.CaptureSnapshot()) &&
                    live.Progression.LoverMode.GirlId == 0, "debug copies leave the live slot and session intact");

                document.progression.friend_mode.phase = (int)LovePlusFriendModePhase.Completed;
                document.progression.friend_mode.lover_girl_id = 0;
                liveStore.Save(live.SlotName, document);
                Require(live.TryLoad(), "settled-day fixture with completed Friend Mode loads");
                var completedCopy = live.CreateMyroomDebugTestCopy(new LovePlusJsonSaveStore(Path.Combine(root, "completed")), 2);
                Require(completedCopy.Progression.LoverMode.GirlId == 2 && completedCopy.Progression.FriendMode.LoverGirlId == 2,
                    "debug copy keeps a completed Friend Mode record consistent with the selected heroine");

                // Issue #25 regression: depleted Action Points (0), executed main date today (status 6),
                // and unfinished sleep on the live slot must not prevent preparing the temporary debug copy's classroom event.
                document.progression.player_active = new LovePlusPlayerActiveSnapshot
                {
                    schema = 1, current = 0, base_maximum = 30, relationship_bonus = 4
                };
                document.progression.lover_mode.appointments = new LovePlusLoverAppointmentSnapshot
                {
                    schema = 1,
                    draft_kind = -1,
                    draft = new LovePlusLoverAppointmentRecordSnapshot { spot = -1, status = 0, native_empty_date_known = true },
                    records = new[]
                    {
                        new LovePlusLoverAppointmentRecordSnapshot { date = clock.Date.AddHours(10).ToString("O"), spot = 201, status = 6, native_empty_date_known = false },
                        new LovePlusLoverAppointmentRecordSnapshot { spot = -1, status = 0, native_empty_date_known = true },
                        new LovePlusLoverAppointmentRecordSnapshot { spot = -1, status = 0, native_empty_date_known = true },
                        new LovePlusLoverAppointmentRecordSnapshot { spot = -1, status = 0, native_empty_date_known = true },
                    }
                };
                liveStore.Save(live.SlotName, document);
                Require(live.TryLoad(), "depleted-active + executed-date debug fixture loads");
                var cameraCopy = live.CreateMyroomDebugTestCopy(new LovePlusJsonSaveStore(Path.Combine(root, "camera-issue25")));
                Require(cameraCopy.Progression.PlayerActive.Effective >= LovePlusLoverSchedulePlanState.OrdinaryCost(12),
                    "debug copy replenishes Action Points for classroom test");
                Require(!cameraCopy.Progression.LoverMode.Appointments.TryGetExecutedMainDateAction(clock.Date, out _, out _),
                    "debug copy clears executed main-date lock on copied day");
                Require(live.Progression.PlayerActive.Effective == 0 &&
                    live.Progression.LoverMode.Appointments.TryGetExecutedMainDateAction(clock.Date, out _, out _),
                    "live slot retains 0 Action Points and executed main-date record");
                var planner = new LovePlusLoverSchedulePlanningSession(cameraCopy.Progression, cameraCopy.ScenarioState,
                    cameraCopy.StoryMode.LoverCurrentDay, (_, __) => new IReadOnlyList<LovePlusLoverScheduleCandidate>[]
                    {
                        new[] { new LovePlusLoverScheduleCandidate(12) }, new[] { new LovePlusLoverScheduleCandidate(0) },
                        new[] { new LovePlusLoverScheduleCandidate(0) }, new[] { new LovePlusLoverScheduleCandidate(0) }
                    });
                var normalAction = new LovePlusNormalActionDefinition("debug-classroom", "Debug Classroom",
                    new LovePlusScheduleAction(0x0c), Array.Empty<int>(), new[] { 0, 1, 2, 3 },
                    new[] { 100, 0, 0, 0, 0 },
                    Enumerable.Range(0, 5).Select(_ => (IReadOnlyList<int>)new[] { 0, 0, 0, 0 }).ToArray(),
                    0, 0, LovePlusStoryContentStatus.Verified, "Issue #25 debug copy schedule fixture", null);
                var session = new LovePlusStoryModeSession(cameraCopy.Progression, cameraCopy.ScenarioState,
                    cameraCopy.StoryMode, new LovePlusScheduleContent(
                        new[] { normalAction },
                        Array.Empty<LovePlusStoryEventCondition>()));
                Require(planner.TryCommit(null, null, out _) &&
                    session.TryBeginDueLoverAction(cameraCopy.StoryMode.LoverCurrentDay.Date.AddHours(10),
                        (_, __, ___, time) => new LovePlusLoverScheduleEvent(3, 1, 0x1400610000000000ul, time),
                        out var selectedClassroom, out _) && selectedClassroom != null,
                    "Issue #25 classroom schedule preparation must succeed on depleted/post-date live slot");
                Debug.Log("LOVEPLUS_MYROOM_DEBUG_COPY_OK: camera and interaction copies after a settled action");
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }
        }

        // Audits actual initialized owners separately from the controlled
        // directory ordering test. Unsupported predicates remain failures.
        public static void AuditLiveOwnersFromCommandLine()
        {
            var collector = LovePlusLoverSleepEventResolver.LoadFromResources();
            var resolver = new LovePlusLoverScheduleEventResolver(collector);
            var failures = new HashSet<string>();
            var count = 0;
            for (var girl = 0; girl < 3; girl++)
            for (var month = 1; month <= 12; month++)
            for (var slot = 0; slot < 4; slot++)
            {
                var date = LovePlusLoverScheduleDirectory.SlotTime(new DateTime(2026, month, 16), slot);
                var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                    date.Year, date.Month, date.Day, LovePlusOriginalCalendarDateSeed.Id));
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                var profileDocument = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 0);
                profileDocument.progression.profile_confession_date = date.AddDays(-1).ToString("O");
                progression = LovePlusSaveCodec.Restore(profileDocument).Progression;
                var state = new ScenarioGameState();
                new LovePlusPlayerAbilityState(state).InitializeOriginalDefaults();
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
                var input = new LovePlusLoverDreamProgressionInput(progression, date,
                    bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                    scenarioState: state, playerProfile: LovePlusPlayerProfile.CreateDefault(),
                    currentDay: LovePlusLoverDayState.CreateFreshClock(date), calendarEnabled: true)
                { IsFriendContext = false, IgnoreFixedStudySessionCapacity = true };
                var context = new LovePlusLoverDreamConditionContext(state, input);
                var operations = new Func<LovePlusLoverScheduleEvent>[]
                {
                    () => resolver.ResolveForced(date, context.Evaluate, null, bound => (int)state.NextRandom((uint)bound)),
                    () => resolver.ResolveOptional(date, 0x11, context.Evaluate, null, bound => (int)state.NextRandom((uint)bound)),
                    () => resolver.ResolveOptional(date, 0x20, context.Evaluate, null, bound => (int)state.NextRandom((uint)bound)),
                    () => resolver.ResolveOptional(date, 0x25, context.Evaluate, null, bound => (int)state.NextRandom((uint)bound))
                };
                foreach (var operation in operations)
                {
                    try { operation(); count++; }
                    catch (NotSupportedException exception) { failures.Add(exception.Message); }
                }
            }
            foreach (var failure in failures) Debug.LogError("LOVEPLUS_RTM_OWNER_GAP: " + failure);
            if (failures.Count > 0) throw new InvalidOperationException("RTM live owner queries incomplete: " + string.Join("; ", failures));
            Debug.Log("LOVEPLUS_RTM_LIVE_OWNER_OK: " + count + " queries");
        }

        private static void Require(bool condition, string detail)
        { if (!condition) throw new InvalidOperationException("RTM directory: " + detail); }
    }
}
