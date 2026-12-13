using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        //Extra assertions only: all source creation, VM input, gift selection,
        //checkpoint restore and successful save remain the existing live QA.
        private static bool SeasonalDiaryChecksEnabled => testHomeRtc && (rtcChristmas || rtcSeasonal) &&
            (rtcFixedBirthday != 0 || Environment.GetEnvironmentVariable("LOVEPLUS_SEASONAL_DIARY_QA") == "1");
        private static bool seasonalDiaryStarted, seasonalDiaryCancelled, seasonalDiaryRetried, seasonalDiaryEnded, seasonalDiaryReloaded;
        private static string seasonalDiaryBefore, seasonalDiaryContext, seasonalDiaryRewardsBefore;
        private static string seasonalDiaryCompleted, seasonalDiaryRewardsCompleted, seasonalDiaryAllCompleted;
        private static string seasonalDiaryPlanBefore, seasonalDiaryCheckpointSha, seasonalDiarySource, seasonalDiarySourceSha;
        private static string[] seasonalDiarySlotsBefore;
        private static ushort[] seasonalDiaryIndices;
        private static ushort? seasonalDiarySummary;
        private static DateTime seasonalDiaryClock, seasonalDiaryObservation;
        private static int seasonalDiaryReceives, seasonalDiarySends, seasonalDiaryDiscardedReceives, seasonalDiaryDiscardedSends;
        private static int seasonalDiaryPrivateChecks, seasonalDiaryRootNodes, seasonalDiaryWords;

        private static object SeasonalDiaryReport => new
        {
            enabled = SeasonalDiaryChecksEnabled, christmas = rtcChristmas, valentine = rtcSeasonal && !rtcWhiteDay && rtcFixedBirthday == 0, fixedBirthday = rtcFixedBirthday,
            whiteDay = rtcWhiteDay, homeType5 = rtcChristmas, subtype = rtcFixedBirthday != 0 ? FixedBirthdaySubtype : 6,
            seasonalDiaryStarted, seasonalDiaryCancelled, seasonalDiaryRetried, seasonalDiaryEnded, seasonalDiaryReloaded,
            seasonalDiarySummary, seasonalDiaryClock, seasonalDiaryObservation, seasonalDiaryCheckpointSha,
            seasonalDiarySource, seasonalDiarySourceSha, seasonalDiaryPrivateChecks, seasonalDiaryRootNodes, seasonalDiaryWords,
            completedReceives = seasonalDiaryReceives, completedSends = seasonalDiarySends,
            discardedReceives = seasonalDiaryDiscardedReceives, discardedSends = seasonalDiaryDiscardedSends,
            scope = "Actual selected Christmas type5 or calendar fixed birthday/anniversary/Valentine/WhiteDay type3 root; unpublished Diary until real END; real checkpoint cancel and disk retry; exactly one real summary; pre-load and post-load complete owners. Existing explicit relationship/calendar fixture and original shopping component remain qualifications, not from-zero cultivation."
        };

        private static void ResetSeasonalDiaryChecks()
        {
            seasonalDiaryStarted = seasonalDiaryCancelled = seasonalDiaryRetried = seasonalDiaryEnded = seasonalDiaryReloaded = false;
            seasonalDiaryBefore = seasonalDiaryContext = seasonalDiaryRewardsBefore = null;
            seasonalDiaryCompleted = seasonalDiaryRewardsCompleted = seasonalDiaryAllCompleted = null;
            seasonalDiaryPlanBefore = seasonalDiaryCheckpointSha = seasonalDiarySource = seasonalDiarySourceSha = null;
            seasonalDiarySlotsBefore = null; seasonalDiaryIndices = null; seasonalDiarySummary = null;
            seasonalDiaryClock = seasonalDiaryObservation = default;
            seasonalDiaryReceives = seasonalDiarySends = seasonalDiaryDiscardedReceives = seasonalDiaryDiscardedSends = 0;
            seasonalDiaryPrivateChecks = seasonalDiaryRootNodes = seasonalDiaryWords = 0;
        }

        private static void ObserveSeasonalDiaryStart(LovePlusPersistentSession live, LovePlusStoryModeSession scheduler)
        {
            if (!SeasonalDiaryChecksEnabled) return;
            Require(!seasonalDiaryStarted && scheduler.CurrentExecutingEvent?.Subtype == (rtcFixedBirthday != 0 ? FixedBirthdaySubtype : 6) &&
                scheduler.CurrentExecutingEvent.Token == rtcToken && live.HasScheduledEventCheckpoint &&
                (rtcChristmas ? scheduler.IsExecutingLoverHomeInterrupt && scheduler.CurrentExecutingEvent.Type == 5 :
                    scheduler.IsExecutingLoverAction && scheduler.CurrentExecutingEvent.Type == 3),
                "Seasonal Diary did not observe its actual selected type5/type3 and checkpoint.");
            var path = Path.Combine(output, "saves", live.SlotName + ".json");
            var document = new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Load(live.SlotName);
            Require(document.scheduled_event_checkpoint != null, "Seasonal source has no actual disk checkpoint.");
            var boundary = LovePlusSaveCodec.Restore(document.scheduled_event_checkpoint);
            var day = boundary.StoryMode.LoverDiary?.Current;
            Require(day != null && day.Date == rtcClock.Date, "Seasonal checkpoint has no actual same-day Diary.");
            Require(day.TryGetArchiveOwners(out _, out _, out seasonalDiaryIndices), "Seasonal checkpoint lacks archive owners.");
            seasonalDiaryClock = rtcChristmas ? Get<DateTime?>("scheduledHomeScriptClock").Value : scheduler.LoverActionTime.Value;
            seasonalDiaryObservation = Get<DateTime?>("scheduledRecordObservedClock").Value;
            seasonalDiaryBefore = HomeArchiveDiaryFingerprint(boundary);
            seasonalDiaryRewardsBefore = HomeArchiveRewardsFingerprint(boundary);
            seasonalDiaryContext = JsonConvert.SerializeObject(LovePlusLoverDiaryContextSnapshot.Capture(
                boundary.StoryMode.Profile, boundary.Progression, boundary.ScenarioState));
            seasonalDiarySlotsBefore = day.CaptureSnapshot().slots.Select(value => JsonConvert.SerializeObject(value)).ToArray();
            seasonalDiaryPlanBefore = JsonConvert.SerializeObject(boundary.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot());
            seasonalDiaryCheckpointSha = ArchiveReplayHash(File.ReadAllBytes(path));
            seasonalDiarySource = rtcChristmas ? rtcChristmasSource : rtcWhiteDay ? rtcWhiteDaySourceSave : null;
            if (!string.IsNullOrEmpty(seasonalDiarySource))
            {
                seasonalDiarySource = Path.GetFullPath(seasonalDiarySource);
                Require(seasonalDiarySource != Path.GetFullPath(path), "Live seasonal QA overlaps its external source.");
                seasonalDiarySourceSha = ArchiveReplayHash(File.ReadAllBytes(seasonalDiarySource));
            }
            seasonalDiaryStarted = true;
            ObserveSeasonalDiaryPrivate(live);
            File.WriteAllText(Path.Combine(output, "seasonal-diary-before.json"), seasonalDiaryBefore);
        }

        private static void ObserveSeasonalDiaryPrivate(LovePlusPersistentSession live)
        {
            if (!SeasonalDiaryChecksEnabled || !seasonalDiaryStarted || seasonalDiaryEnded) return;
            Require(HomeArchiveDiaryFingerprint(live) == seasonalDiaryBefore,
                "Live seasonal root published its private typed pool or summary before END.");
            var document = new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Load(live.SlotName);
            Require(document.scheduled_event_checkpoint != null &&
                HomeArchiveDiaryFingerprint(LovePlusSaveCodec.Restore(document.scheduled_event_checkpoint)) == seasonalDiaryBefore,
                "Executing seasonal root changed its actual disk checkpoint Diary.");
            AssertSeasonalDiaryExternalSource(); seasonalDiaryPrivateChecks++;
        }

        private static bool SeasonalDiaryRuntimeIsCurrent(ScenarioRuntime runtime)
        {
            if (!SeasonalDiaryChecksEnabled) return true;
            var owner = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction");
            return owner != null && runtime.LoverScriptProcess != null &&
                ReferenceEquals(owner.Process, runtime.LoverScriptProcess);
        }

        private static void ObserveSeasonalDiaryRuntime(ScenarioRuntime runtime)
        {
            if (!SeasonalDiaryChecksEnabled) return;
            Require(SeasonalDiaryRuntimeIsCurrent(runtime) && runtime.LoverDateStageContext == null && runtime.LoverScriptProcess?.Replay == 0,
                "Seasonal live root borrowed a Date/replay process.");
            runtime.ExecutionCompleted += (_, __) =>
            {
                if (ReferenceEquals(Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime, runtime)) seasonalDiaryEnded = true;
            };
        }

        private static void ObserveSeasonalDiaryCommand(NativeCommandContext context)
        {
            if (!SeasonalDiaryChecksEnabled) return;
            if (context.Operation.function_id == 352) seasonalDiaryReceives++;
            if (context.Operation.function_id == 351) seasonalDiarySends++;
        }

        private static void VerifySeasonalDiaryCancelled(LovePlusPersistentSession live, LovePlusLoadedSave boundary)
        {
            if (!SeasonalDiaryChecksEnabled) return;
            Require(seasonalDiaryStarted && HomeArchiveDiaryFingerprint(boundary) == seasonalDiaryBefore &&
                HomeArchiveDiaryFingerprint(live) == seasonalDiaryBefore &&
                HomeArchiveRewardsFingerprint(live) == seasonalDiaryRewardsBefore,
                "Seasonal cancellation leaked a private archive or committed gift history.");
            seasonalDiaryDiscardedReceives += seasonalDiaryReceives; seasonalDiaryDiscardedSends += seasonalDiarySends;
            seasonalDiaryReceives = seasonalDiarySends = 0; seasonalDiaryEnded = false; seasonalDiaryCancelled = true;
            AssertSeasonalDiaryExternalSource();
        }

        private static void VerifySeasonalDiaryRetried(LovePlusPersistentSession live)
        {
            if (!SeasonalDiaryChecksEnabled) return;
            Require(seasonalDiaryCancelled && HomeArchiveDiaryFingerprint(live) == seasonalDiaryBefore &&
                HomeArchiveRewardsFingerprint(live) == seasonalDiaryRewardsBefore,
                "Actual checkpoint disk retry loaded a partial seasonal archive or duplicate reward.");
            seasonalDiaryRetried = true; AssertSeasonalDiaryExternalSource();
        }

        private static void VerifySeasonalDiaryCompleted(LovePlusPersistentSession live)
        {
            if (!SeasonalDiaryChecksEnabled) return;
            Require(seasonalDiaryRetried && seasonalDiaryEnded && seasonalDiaryPrivateChecks > 0 &&
                !live.HasScheduledEventCheckpoint && live.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                "Seasonal Diary bypassed actual END, rollback/disk retry or successful completed save.");
            var day = live.StoryMode.LoverDiary.Current;
            Require(day != null && day.Date == seasonalDiaryClock.Date && day.NativeFlags == 1,
                "Seasonal completed Diary lost its native day+c=1 owner.");
            Require(day.TryGetArchiveOwners(out var summaries, out var archive, out var indices), "Seasonal completion lost archive owners.");
            var added = indices.Except(seasonalDiaryIndices).ToArray();
            Require(indices.Length == seasonalDiaryIndices.Length + 1 && added.Length == 1,
                "Seasonal rollback/retry published zero or duplicate summaries.");
            var entry = summaries.Get(added[0]);
            Require(entry != null && entry.subtype == (rtcFixedBirthday != 0 ? FixedBirthdaySubtype : 6) && entry.root.HasValue && entry.prefetch == 0 && entry.flags == 0x02000000u &&
                entry.clock == LovePlusLoverArchiveSummaryState.EncodeClock(seasonalDiaryClock) &&
                entry.observed_clock == LovePlusLoverArchiveSummaryState.EncodeClock(
                    LovePlusLoverArchiveSummaryState.NormalizeObservedHour(seasonalDiaryObservation)) &&
                JsonConvert.SerializeObject(entry.context) == seasonalDiaryContext,
                "Seasonal summary lost its real clocks/context/ordinary completion flags.");
            var root = archive.CaptureSnapshot().events[entry.root.Value]; var chain = archive.ReadEvents(entry.root.Value);
            Require(root.token == rtcToken && root.background == ushort.MaxValue && chain.Count > 0,
                "Seasonal summary substituted a root, Date header or background owner.");
            var actual = day.CaptureSnapshot();
            if (rtcChristmas)
            {
                Require(actual.slots.Select(value => JsonConvert.SerializeObject(value)).SequenceEqual(seasonalDiarySlotsBefore) &&
                    JsonConvert.SerializeObject(live.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot()) == seasonalDiaryPlanBefore,
                    "Christmas Home type5 fabricated a calendar type3 slot or plan.");
            }
            else
            {
                var slot = LovePlusLoverScheduleDirectory.SlotAt(seasonalDiaryClock);
                Require(slot < 4, "Actual seasonal event date is outside the original four Diary slots.");
                var plan = live.StoryMode.LoverCurrentDay.Plan.Record(slot); var result = day.Slot(slot);
                Require(plan.Event != null && plan.Event.Type == 3 && plan.Event.Subtype == (rtcFixedBirthday != 0 ? FixedBirthdaySubtype : 6) && plan.Event.Token == rtcToken &&
                    plan.Event.Date == seasonalDiaryClock && plan.EventProcessed != 0 && result.archive_summary_index == added[0] &&
                    result.category == plan.Category && result.grade == plan.Grade && result.present == 1,
                    "Seasonal calendar completion did not link the actual Event.Date slot and processed descriptor.");
                foreach (var other in Enumerable.Range(0, 4).Where(index => index != slot))
                    Require(JsonConvert.SerializeObject(actual.slots[other]) == seasonalDiarySlotsBefore[other],
                        "Seasonal type3 completion overwrote another Diary slot.");
            }
            var giftExchange = rtcChristmas && rtcChristmasHasGift && !rtcCancelGift;
            Require(seasonalDiaryReceives == (rtcFixedBirthday != 0 ? FixedBirthdayReceives : rtcChristmas ? giftExchange ? 1 : 0 : rtcWhiteDay ? 0 : 1) &&
                seasonalDiarySends == (rtcFixedBirthday != 0 ? FixedBirthdaySends : rtcChristmas ? giftExchange ? 1 : 0 : rtcWhiteDay ? 1 : 0),
                "Retried seasonal root duplicated/omitted its original receipt or send command.");
            seasonalDiarySummary = added[0]; seasonalDiaryRootNodes = chain.Count;
            seasonalDiaryWords = chain.Sum(index => archive.ReadWords(index).Count);
            seasonalDiaryCompleted = HomeArchiveDiaryFingerprint(live);
            seasonalDiaryRewardsCompleted = HomeArchiveRewardsFingerprint(live);
            seasonalDiaryAllCompleted = OrdinaryArchiveFingerprint(live);
            File.WriteAllText(Path.Combine(output, "seasonal-diary-completed.json"), seasonalDiaryCompleted);
            AssertSeasonalDiaryExternalSource();
        }

        private static void VerifySeasonalDiaryReloaded(LovePlusPersistentSession live)
        {
            if (!SeasonalDiaryChecksEnabled) return;
            Require(seasonalDiarySummary.HasValue && HomeArchiveDiaryFingerprint(live) == seasonalDiaryCompleted &&
                HomeArchiveRewardsFingerprint(live) == seasonalDiaryRewardsCompleted && OrdinaryArchiveFingerprint(live) == seasonalDiaryAllCompleted,
                "Formal disk reload changed completed seasonal Diary, State/Progression/RNG, wallet, inventory or Profile.");
            seasonalDiaryReloaded = true; AssertSeasonalDiaryExternalSource();
            var source = Path.GetFullPath(Path.Combine(output, "saves", live.SlotName + ".json"));
            File.WriteAllText(Path.Combine(output, "seasonal-diary-archive.json"), JsonConvert.SerializeObject(new
            {
                source, sourceSha256 = ArchiveReplayHash(File.ReadAllBytes(source)), summary = seasonalDiarySummary.Value,
                girl = rtcGirl, characterType = rtcCharacterType, root = rtcToken.ToString("x16"),
                christmasHasGift = rtcChristmasHasGift, selectorCancelled = rtcCancelGift,
                originalChristmasShoppingComponent = rtcChristmasPurchaseCompleted, SeasonalDiaryReport
            }, Formatting.Indented));
        }

        private static void AssertSeasonalDiaryExternalSource()
        {
            if (!string.IsNullOrEmpty(seasonalDiarySource))
                Require(ArchiveReplayHash(File.ReadAllBytes(seasonalDiarySource)) == seasonalDiarySourceSha,
                    "Seasonal live QA modified its independent original source file.");
        }
    }
}
