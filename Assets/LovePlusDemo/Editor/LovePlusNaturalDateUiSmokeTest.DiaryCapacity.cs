using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        private static string diaryCapacityKind, diaryCapacityEntry, diaryCapacitySummaries, diaryCapacitySlots, diaryCapacityEvents;
        private static string diaryCapacityCompleted;
        private static byte diaryCapacityWriter;
        private static byte? diaryCapacityNativeFlags;
        private static ushort[] diaryCapacityIndices;
        private static short diaryCapacityTotalBefore, diaryCapacityOrdinaryBefore;
        private static bool diaryCapacityInstalled, diaryCapacityCancelled, diaryCapacityReturned, diaryCapacityReloaded;
        private static readonly List<object> diaryCapacityEntries = new List<object>();
        private static readonly HashSet<LovePlusLoverDateSession> diaryCapacityObserved = new HashSet<LovePlusLoverDateSession>();
        private static object DiaryCapacityReport => new
        {
            kind = diaryCapacityKind, writer = diaryCapacityWriter, initialNativeFlags = diaryCapacityNativeFlags,
            diaryCapacityInstalled, diaryCapacityCancelled, diaryCapacityReturned, diaryCapacityReloaded,
            diaryCapacityTotalBefore, diaryCapacityOrdinaryBefore, diaryCapacityEntries,
            scope = "Explicit complete-container capacity fixture installed at idle Home after real invitation/reload and calendar preflight, immediately before the actual Date button. Old manager/pool population is structural QA input, not naturally played history. Actual button, preparation cancel/re-entry, original stage/interaction/gift and complete return/disk reload run unchanged; no stage/END/native-result injection."
        };

        private static void ResetDiaryCapacityProof()
        {
            diaryCapacityKind = Environment.GetEnvironmentVariable("LOVEPLUS_NATURAL_DATE_DIARY_CAPACITY");
            if (string.IsNullOrWhiteSpace(diaryCapacityKind)) diaryCapacityKind = null;
            Require(diaryCapacityKind == null || new[] { "day18", "events192", "summaries20-locked" }.Contains(diaryCapacityKind),
                "LOVEPLUS_NATURAL_DATE_DIARY_CAPACITY requires day18, events192 or summaries20-locked.");
            diaryCapacityWriter = (byte)ReadFixtureInteger("LOVEPLUS_NATURAL_DATE_DIARY_WRITER", 0, 0, 1);
            diaryCapacityInstalled = diaryCapacityCancelled = diaryCapacityReturned = diaryCapacityReloaded = false;
            diaryCapacityEntry = diaryCapacitySummaries = diaryCapacitySlots = diaryCapacityEvents = diaryCapacityCompleted = null;
            diaryCapacityIndices = null; diaryCapacityNativeFlags = null; diaryCapacityEntries.Clear(); diaryCapacityObserved.Clear();
        }

        //Called only after the Home native Date action is genuinely available,
        //and before its pointer click. BeginArchive happens later in the first
        //loaded Date VM; injecting on first QA session observation is too late.
        private static void PrepareDiaryCapacityBeforeDateButton(LovePlusPersistentSession live)
        {
            if (diaryCapacityKind == null) return;
            Require(fixtureDateType == 0 && (!phoneAppointment || phoneAppointmentCompleted),
                "This proof requires an ordinary date and, when selected, the completed actual phone invitation.");
            Require(live.CanSave && !live.HasScheduledEventCheckpoint &&
                Get<LovePlusLoverDateSession>("loverDateSession") == null,
                "Capacity fixture may only be installed before the actual Date transaction starts.");
            var current = live.StoryMode.LoverDiary?.Current;
            Require(current != null && current.Date == fixtureExecution.Date &&
                current.TryGetArchiveOwners(out _, out _, out _), "The real same-day Home Diary is unavailable.");
            if (!diaryCapacityInstalled)
            {
                var nonDiary = CapacityNonDiary(live);
                var original = current.CaptureSnapshot();
                //Keep the original business/projection data. Only independent
                //recording-capacity owners are explicit fixture population.
                var prepared = LoverDiaryCapacitySmokeTest.CreateDiary(diaryCapacityKind, diaryCapacityWriter,
                    current.Date, original.native_flags).CaptureCurrentSnapshot();
                prepared.events = original.events; prepared.slots = original.slots;
                prepared.native_observed_clock = original.native_observed_clock;
                var context = LovePlusLoverDiaryContextSnapshot.Capture(live.StoryMode.Profile,
                    live.Progression, live.ScenarioState);
                foreach (var summary in prepared.archive_summaries.entries.Where(entry => entry.used == 1))
                {
                    summary.context = JsonConvert.DeserializeObject<LovePlusLoverDiaryContextSnapshot>(JsonConvert.SerializeObject(context));
                    summary.record_30 = context.summary_record_30;
                }
                var diary = LovePlusLoverDiaryArchive.Restore(live.StoryMode.LoverDiary.CaptureArchivedSnapshot(), prepared);
                Require(diary.Current.TryGetArchiveOwners(out _, out _, out _), "Capacity fixture introduced a missing owner.");
                typeof(LovePlusStoryModeState).GetMethod("CommitLoverDiary", Private)
                    .Invoke(live.StoryMode, new object[] { diary });
                Require(nonDiary == CapacityNonDiary(live),
                    "Capacity fixture changed appointment, rewards, RNG, player or a non-Diary owner.");
                live.Save(); //Explicit QA fixture save before normal production entry.
                diaryCapacityInstalled = true;
                CaptureDiaryCapacityViews("capacity-before-entry");
            }
            current = live.StoryMode.LoverDiary.Current;
            Require(current.TryGetArchiveOwners(out var summaries, out var archive, out var indices),
                "Capacity fixture lost complete source owners before entry.");
            var snapshot = current.CaptureSnapshot();
            Require(diaryCapacityKind == "day18" ? indices.Length == 18 : diaryCapacityKind == "events192"
                ? archive.CaptureSnapshot().events.All(entry => entry.used != 0)
                : summaries.CaptureSnapshot().count == 20 && summaries.CaptureSnapshot().entries.All(entry => entry.locked == 1),
                "The requested recording capacity was not actually full at Date entry.");
            diaryCapacityEntry = JsonConvert.SerializeObject(snapshot);
            diaryCapacitySummaries = JsonConvert.SerializeObject(snapshot.archive_summaries);
            diaryCapacitySlots = JsonConvert.SerializeObject(snapshot.slots);
            diaryCapacityEvents = JsonConvert.SerializeObject(snapshot.events);
            diaryCapacityIndices = indices; diaryCapacityNativeFlags = snapshot.native_flags;
            var statistics = new LovePlusLoverStatisticsState(live.ScenarioState);
            Require(statistics.TryReadDateStartCounter(0, out diaryCapacityTotalBefore, out _) &&
                statistics.TryReadDateStartCounter(1, out diaryCapacityOrdinaryBefore, out _),
                "Actual initial Date counters are unavailable.");
            File.WriteAllText(Path.Combine(output, "capacity-source-before-phase-" + phase + ".json"),
                LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState,
                    live.Revision, DateTimeOffset.UnixEpoch, live.StoryMode)));
        }

        private static void ObserveDiaryCapacityDate(LovePlusPersistentSession live, LovePlusLoverDateSession session)
        {
            if (diaryCapacityKind == null || session.Archive == null || session.ReturnCompleted) return;
            Require(JsonConvert.SerializeObject(live.StoryMode.LoverDiary.CaptureCurrentSnapshot()) == diaryCapacityEntry,
                "Date capacity writer leaked its private Diary into live state before return.");
            if (!diaryCapacityObserved.Add(session)) return;
            Require(session.Archive.HasDailyArchive && !session.Archive.HasPublishedDailySummary,
                "A capacity failure discarded its actual Daily owner or published before END.");
            var root = (ushort)typeof(LovePlusLoverDateArchiveCapture).GetField("dailyRoot", Private).GetValue(session.Archive);
            Require(diaryCapacityKind == "summaries20-locked" ? root != ushort.MaxValue : root == ushort.MaxValue,
                "Date entry reserved a root inconsistent with its actual initial capacity.");
            diaryCapacityEntries.Add(new { phase, root, session.Entry.ExecutedAt, completed = session.CompletedStages,
                session.Archive.HasDailyArchive, session.Archive.HasPublishedDailySummary });
        }

        private static void VerifyCancelledDiaryCapacity(LovePlusPersistentSession live)
        {
            if (diaryCapacityKind == null) return;
            Require(diaryCapacityInstalled && JsonConvert.SerializeObject(live.StoryMode.LoverDiary.CaptureCurrentSnapshot()) == diaryCapacityEntry,
                "Cancelled Date left capacity writer changes in its persistent Diary.");
            var statistics = new LovePlusLoverStatisticsState(live.ScenarioState);
            Require(statistics.TryReadDateStartCounter(0, out var total, out _) && total == diaryCapacityTotalBefore,
                "Cancelled Date capacity proof committed Date statistics.");
            diaryCapacityCancelled = true;
        }

        private static void VerifyReturnedDiaryCapacity(LovePlusPersistentSession live)
        {
            if (diaryCapacityKind == null) return;
            Require(diaryCapacityInstalled && diaryCapacityCancelled && activeDate.ReturnCompleted && activeDate.AtReturnBoundary &&
                activeDate.Archive.HasDailyArchive && !activeDate.Archive.HasPublishedDailySummary &&
                activeDate.Archive.CompletedDiary != null,
                "Recording capacity blocked Date return or falsely advertised a completed replay.");
            var snapshot = live.StoryMode.LoverDiary.CaptureCurrentSnapshot();
            Require(snapshot.archive_summary_indices.SequenceEqual(diaryCapacityIndices) &&
                JsonConvert.SerializeObject(snapshot.archive_summaries) == diaryCapacitySummaries &&
                JsonConvert.SerializeObject(snapshot.slots) == diaryCapacitySlots &&
                JsonConvert.SerializeObject(snapshot.events) == diaryCapacityEvents && snapshot.native_flags == diaryCapacityNativeFlags &&
                snapshot.native_observed_clock == LovePlusLoverArchiveSummaryState.EncodeClock(
                    LovePlusLoverArchiveSummaryState.NormalizeObservedHour(fixtureExecution)),
                "Full Date recording fabricated a summary/slot or rewrote existing manager records.");
            var statistics = new LovePlusLoverStatisticsState(live.ScenarioState);
            Require(statistics.TryReadLatestDateResult(out var grade), "Actual completed Date grade is unavailable.");
            Require(statistics.TryReadDateStartCounter(0, out var total, out var previous), "Actual total Date counter is unavailable.");
            Require(statistics.TryReadDateStartCounter(1, out var ordinary, out var previousOrdinary), "Actual ordinary Date counter is unavailable.");
            Require(grade == activeDate.Evaluation.Grade &&
                total == Math.Min(short.MaxValue, diaryCapacityTotalBefore + 1) && previous == diaryCapacityTotalBefore &&
                ordinary == Math.Min(short.MaxValue, diaryCapacityOrdinaryBefore + 1) && previousOrdinary == diaryCapacityOrdinaryBefore &&
                live.Progression.LoverMode.Appointments.Record(0).Status == 6,
                "Full recording capacity rolled back Date evaluation, actual counters or appointment settlement.");
            Require(live.Progression.LoverMode.Inventory.TryReadSecondaryOwned(FixtureGift, out var given) && given,
                "Capacity Date did not preserve actual gift ownership.");
            Require(live.Progression.LoverMode.Inventory.TryReadGivenDate(FixtureGift, out var giftAt) && giftAt.HasValue,
                "Capacity Date did not preserve the actual selected gift reward/history.");
            diaryCapacityCompleted = JsonConvert.SerializeObject(snapshot); diaryCapacityReturned = true;
            var typed = snapshot.typed_archive;
            File.WriteAllText(Path.Combine(output, "capacity-return.json"), JsonConvert.SerializeObject(new
            {
                kind = diaryCapacityKind, writer = diaryCapacityWriter, grade, total, previous, ordinary, previousOrdinary,
                appointment = live.Progression.LoverMode.Appointments.Record(0).Status,
                giftAt, summaryIndices = snapshot.archive_summary_indices,
                typedEvents = typed.events.Count(entry => entry.used != 0),
                typedWords = typed.words.Count(word => word.sequence != ushort.MaxValue),
                snapshot.native_flags, snapshot.native_observed_clock,
                status = Get<UnityEngine.UI.Text>("loverHomeStatus")?.text,
                scope = "No new summary; retained typed writer/payload may still change exactly as the original capacity path. Actual Date result and return are committed."
            }, Formatting.Indented));
            CaptureDiaryCapacityViews("capacity-return-saved");
        }

        private static void VerifyReloadedDiaryCapacity(LovePlusPersistentSession live)
        {
            if (diaryCapacityKind == null) return;
            Require(diaryCapacityReturned && JsonConvert.SerializeObject(live.StoryMode.LoverDiary.CaptureCurrentSnapshot()) == diaryCapacityCompleted,
                "Capacity result's actual Diary failed formal disk reload.");
            diaryCapacityReloaded = true;
        }

        private static string CapacityNonDiary(LovePlusPersistentSession live)
        {
            var snapshot = JObject.Parse(JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live.Progression,
                live.ScenarioState, 0, DateTimeOffset.UnixEpoch, live.StoryMode)));
            var story = (JObject)snapshot["story_mode"];
            story.Remove("lover_diary"); story.Remove("lover_current_diary"); story.Remove("lover_diary_separated");
            return snapshot.ToString(Formatting.None);
        }
        private static void CaptureDiaryCapacityViews(string name)
        {
            var hd = LovePlusHighDefinitionUi.Enabled;
            try
            {
                foreach (var enabled in new[] { false, true })
                {
                    LovePlusHighDefinitionUi.SetEnabled(enabled);
                    foreach (var height in new[] { 1280, 1592 })
                        LovePlusScenarioCapture.Capture(demo, output, name + (enabled ? "-hd-" : "-original-") + height, 720, height);
                }
            }
            finally { LovePlusHighDefinitionUi.SetEnabled(hd); }
        }
    }
}
