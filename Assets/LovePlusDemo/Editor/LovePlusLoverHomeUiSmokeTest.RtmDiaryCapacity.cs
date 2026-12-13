using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private sealed class RtmCapacityInput
        {
            public LovePlusLoverDiaryDaySnapshot Diary;
            public DateTime ActualObservation;
        }
        private static string rtmDiaryCapacityKind;
        private static byte rtmDiaryCapacityWriter;
        private static bool rtmDiaryCapacityInstalled, rtmDiaryCapacitySourceIndependent;
        private static int rtmDiaryCapacityCompleted;
        private static readonly Dictionary<int, RtmCapacityInput> rtmDiaryCapacityInputs = new Dictionary<int, RtmCapacityInput>();
        private static readonly HashSet<int> rtmDiaryCapacityVerifiedSlots = new HashSet<int>();
        private static readonly List<object> rtmDiaryCapacityResults = new List<object>();
        private static object RtmDiaryCapacityReport => new
        {
            enabled = testRtmOuting && rtmDiaryCapacityKind != null,
            kind = rtmDiaryCapacityKind, writer = rtmDiaryCapacityWriter,
            rtmDiaryCapacityInstalled, rtmDiaryCapacitySourceIndependent, rtmDiaryCapacityCompleted,
            results = rtmDiaryCapacityResults,
            scope = "Complete-container capacity fixture at real stage154 Confirm boundary; existing map cancel/preview occurs before this population. Only independent Diary recording owners change; actual planner/RNG/Active/inventory/clock/results remain untouched. Actual confirm, due selection, original VM, business and SaveCompletedLoverAction/disk reload continue. Declined recording is not counted as a playable archive."
        };

        private static void ResetRtmDiaryCapacityProof()
        {
            rtmDiaryCapacityKind = Environment.GetEnvironmentVariable("LOVEPLUS_RTM_OUTING_DIARY_CAPACITY");
            if (string.IsNullOrWhiteSpace(rtmDiaryCapacityKind)) rtmDiaryCapacityKind = null;
            Require(rtmDiaryCapacityKind == null || new[] { "day18", "events192", "summaries20-locked" }.Contains(rtmDiaryCapacityKind),
                "LOVEPLUS_RTM_OUTING_DIARY_CAPACITY requires day18, events192 or summaries20-locked.");
            var rawWriter = Environment.GetEnvironmentVariable("LOVEPLUS_RTM_OUTING_DIARY_WRITER");
            rtmDiaryCapacityWriter = 0;
            if (!string.IsNullOrWhiteSpace(rawWriter))
            {
                Require(byte.TryParse(rawWriter, out var writer) && writer <= 1,
                    "LOVEPLUS_RTM_OUTING_DIARY_WRITER requires0 or1.");
                rtmDiaryCapacityWriter = writer;
            }
            rtmDiaryCapacityInstalled = rtmDiaryCapacitySourceIndependent = false; rtmDiaryCapacityCompleted = 0;
            rtmDiaryCapacityInputs.Clear(); rtmDiaryCapacityVerifiedSlots.Clear(); rtmDiaryCapacityResults.Clear();
        }

        //Before the real Confirm pointer. Its normal TryCommit/save/ShowHome
        //then selects the due action and owns the full script checkpoint.
        private static void PrepareRtmDiaryCapacityBeforeConfirm(LovePlusPersistentSession live)
        {
            if (rtmDiaryCapacityKind == null) return;
            Require(testRtmOuting && live.CanSave && !live.HasScheduledEventCheckpoint &&
                Get<LovePlusStoryModeSession>("storyModeSession").IsExecutingLoverAction == false &&
                Get<LovePlusLoverSchedulePlanningSession>("loverPlanningSession")?.IsCommitted == false,
                "RTM capacity must be prepared before real plan confirmation/due execution.");
            var current = live.StoryMode.LoverDiary?.Current;
            Require(current != null && current.Date == rtmOutingNow.Date && current.TryGetArchiveOwners(out _, out _, out _),
                "RTM source has no complete same-day recording owners.");
            if (!rtmDiaryCapacityInstalled)
            {
                var original = current.CaptureSnapshot(); var source = JsonConvert.SerializeObject(original);
                var nonDiary = RtmCapacityNonDiary(live);
                var prepared = LoverDiaryCapacitySmokeTest.CreateDiary(rtmDiaryCapacityKind, rtmDiaryCapacityWriter,
                    current.Date, original.native_flags).CaptureCurrentSnapshot();
                prepared.slots = original.slots; prepared.events = original.events;
                prepared.native_observed_clock = original.native_observed_clock;
                var context = LovePlusLoverDiaryContextSnapshot.Capture(live.StoryMode.Profile, live.Progression, live.ScenarioState);
                foreach (var row in prepared.archive_summaries.entries.Where(entry => entry.used == 1))
                {
                    row.context = JsonConvert.DeserializeObject<LovePlusLoverDiaryContextSnapshot>(JsonConvert.SerializeObject(context));
                    row.record_30 = context.summary_record_30;
                }
                var fixture = LovePlusLoverDiaryArchive.Restore(live.StoryMode.LoverDiary.CaptureArchivedSnapshot(), prepared);
                Require(source == JsonConvert.SerializeObject(current.CaptureSnapshot()),
                    "Building a capacity copy mutated its real Diary source.");
                Require(fixture.Current.TryGetArchiveOwners(out _, out _, out _), "RTM fixture introduced an unavailable owner.");
                typeof(LovePlusStoryModeState).GetMethod("CommitLoverDiary", Private).Invoke(live.StoryMode, new object[] { fixture });
                Require(nonDiary == RtmCapacityNonDiary(live),
                    "Capacity preparation changed actual planner/day, RNG, Active, wallet, inventory or progression.");
                live.Save(); //Explicit pre-action QA fixture, no event/result yet.
                rtmDiaryCapacityInstalled = rtmDiaryCapacitySourceIndependent = true;
            }
            current = live.StoryMode.LoverDiary.Current;
            Require(current.TryGetArchiveOwners(out var summaries, out var archive, out var indices),
                "RTM fixture lost source owners before actual Confirm.");
            var manager = summaries.CaptureSnapshot(); var typed = archive.CaptureSnapshot();
            Require(rtmDiaryCapacityKind == "day18" ? indices.Length == 18 : rtmDiaryCapacityKind == "events192"
                ? typed.events.All(entry => entry.used != 0)
                : manager.count == 20 && manager.entries.All(entry => entry.locked == 1),
                "Actual source recording capacity is not full before Confirm.");
            rtmDiaryCapacityInputs[rtmOutingSlot] = new RtmCapacityInput
            {
                Diary = current.CaptureSnapshot(), ActualObservation = rtmOutingNow
            };
            File.WriteAllText(Path.Combine(output, "rtm-capacity-before-slot-" + rtmOutingSlot + ".json"),
                LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState,
                    live.Revision, DateTimeOffset.UnixEpoch, live.StoryMode)));
        }

        //Return true only for this explicit capacity mode. Normal QA retains
        //all existing positive root/word/reader assertions unchanged.
        private static bool TryVerifyRtmDiaryCapacityArchive(LovePlusPersistentSession stored, int planSlot)
        {
            if (!testRtmOuting || rtmDiaryCapacityKind == null) return false;
            Require(rtmDiaryCapacityInstalled, "RTM capacity completed before fixture installation.");
            Require(rtmDiaryCapacityInputs.TryGetValue(planSlot, out var input),
                "RTM capacity completed without its actual pre-Confirm fixture.");
            var beforeRead = OrdinaryArchiveFingerprint(stored);
            var day = stored.StoryMode.LoverDiary.Current;
            Require(day != null && day.TryGetArchiveOwners(out _, out _, out _),
                "Completed capacity action lost its real daily owners.");
            Require(day.TryGetArchiveOwners(out var summaries, out var archive, out var indices),
                "Completed capacity action lost its typed/summary bank.");
            var actual = day.CaptureSnapshot(); var source = input.Diary;
            Require(indices.SequenceEqual(source.archive_summary_indices) &&
                JsonConvert.SerializeObject(summaries.CaptureSnapshot()) == JsonConvert.SerializeObject(source.archive_summaries) &&
                JsonConvert.SerializeObject(actual.events) == JsonConvert.SerializeObject(source.events),
                "Declined RTM capture fabricated a summary or legacy event projection.");
            var plan = stored.StoryMode.LoverCurrentDay.Plan;
            var selected = plan.Record(planSlot).Event;
            Require(selected != null && selected.Type == 3 && selected.Token != 0 && plan.Record(planSlot).EventProcessed != 0 &&
                !stored.HasScheduledEventCheckpoint && stored.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                "Original Type3 did not complete its actual VM and SaveCompletedLoverAction boundary.");
            var nativeSlot = LovePlusLoverScheduleDirectory.SlotAt(selected.Date);
            Require(nativeSlot < 4, "This actual Outing source did not select a normal original clock slot.");
            var result = day.Slot(nativeSlot); var executed = plan.Record(nativeSlot);
            Require(result.category == executed.Category && result.grade == executed.Grade &&
                result.archive_summary_index == ushort.MaxValue && result.event_index == ushort.MaxValue && result.present == 0,
                "Capacity declined the summary but lost the actual EventClock category/grade/FFFF/present0 write.");
            foreach (var other in Enumerable.Range(0, 4).Where(slot => slot != nativeSlot))
                Require(JsonConvert.SerializeObject(actual.slots[other]) == JsonConvert.SerializeObject(source.slots[other]),
                    "Type3 capacity wrote a different Diary clock slot.");
            Require(actual.native_flags == 1 && actual.native_observed_clock == LovePlusLoverArchiveSummaryState.EncodeClock(
                    LovePlusLoverArchiveSummaryState.NormalizeObservedHour(input.ActualObservation)),
                "Actual completed Type3 failed to establish its own recording flags/observed clock.");
            Require(beforeRead == OrdinaryArchiveFingerprint(stored), "Capacity verification mutated its stored source.");
            Require(rtmDiaryCapacityVerifiedSlots.Add(planSlot), "One actual capacity action was counted twice.");
            rtmDiaryCapacityCompleted++;
            var typed = archive.CaptureSnapshot();
            var report = new
            {
                planSlot, nativeSlot, token = selected.Token.ToString("x16"), eventClock = selected.Date,
                observation = input.ActualObservation, selected.Subtype, result.category, result.grade,
                result.archive_summary_index, result.event_index, result.present,
                actual.native_flags, actual.native_observed_clock, indices,
                typedEvents = typed.events.Count(entry => entry.used != 0),
                typedWords = typed.words.Count(word => word.sequence != ushort.MaxValue),
                wallet = stored.Progression.LoverMode.Wallet.balance,
                active = stored.Progression.PlayerActive.Current,
                scope = "Actual completed Outing/shop saved and independently reloaded. No new replay; original retained writer/payload may still change. Existing purchase and exact cost/inventory checks run unchanged."
            };
            rtmDiaryCapacityResults.Add(report);
            File.WriteAllText(Path.Combine(output, "rtm-capacity-after-slot-" + planSlot + ".json"), JsonConvert.SerializeObject(report, Formatting.Indented));
            return true;
        }

        private static string RtmCapacityNonDiary(LovePlusPersistentSession live)
        {
            var snapshot = JObject.Parse(JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState,
                0, DateTimeOffset.UnixEpoch, live.StoryMode)));
            ((JObject)snapshot["story_mode"]).Remove("lover_current_diary");
            return snapshot.ToString(Formatting.None);
        }
    }
}
