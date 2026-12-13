using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static string homeArchiveBaseline, homeArchiveExpectedContext, homeArchiveRewardsBefore;
        private static string homeArchiveSlotsBefore, homeArchivePlanBefore;
        private static string homeArchiveCompletedDiary, homeArchiveCompletedRewards;
        private static ushort[] homeArchiveOriginalIndices;
        private static ushort? homeArchiveSummaryIndex;
        private static bool homeArchiveObserved, homeArchiveCancelChecked, homeArchiveRetryChecked, homeArchiveReloadChecked, homeArchiveRootEndObserved;
        private static int homeArchiveReceiveCommands, homeArchiveSendCommands;
        private static int homeArchiveDiscardedReceiveCommands, homeArchiveDiscardedSendCommands;
        private static int homeArchiveRootNodes, homeArchiveQueryWords;

        private static bool HomeEventArchiveChecksEnabled => testHomeRtc && !rtcSeasonal && !rtcChristmas;
        private static object HomeEventArchiveReport => new
        {
            enabled = HomeEventArchiveChecksEnabled,
            homeArchiveObserved, homeArchiveCancelChecked, homeArchiveRetryChecked, homeArchiveReloadChecked, homeArchiveRootEndObserved,
            homeArchiveSummaryIndex,
            originalSummaryIndices = homeArchiveOriginalIndices,
            root = rtcToken.ToString("x16"), homeArchiveRootNodes, homeArchiveQueryWords,
            completedReceiveCommands = homeArchiveReceiveCommands,
            completedSendCommands = homeArchiveSendCommands,
            observedDiscardedReceiveCommands = homeArchiveDiscardedReceiveCommands,
            observedDiscardedSendCommands = homeArchiveDiscardedSendCommands,
            scope = "Actual Home type5/subtype8 selection and original root; private capture before END; exact checkpoint Diary/reward rollback and disk retry; one published summary with original context; no schedule-slot fabrication or duplicate committed reward. Qualifications remain the existing explicit birthday/annual fixture."
        };

        private static void ResetHomeEventArchiveChecks()
        {
            homeArchiveBaseline = homeArchiveExpectedContext = homeArchiveRewardsBefore = null;
            homeArchiveSlotsBefore = homeArchivePlanBefore = null;
            homeArchiveCompletedDiary = homeArchiveCompletedRewards = null;
            homeArchiveOriginalIndices = null; homeArchiveSummaryIndex = null;
            homeArchiveObserved = homeArchiveCancelChecked = homeArchiveRetryChecked = homeArchiveReloadChecked = homeArchiveRootEndObserved = false;
            homeArchiveReceiveCommands = homeArchiveSendCommands = 0;
            homeArchiveDiscardedReceiveCommands = homeArchiveDiscardedSendCommands = 0;
            homeArchiveRootNodes = homeArchiveQueryWords = 0;
        }

        private static string HomeArchiveDiaryFingerprint(LovePlusPersistentSession session) =>
            HomeArchiveDiaryFingerprint(session.StoryMode.LoverDiary);
        private static string HomeArchiveDiaryFingerprint(LovePlusLoadedSave session) =>
            HomeArchiveDiaryFingerprint(session.StoryMode.LoverDiary);
        private static string HomeArchiveDiaryFingerprint(LovePlusLoverDiaryArchive diary)
        {
            Require(diary != null, "Home event has no actual separate daily Diary owner.");
            return JsonConvert.SerializeObject(new
            { current = diary.CaptureCurrentSnapshot(), archived = diary.CaptureArchivedSnapshot() });
        }

        private static string HomeArchiveRewardsFingerprint(LovePlusPersistentSession session) =>
            HomeArchiveRewardsFingerprint(session.ScenarioState, session.Progression.LoverMode);
        private static string HomeArchiveRewardsFingerprint(LovePlusLoadedSave session) =>
            HomeArchiveRewardsFingerprint(session.ScenarioState, session.Progression.LoverMode);
        private static string HomeArchiveRewardsFingerprint(ScenarioGameState state, LovePlusLoverModeState lover)
        {
            //Retain actual native key presence. No owner marker is promoted to
            //a complete history and no missing value is read as a fabricated0.
            var values = state.CaptureSnapshot().native_values;
            return JsonConvert.SerializeObject(new
            {
                inventory = lover.Inventory,
                received = values.Where(item => item.id >= LovePlusLoverReceivedGiftState.AvailabilityKey &&
                    item.id < LovePlusLoverReceivedGiftState.AvailabilityKey + 204).OrderBy(item => item.id).ToArray(),
                given = values.Where(item => item.id >= LovePlusLoverGiftHistory.KnownMaskKey &&
                    item.id <= LovePlusLoverGiftHistory.FirstGiftKey).OrderBy(item => item.id).ToArray()
            });
        }

        private static void ObserveHomeEventArchiveStart(LovePlusPersistentSession live, LovePlusStoryModeSession scheduler)
        {
            if (!HomeEventArchiveChecksEnabled) return;
            Require(!homeArchiveObserved && scheduler.IsExecutingLoverHomeInterrupt &&
                scheduler.CurrentExecutingEvent.Type == 5 && scheduler.CurrentExecutingEvent.Subtype == 8 &&
                scheduler.CurrentExecutingEvent.Token == rtcToken && live.HasScheduledEventCheckpoint,
                "Home archive QA did not observe its real selected type5 event and checkpoint.");
            var selectedSave = new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Load(live.SlotName);
            Require(selectedSave.scheduled_event_checkpoint != null, "Selected Home event has no disk checkpoint.");
            var boundary = LovePlusSaveCodec.Restore(selectedSave.scheduled_event_checkpoint);
            var day = boundary.StoryMode.LoverDiary?.Current;
            Require(day != null && day.Date == rtcClock.Date &&
                day.TryGetArchiveOwners(out _, out _, out _), "Home checkpoint lacks actual same-day archive owners.");
            Require(day.TryGetArchiveOwners(out _, out _, out homeArchiveOriginalIndices),
                "Home checkpoint lacks original summary indices.");
            homeArchiveBaseline = HomeArchiveDiaryFingerprint(boundary);
            homeArchiveRewardsBefore = HomeArchiveRewardsFingerprint(boundary);
            homeArchiveExpectedContext = JsonConvert.SerializeObject(LovePlusLoverDiaryContextSnapshot.Capture(
                boundary.StoryMode.Profile, boundary.Progression, boundary.ScenarioState));
            homeArchiveSlotsBefore = JsonConvert.SerializeObject(day.CaptureSnapshot().slots);
            homeArchivePlanBefore = JsonConvert.SerializeObject(boundary.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot());
            Require(HomeArchiveDiaryFingerprint(live) == homeArchiveBaseline,
                "Starting an ordinary Home VM published a partial archive before its root END.");
            File.WriteAllText(Path.Combine(output, "home-event-diary-before.json"), homeArchiveBaseline);
            homeArchiveObserved = true;
        }

        private static void ObserveHomeEventArchiveRuntime(ScenarioRuntime runtime)
        {
            if (!HomeEventArchiveChecksEnabled) return;
            Require(runtime.LoverDateStageContext == null && runtime.LoverScriptProcess?.Replay == 0,
                "Home recording borrowed a Date or replay process.");
            runtime.ExecutionCompleted += (_, __) =>
            {
                if (ReferenceEquals(Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime, runtime))
                    homeArchiveRootEndObserved = true;
            };
        }

        private static void ObserveHomeEventArchiveCommand(NativeCommandContext context)
        {
            if (!HomeEventArchiveChecksEnabled) return;
            if (context.Operation.function_id == 352) homeArchiveReceiveCommands++;
            if (context.Operation.function_id == 351) homeArchiveSendCommands++;
        }

        private static void VerifyHomeEventArchiveCancelled(LovePlusPersistentSession live, LovePlusLoadedSave boundary)
        {
            if (!HomeEventArchiveChecksEnabled) return;
            Require(homeArchiveObserved && HomeArchiveDiaryFingerprint(boundary) == homeArchiveBaseline &&
                HomeArchiveDiaryFingerprint(live) == homeArchiveBaseline &&
                HomeArchiveRewardsFingerprint(live) == homeArchiveRewardsBefore,
                "Home cancellation leaked a private root, summary, receipt or gift history.");
            homeArchiveDiscardedReceiveCommands += homeArchiveReceiveCommands;
            homeArchiveDiscardedSendCommands += homeArchiveSendCommands;
            homeArchiveReceiveCommands = homeArchiveSendCommands = 0;
            homeArchiveRootEndObserved = false;
            homeArchiveCancelChecked = true;
        }

        private static void VerifyHomeEventArchiveRetryLoaded(LovePlusPersistentSession live)
        {
            if (!HomeEventArchiveChecksEnabled) return;
            Require(homeArchiveCancelChecked && HomeArchiveDiaryFingerprint(live) == homeArchiveBaseline &&
                HomeArchiveRewardsFingerprint(live) == homeArchiveRewardsBefore,
                "The selected checkpoint disk retry loaded a partial Home archive or duplicate reward.");
            homeArchiveRetryChecked = true;
        }

        private static void VerifyHomeEventArchiveCompleted(LovePlusPersistentSession live)
        {
            if (!HomeEventArchiveChecksEnabled) return;
            Require(homeArchiveRetryChecked && homeArchiveRootEndObserved && !live.HasScheduledEventCheckpoint,
                "Home completed without the actual rollback/disk-retry boundary.");
            var day = live.StoryMode.LoverDiary.Current;
            Require(day != null && day.Date == rtcClock.Date &&
                day.TryGetArchiveOwners(out _, out _, out _), "Completed Home lost its actual daily archive.");
            Require(day.TryGetArchiveOwners(out var summaries, out var archive, out var indices),
                "Completed Home lost its summary and typed owners.");
            Require(day.NativeFlags == 1, "Completed Home record omitted the actual day+c=1 write.");
            var added = indices.Except(homeArchiveOriginalIndices).ToArray();
            Require(indices.Length == homeArchiveOriginalIndices.Length + 1 && added.Length == 1,
                "Cancel/retry published zero or multiple Home summaries.");
            var entry = summaries.Get(added[0]);
            Require(entry?.subtype == 8 && entry.root.HasValue && entry.prefetch.HasValue && entry.flags.HasValue &&
                (entry.flags.Value & 0x02000001u) == 0x02000000u &&
                entry.clock == LovePlusLoverArchiveSummaryState.EncodeClock(rtcClock) &&
                entry.observed_clock == LovePlusLoverArchiveSummaryState.EncodeClock(
                    LovePlusLoverArchiveSummaryState.NormalizeObservedHour(rtcClock)) &&
                JsonConvert.SerializeObject(entry.context) == homeArchiveExpectedContext,
                "Home archive did not preserve its actual selected clock, context and completed ordinary flags.");
            var root = archive.CaptureSnapshot().events[entry.root.Value];
            var chain = archive.ReadEvents(entry.root.Value);
            Require(root.token == rtcToken && root.background == ushort.MaxValue && chain.Count > 0,
                "Home archive borrowed another root, Date header or background owner.");
            Require(JsonConvert.SerializeObject(day.CaptureSnapshot().slots) == homeArchiveSlotsBefore &&
                JsonConvert.SerializeObject(live.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot()) == homeArchivePlanBefore,
                "Home type5 recording fabricated or overwrote a type3 schedule slot.");
            Require(homeArchiveReceiveCommands == (rtcGirlBirthday ? 0 : 1) && homeArchiveSendCommands ==
                (rtcGirlBirthday ? rtcCancelGift ? 0 : 1 : rtcAnniversary ? 1 : 0),
                "Retried Home root committed a duplicate/missing receipt or sender command.");
            homeArchiveSummaryIndex = added[0]; homeArchiveRootNodes = chain.Count;
            homeArchiveQueryWords = chain.Sum(index => archive.ReadWords(index).Count);
            homeArchiveCompletedDiary = HomeArchiveDiaryFingerprint(live);
            homeArchiveCompletedRewards = HomeArchiveRewardsFingerprint(live);
            File.WriteAllText(Path.Combine(output, "home-event-diary-completed.json"), homeArchiveCompletedDiary);
        }

        private static void VerifyHomeEventArchiveReloaded(LovePlusPersistentSession live)
        {
            if (!HomeEventArchiveChecksEnabled) return;
            Require(homeArchiveSummaryIndex.HasValue && HomeArchiveDiaryFingerprint(live) == homeArchiveCompletedDiary &&
                HomeArchiveRewardsFingerprint(live) == homeArchiveCompletedRewards,
                "Home completed archive or committed rewards changed during formal disk reload.");
            homeArchiveReloadChecked = true;
            File.WriteAllText(Path.Combine(output, "home-event-archive.json"), JsonConvert.SerializeObject(new
            {
                source = Path.GetFullPath(Path.Combine(output, "saves", live.SlotName + ".json")),
                summary = homeArchiveSummaryIndex.Value, girl = rtcGirl, anniversary = rtcAnniversary,
                root = rtcToken.ToString("x16"), clock = rtcClock, HomeEventArchiveReport
            }, Formatting.Indented));
        }
    }
}
