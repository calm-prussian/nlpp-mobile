using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryModeScheduledEventSmokeTest
    {
        [MenuItem("LovePlus/Verify Story Mode Scheduled Event M5")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Story Mode scheduled event M5 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_STORY_MODE_SCHEDULED_EVENT_M5_OK");
        }

        public static void RunLiveSaveMarkerDiagnosticFromCommandLine()
        {
            try
            {
                var root = Environment.GetEnvironmentVariable("LOVEPLUS_LIVE_SAVE_DIR");
                if (string.IsNullOrWhiteSpace(root))
                {
                    throw new InvalidOperationException(
                        "LOVEPLUS_LIVE_SAVE_DIR was not provided.");
                }
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var resolver = new LovePlusFriendScheduleEventResolver(database);
                foreach (var path in Directory.GetFiles(root, "save*.json")
                    .OrderBy(value => value, StringComparer.Ordinal))
                {
                    var loaded = LovePlusSaveCodec.Restore(
                        LovePlusSaveCodec.Deserialize(File.ReadAllText(path)));
                    var dayKind = LovePlusFriendModeDayKindResolver.Resolve(
                        loaded.Progression.Calendar);
                    var schedule = new LovePlusScheduleCandidateBuilder(
                            LovePlusStoryModeDemoContent.Create(), resolver)
                        .Build(
                            loaded.Progression,
                            loaded.ScenarioState,
                            dayKind,
                            generationRevision: 1);
                    var markers = schedule.Slots
                        .SelectMany(slot => slot.Candidates.Select(candidate =>
                            $"s{slot.Slot}:c{candidate.Action.Category:x2}:" +
                            $"h{candidate.EventState.HeroineIndex}:" +
                            $"0x{candidate.EventState.Token:x16}"))
                        .Where(value => !value.EndsWith(
                            ":0x0000000000000000", StringComparison.Ordinal))
                        .ToArray();
                    var noIcon = Enumerable.Range(
                            0, LovePlusCalendarState.OriginalDayPartCount)
                        .Select(slot => resolver.ResolveNoIcon(
                            loaded.Progression,
                            loaded.ScenarioState,
                            new LovePlusPlayerAbilityState(loaded.ScenarioState),
                            dayKind,
                            slot))
                        .Where(candidate => candidate != null)
                        .Select(candidate =>
                            $"c{candidate.Action.Category:x2}:" +
                            $"0x{candidate.EventState.Token:x16}")
                        .ToArray();
                    var noIconMatrix = new[] { "tkn", "kby", "ang" }
                        .SelectMany((code, girl) => new byte[]
                        {
                            0x02, 0x03, 0x04, 0x05, 0x06, 0x0c, 0x0d, 0x0e, 0x18
                        }.SelectMany(category => Enumerable.Range(
                            0, LovePlusCalendarState.OriginalDayPartCount)
                            .Where(slot => database.Evaluate(
                                $"condition_142{code}_friend_part_quest_noicon",
                                new LovePlusFriendConditionContext(
                                    loaded.Progression,
                                    loaded.ScenarioState,
                                    new LovePlusPlayerAbilityState(loaded.ScenarioState),
                                    dayKind,
                                    slot,
                                    category,
                                    girl).Evaluate).Any())
                            .Select(slot => $"g{girl}:c{category:x2}:s{slot}")))
                        .ToArray();
                    Debug.Log(
                        "LOVEPLUS_LIVE_MARKER_DIAGNOSTIC: " +
                        $"save={Path.GetFileName(path)}, " +
                        $"day={loaded.Progression.Calendar.Day}, " +
                        $"markers=[{string.Join(",", markers)}], " +
                        $"noicon=[{string.Join(",", noIcon)}], " +
                        $"matrix=[{string.Join(",", noIconMatrix)}]");
                }
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void RunAll()
        {
            TestExactRouteSchedulingTransaction();
            TestFailureRetainsCommittedEvent();
            TestFirstAppearanceMarkerExistsDuringPlanning();
            TestFirstAppearancePreemptsNormalSettlement();
            TestPostActionEventTransaction();
            TestNoIconQuestNaturallyEntersScheduleLoop();
            TestCategory21ContactExchangeTransaction();
            TestNativeCompletedEndingClosesScheduledEvent();
        }

        private static void TestNativeCompletedEndingClosesScheduledEvent()
        {
            var content = LovePlusStoryModeDemoContent.Create();
            var progression = CreateEligibleProgression();
            var gameState = CreateEligibleGameState();
            LovePlusFriendQuestState.Activate(gameState, 120);
            var story = OpenAndBuild(content, progression, gameState, out var session);
            var scheduled = story.CurrentDaySchedule.Slots
                .SelectMany(slot => slot.Candidates.Select((candidate, index) =>
                    new { slot = slot.Slot, candidate, index }))
                .First(value => value.candidate.EventState.IsEvent);
            for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                session.CommitCandidate(slot, slot == scheduled.slot ? scheduled.index : 0);
            }
            session.ConfirmSchedule();
            var execution = ExecuteThroughEarlierSlots(session, progression, scheduled.slot);
            Require(execution != null && execution.IsStoryEvent,
                "native-ending regression did not enter a scheduled event");

            // native301 requests ending; the scheduler consumes it only when
            // the hosting script actually returns.
            progression.FriendMode.RequestEnding(0);
            session.CompleteScheduledEvent();
            Require(
                story.Phase == LovePlusStoryModePhase.FriendModeCompleted &&
                progression.FriendMode.IsCompleted &&
                progression.FriendMode.LoverGirlId == 0,
                "a requested confession ending did not close StoryMode at END");
        }

        private static void TestFirstAppearanceMarkerExistsDuringPlanning()
        {
            var content = LovePlusStoryModeDemoContent.Create();
            var progression = CreateEligibleProgression();
            var gameState = CreateSeededEligibleGameState(0x31415926u);
            // Manaka's p000 branch has completed; Rinko and Nene have not yet
            // appeared. The original 0xf0-byte Friend candidate record runs
            // FUN_003b30c8 while the schedule is being presented and exposes
            // its +0xe8 face marker before the player confirms an action.
            gameState.WriteBitFlag(0x94000002u, 1);
            var story = new LovePlusStoryModeState();
            var session = new LovePlusStoryModeSession(
                progression, gameState, story, content);
            session.BeginOpening();
            var schedule = session.CompleteOpeningAndBuildSchedule(dayKind: 0);

            var rinko = schedule.Slots
                .SelectMany(slot => slot.Candidates)
                .First(candidate =>
                    candidate.Source == LovePlusScheduleCandidateSource.Normal &&
                    candidate.Action.Category == 0x0d);
            var nene = schedule.Slots
                .SelectMany(slot => slot.Candidates)
                .First(candidate =>
                    candidate.Source == LovePlusScheduleCandidateSource.Normal &&
                    candidate.Action.Category == 0x0e);
            Require(
                rinko.EventState.Token == 0x10000000d3000000ul &&
                rinko.EventState.HeroineIndex == 1 &&
                nene.EventState.Token == 0x10000000dd000000ul &&
                nene.EventState.HeroineIndex == 2,
                "planning candidates did not retain the original +0xe8 heroine markers");
        }

        private static void TestNoIconQuestNaturallyEntersScheduleLoop()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(
                Path.Combine(repository, "build", "LovePlusContent", "v1"), false);
            Require(scan.Status == LovePlusContentScanStatus.Available,
                "original content scan is required for the no-icon script test");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            const ulong noIconToken = 0x1403cb04b0000002ul;
            const ulong questionToken = 0x1403cb04b0000005ul;
            for (uint seed = 1; seed <= 512; seed++)
            {
                var content = LovePlusStoryModeDemoContent.Create();
                var progression = CreateEligibleProgression();
                var gameState = CreateSeededEligibleGameState(seed);
                // This isolates the q120 offer/commit transaction after all
                // three introductions required by its actual COND path.
                for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
                    FriendOriginalComponentFixture.Introduce(gameState, girl);
                var story = OpenAndBuild(content, progression, gameState, out var session);
                for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
                {
                    var candidates = story.CurrentDaySchedule.Slots[slot].Candidates;
                    var normalIndex = candidates
                        .Select((candidate, index) => new { candidate, index })
                        .Where(value => value.candidate.Source ==
                            LovePlusScheduleCandidateSource.Normal)
                        .Where(value => slot != 1 ||
                            value.candidate.Action.Category == 0x02)
                        .Select(value => value.index)
                        .DefaultIfEmpty(candidates
                            .Select((candidate, index) => new { candidate, index })
                            .First(value => value.candidate.Source ==
                                LovePlusScheduleCandidateSource.Normal).index)
                        .First();
                    session.CommitCandidate(slot, normalIndex);
                }
                session.ConfirmSchedule();

                var reachedNoIcon = false;
                while (story.Phase == LovePlusStoryModePhase.ReadyToExecute)
                {
                    var execution = session.ExecuteNextSlot();
                    if (execution.IsStoryEvent)
                    {
                        var route = execution.EventState;
                        reachedNoIcon |= route.Token == noIconToken &&
                            route.StableEventId.StartsWith(
                                "friend-condition:noicon:120:", StringComparison.Ordinal);
                        if (route.Token == noIconToken)
                            FriendModeHeadlessReplaySmokeTest.RunRoute(
                                route.Token, gameState, progression, scan, catalog,
                                progression.Calendar.Day, execution.Slot,
                                commandTalkSearch: session.CreateCommandTalkSearch());
                        session.CompleteScheduledEvent();
                    }
                    if (story.Phase != LovePlusStoryModePhase.PresentingNormalResult) continue;
                    session.SettleNormalResult();
                    var followup = session.AcknowledgeNormalResult();
                    if (followup == null)
                    {
                        continue;
                    }
                    reachedNoIcon |= followup.Token == noIconToken &&
                        followup.StableEventId.StartsWith(
                            "friend-condition:noicon:120:", StringComparison.Ordinal);
                    if (followup.Token == noIconToken)
                    {
                        FriendModeHeadlessReplaySmokeTest.RunRoute(
                            followup.Token, gameState, progression, scan, catalog,
                            progression.Calendar.Day, execution.Slot);
                    }
                    session.CompleteScheduledEvent();
                }
                if (!reachedNoIcon)
                {
                    continue;
                }

                Require(
                    LovePlusFriendQuestState.IsActive(gameState, 120),
                    "completing a naturally selected no-icon event did not activate quest 120");
                var nextDay = session.SleepAndBuildNextDay();
                Require(
                    nextDay.Slots.SelectMany(value => value.Candidates).Any(candidate =>
                        candidate.Source == LovePlusScheduleCandidateSource.PartQuest &&
                        candidate.EventState.Token == questionToken &&
                        candidate.EventState.StableEventId.StartsWith(
                            "friend-condition:part:120:", StringComparison.Ordinal)),
                    "a naturally activated quest did not expose its original question icon");
                return;
            }
            throw new InvalidOperationException(
                "Story Mode scheduled event M5 smoke failed: no original no-icon quest " +
                "entered the complete action/result/follow-up loop for deterministic seeds 1..512");
        }

        private static void TestFirstAppearancePreemptsNormalSettlement()
        {
            var content = LovePlusStoryModeDemoContent.Create();
            var progression = CreateEligibleProgression();
            var gameState = CreateSeededEligibleGameState(0x31415926u);
            gameState.WriteBitFlag(0x94000002u, 1);
            var story = new LovePlusStoryModeState();
            var session = new LovePlusStoryModeSession(
                progression, gameState, story, content);
            session.BeginOpening();
            var schedule = session.CompleteOpeningAndBuildSchedule(dayKind: 0);
            for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                var requestedCategory = slot == 1 ? (byte)0x0d : (byte)0x03;
                var candidates = schedule.Slots[slot].Candidates;
                var index = candidates
                    .Select((candidate, candidateIndex) =>
                        new { candidate, candidateIndex })
                    .Where(value => value.candidate.Source ==
                        LovePlusScheduleCandidateSource.Normal)
                    .Where(value => value.candidate.Action.Category == requestedCategory)
                    .Select(value => value.candidateIndex)
                    .DefaultIfEmpty(candidates
                        .Select((candidate, candidateIndex) =>
                            new { candidate, candidateIndex })
                        .First(value => value.candidate.Source ==
                            LovePlusScheduleCandidateSource.Normal).candidateIndex)
                    .First();
                session.CommitCandidate(slot, index);
            }
            Require(
                schedule.Slots[1].CommittedCandidate.Action.Category == 0x0d,
                "the day-zero fixture no longer exposes Rinko's first-appearance action");
            session.ConfirmSchedule();

            var first = session.ExecuteNextSlot();
            if (first.IsStoryEvent) session.CompleteScheduledEvent();
            Require(story.Phase == LovePlusStoryModePhase.PresentingNormalResult,
                "the control ordinary action must return to Estimate");
            session.SettleNormalResult();
            var firstFollowup = session.AcknowledgeNormalResult();
            if (firstFollowup != null)
            {
                session.CompleteScheduledEvent();
            }
            var beforeRinko = new LovePlusPlayerAbilityState(gameState).Snapshot();
            var rinko = session.ExecuteNextSlot();
            Require(
                rinko.IsStoryEvent && rinko.Slot == 1 &&
                rinko.EventState.Token == 0x10000000d3000000ul &&
                rinko.EventState.HeroineIndex == 1 &&
                schedule.Slots[1].CommittedCandidate.Source ==
                    LovePlusScheduleCandidateSource.ResolvedActionEvent &&
                schedule.Slots[1].Grade < LovePlusScheduleSlot.UnresolvedGrade &&
                story.LastNormalResult.NeedsSettlement &&
                beforeRinko.SequenceEqual(
                    new LovePlusPlayerAbilityState(gameState).Snapshot()),
                "Rinko's action-time appearance did not preempt ordinary ability settlement");
            session.CompleteScheduledEvent();
            Require(story.Phase == LovePlusStoryModePhase.PresentingNormalResult &&
                progression.Calendar.DayPart == 1,
                "preselected ordinary event must also return to Estimate");
            session.SettleNormalResult();
            Require(session.AcknowledgeNormalResult() == null && progression.Calendar.DayPart == 2,
                "preselected ordinary event must settle its action once without a new query");
        }

        private static void TestCategory21ContactExchangeTransaction()
        {
            for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
            {
                var content = LovePlusStoryModeDemoContent.Create();
                var progression = CreateEligibleProgression();
                progression.OpeningProfile.SetCharacter(girl);
                var gameState = CreateEligibleGameState();
                var story = new LovePlusStoryModeState();
                var session = new LovePlusStoryModeSession(
                    progression, gameState, story, content);
                session.BeginOpening();
                session.CompleteOpeningAndBuildSchedule(dayKind: 9);
                for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
                {
                    session.CommitCandidate(slot, 0);
                }
                session.ConfirmSchedule();

                var execution = session.ExecuteNextSlot();
                Require(
                    !execution.IsStoryEvent && execution.Slot == 0 &&
                    story.CurrentDaySchedule.Slots[0].CommittedCandidate.Source ==
                        LovePlusScheduleCandidateSource.Normal,
                    "original dayKind-9 category 0x21 remains an ordinary action");

                session.SettleNormalResult();
                var followup = session.AcknowledgeNormalResult();
                if (followup != null) session.CompleteScheduledEvent();
                Require(!progression.Relationship(checked((uint)girl))
                        .ContactUnlocked,
                    "ordinary 0x21 must not grant legacy contact");
                Require(
                    story.CurrentDaySchedule.Slots[0].State ==
                        LovePlusScheduleSlotState.Completed &&
                    story.CurrentDaySchedule.Slots[0].Grade !=
                        LovePlusScheduleSlot.UnresolvedGrade &&
                    progression.Calendar.DayPart == 1,
                    "ordinary 0x21 settles and advances exactly once");
            }
        }

        private static void TestPostActionEventTransaction()
        {
            var content = LovePlusStoryModeDemoContent.Create();
            var progression = CreateEligibleProgression();
            var gameState = CreateEligibleGameState();
            var story = OpenAndBuild(content, progression, gameState, out var session);
            for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                var candidates = story.CurrentDaySchedule.Slots[slot].Candidates;
                var normalIndex = candidates
                    .Select((candidate, index) => new { candidate, index })
                    .Where(value => value.candidate.Source == LovePlusScheduleCandidateSource.Normal)
                    .Where(value => slot != 1 || value.candidate.Action.Category == 0x07)
                    .Select(value => value.index)
                    .DefaultIfEmpty(candidates
                        .Select((candidate, index) => new { candidate, index })
                        .First(value => value.candidate.Source == LovePlusScheduleCandidateSource.Normal)
                        .index)
                    .First();
                session.CommitCandidate(slot, normalIndex);
            }
            session.ConfirmSchedule();

            var first = session.ExecuteNextSlot();
            if (first.IsStoryEvent) session.CompleteScheduledEvent();
            Require(story.Phase == LovePlusStoryModePhase.PresentingNormalResult,
                "the first committed normal action did not return to Estimate");
            session.SettleNormalResult();
            var firstFollowup = session.AcknowledgeNormalResult();
            if (firstFollowup != null)
            {
                session.CompleteScheduledEvent();
            }

            var second = session.ExecuteNextSlot();
            Require(
                second.IsStoryEvent && second.Slot == 1 &&
                story.CurrentDaySchedule.Slots[1].State == LovePlusScheduleSlotState.Completed,
                "the original execution query did not run before Estimate");
            var followup = second.EventState;
            Require(
                followup != null && followup.Type == 3 &&
                session.CurrentExecutingEvent.Token == followup.Token &&
                story.Phase == LovePlusStoryModePhase.ExecutingScenario &&
                progression.Calendar.DayPart == 1 && story.LastNormalResult.NeedsSettlement,
                "execution query did not enter type-3 with current owner and pending Estimate");

            session.AbortScheduledEvent("synthetic post-action route load failure");
            Require(
                story.Phase == LovePlusStoryModePhase.Faulted &&
                story.PendingFollowupEvent.Token == followup.Token &&
                story.CurrentDaySchedule.Slots[1].State == LovePlusScheduleSlotState.Completed,
                "a failed post-action event lost its committed normal-action transaction");
            session.RecoverFromFault();
            Require(
                story.Phase == LovePlusStoryModePhase.ExecutingScenario &&
                session.CurrentExecutingEvent.Token == followup.Token,
                "post-action recovery did not retry the same original event token");
            session.CompleteScheduledEvent();
            Require(
                story.PendingFollowupEvent == null &&
                story.Phase == LovePlusStoryModePhase.PresentingNormalResult &&
                progression.Calendar.DayPart == 1,
                "successful execution event must return to Estimate without advancing the slot");
            session.SettleNormalResult();
            Require(session.AcknowledgeNormalResult() == null &&
                story.Phase == LovePlusStoryModePhase.ReadyToExecute &&
                progression.Calendar.DayPart == 2,
                "Estimate must advance once and must not query a second event");
        }

        private static void TestExactRouteSchedulingTransaction()
        {
            var content = LovePlusStoryModeDemoContent.Create();
            var progression = CreateEligibleProgression();
            var gameState = CreateEligibleGameState();
            LovePlusFriendQuestState.Activate(gameState, 120);
            var story = OpenAndBuild(content, progression, gameState, out var session);
            var scheduled = story.CurrentDaySchedule.Slots
                .SelectMany(slot => slot.Candidates.Select((candidate, index) =>
                    new { slot = slot.Slot, candidate, index }))
                .First(value => value.candidate.Source ==
                    LovePlusScheduleCandidateSource.PartQuest &&
                    value.candidate.EventState.Token == 0x1403cb04b0000005ul &&
                    value.candidate.Action.Category == 0x23);
            for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                session.CommitCandidate(
                    slot,
                    slot == scheduled.slot ? scheduled.index : 0);
            }
            var committed = story.CurrentDaySchedule.Slots[scheduled.slot].CommittedCandidate;
            Require(
                committed.EventState.Token == 0x1403cb04b0000005ul &&
                committed.EventState.StableEventId.StartsWith(
                    "friend-condition:part:120:", StringComparison.Ordinal),
                "the active quest selected the exact original t971 question route");
            session.ConfirmSchedule();

            var beforeAbilities = new LovePlusPlayerAbilityState(gameState).Snapshot();
            var execution = ExecuteThroughEarlierSlots(session, progression, scheduled.slot);
            Require(execution.IsStoryEvent &&
                    execution.EventState.Token == committed.EventState.Token &&
                    story.Phase == LovePlusStoryModePhase.ExecutingScenario &&
                    progression.Calendar.DayPart == scheduled.slot,
                "event branch preserves the executing day part");
            var beforeQuestCompletion = new LovePlusPlayerAbilityState(gameState).Snapshot();
            session.CompleteScheduledEvent();
            Require(progression.Calendar.DayPart == scheduled.slot + 1 &&
                    story.CurrentDaySchedule.Slots[scheduled.slot].State ==
                        LovePlusScheduleSlotState.Completed &&
                    story.CurrentDaySchedule.Slots[scheduled.slot].Grade ==
                        LovePlusScheduleSlot.UnresolvedGrade &&
                    story.Phase == LovePlusStoryModePhase.ReadyToExecute &&
                    LovePlusFriendQuestState.IsActive(gameState, 120) &&
                    !LovePlusFriendQuestState.IsFinished(gameState, 120) &&
                    beforeQuestCompletion.SequenceEqual(
                        new LovePlusPlayerAbilityState(gameState).Snapshot()) &&
                    !beforeAbilities.SequenceEqual(
                        new LovePlusPlayerAbilityState(gameState).Snapshot()),
                "scheduler must not synthesize quest completion or normal effects when this unit test " +
                "acknowledges a route without running its original 971 script");
        }

        private static void TestFailureRetainsCommittedEvent()
        {
            var content = LovePlusStoryModeDemoContent.Create();
            var progression = CreateEligibleProgression();
            var gameState = CreateEligibleGameState();
            LovePlusFriendQuestState.Activate(gameState, 120);
            var story = OpenAndBuild(content, progression, gameState, out var session);
            var scheduled = story.CurrentDaySchedule.Slots
                .SelectMany(slot => slot.Candidates.Select((candidate, index) =>
                    new { slot = slot.Slot, candidate, index }))
                .First(value => value.candidate.Source ==
                    LovePlusScheduleCandidateSource.PartQuest &&
                    value.candidate.EventState.Token == 0x1403cb04b0000005ul &&
                    value.candidate.Action.Category == 0x23);
            for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                session.CommitCandidate(
                    slot,
                    slot == scheduled.slot ? scheduled.index : 0);
            }
            session.ConfirmSchedule();
            var first = ExecuteThroughEarlierSlots(session, progression, scheduled.slot);
            Require(first.IsStoryEvent && first.EventState.Token ==
                    story.CurrentDaySchedule.Slots[scheduled.slot].CommittedCandidate.EventState.Token,
                "failure fixture must reach the target event before aborting it");
            session.AbortScheduledEvent("synthetic route load failure");
            Require(progression.Calendar.DayPart == scheduled.slot &&
                    story.CurrentDaySchedule.Slots[scheduled.slot].State ==
                        LovePlusScheduleSlotState.Committed &&
                    story.Phase == LovePlusStoryModePhase.Faulted,
                "failed scenario preserves slot and calendar");
            story.RecoverToPlanning();
            var retry = session.ExecuteNextSlot();
            Require(retry.EventState.Token == first.EventState.Token &&
                    retry.EventState.StableEventId == first.EventState.StableEventId,
                "retry reuses the committed EventState without resolving again");
        }

        private static LovePlusScheduleExecution ExecuteThroughEarlierSlots(
            LovePlusStoryModeSession session,
            LovePlusProgressionState progression,
            int targetSlot)
        {
            var story = session.StoryMode;
            for (var slot = progression.Calendar.DayPart; slot <= targetSlot; slot++)
            {
                Require(story.Phase == LovePlusStoryModePhase.ReadyToExecute &&
                        progression.Calendar.DayPart == slot,
                    "earlier event must finish its own slot before the target is executed");
                var execution = session.ExecuteNextSlot();
                Require(execution.Slot == slot, "the scheduler skipped an earlier slot");
                if (slot == targetSlot) return execution;

                // This scheduler component fixture acknowledges scripts; the
                // separate headless replay exercises their actual contents.
                // An ordinary action can query p011 before the target quest.
                if (execution.IsStoryEvent) session.CompleteScheduledEvent();
                if (story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                {
                    session.SettleNormalResult();
                    Require(session.AcknowledgeNormalResult() == null,
                        "settlement must not query a second event for the same action");
                }
                Require(progression.Calendar.DayPart == slot + 1 &&
                        story.CurrentDaySchedule.Slots[slot].State == LovePlusScheduleSlotState.Completed,
                    "an earlier action must settle and advance exactly once");
            }
            throw new InvalidOperationException("Target slot precedes the executing day part.");
        }

        private static LovePlusProgressionState CreateEligibleProgression() =>
            new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));

        private static ScenarioGameState CreateEligibleGameState()
        {
            var state = new ScenarioGameState();
            // Accepted-task / event transaction fixture. Introduction tests
            // use the separate seeded new-game fixture below.
            for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
                FriendOriginalComponentFixture.Introduce(state, girl);
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var selector = 0; selector < LovePlusPlayerAbilityState.AbilityCount; selector++)
            {
                abilities.Set(selector, 200);
            }
            state.WriteBitFlag(0x94000005u, 1);
            return state;
        }

        private static ScenarioGameState CreateSeededEligibleGameState(uint seed)
        {
            var state = new ScenarioGameState();
            var snapshot = state.CaptureSnapshot();
            snapshot.random_state = seed;
            snapshot.random_state_words = Array.Empty<uint>();
            state.RestoreSnapshot(snapshot);
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var selector = 0; selector < LovePlusPlayerAbilityState.AbilityCount; selector++)
            {
                abilities.Set(selector, 200);
            }
            state.WriteBitFlag(0x94000005u, 1);
            return state;
        }

        private static LovePlusStoryModeState OpenAndBuild(
            LovePlusScheduleContent content,
            LovePlusProgressionState progression,
            ScenarioGameState gameState,
            out LovePlusStoryModeSession session)
        {
            var story = new LovePlusStoryModeState();
            session = new LovePlusStoryModeSession(
                progression, gameState, story, content);
            session.BeginOpening();
            session.CompleteOpeningAndBuildSchedule(dayKind: 1);
            return story;
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Story Mode scheduled event M5 smoke failed: " + label);
            }
        }
    }
}
