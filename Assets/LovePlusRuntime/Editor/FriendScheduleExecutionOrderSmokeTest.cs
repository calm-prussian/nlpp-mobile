using System;
using System.Linq;
using LovePlus.Demo;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendScheduleExecutionOrderSmokeTest
    {
        public static void RunRegressionFromCommandLine()
        {
            RunFromCommandLine();
            StoryModeSchedulerSmokeTest.RunFromCommandLine();
            StoryModeScheduledEventSmokeTest.RunFromCommandLine();
            StoryModeDemoFlowSmokeTest.RunFromCommandLine();
            // Last: this runner exits the editor with an explicit status.
            FriendModeHeadlessReplaySmokeTest.RunFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            // p011's original STAT graph requires a qualifying grade. Search
            // deterministic RNG fixtures; never alter the production query.
            for (uint seed = 1; seed <= 64; seed++)
                if (CheckExecution(seed))
                {
                    CheckPreselectedCategory02Tuple();
                    CheckLegacyOutingEstimate();
                    Debug.Log("LOVEPLUS_FRIEND_SCHEDULE_EXECUTION_ORDER_OK seed=" + seed);
                    return;
                }
            throw new InvalidOperationException("No qualifying original p011 grade in test fixtures");
        }

        private static void CheckPreselectedCategory02Tuple()
        {
            // Synthetic storage fixture: the token's story is irrelevant.
            // 4df22c resolves category 02's tuple before copying EventState,
            // so a nonzero preview token must not suppress tuple generation.
            const ulong token = 0x10000000d3000000ul;
            var progression = new LovePlusProgressionState();
            var state = new ScenarioGameState();
            // This fixture creates a new player. Category02 settlement now
            // requires the same shared-map records as the real new-game path.
            LovePlusSharedMapState.InitializeNewPlayer(state);
            var story = new LovePlusStoryModeState();
            var content = LovePlusStoryModeDemoContent.Create();
            var session = new LovePlusStoryModeSession(progression, state, story, content);
            session.BeginOpening();
            story.CompleteOpening();
            story.SetSchedule(new LovePlusDaySchedule(0, 1, 1,
                Enumerable.Range(0, 4).Select(slot => new LovePlusScheduleSlot(slot,
                    new[] { new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal,
                        new LovePlusScheduleAction(0x02), slot == 0
                            ? new LovePlusEventState(3, 0x0a, token) : null) }))));
            for (var slot = 0; slot < 4; slot++) session.CommitCandidate(slot, 0);
            var candidate = story.CurrentDaySchedule.Slots[0].CommittedCandidate;
            Require(candidate.Action.Variant != 0 && candidate.EventState.Token == token,
                "category 02 must resolve its tuple without dropping the preview token");
            session.ConfirmSchedule();
            var execution = session.ExecuteNextSlot();
            Require(execution.IsStoryEvent && execution.EventState.Token == token &&
                story.LastNormalResult.NeedsSettlement, "preselected category 02 must retain Estimate");
            var visitInput = session.CreateSpotVisitContext();
            Require(visitInput.Grade == story.LastNormalResult.Grade && !visitInput.Extra &&
                visitInput.Mode == 0 && visitInput.CurrentBackground == -1 &&
                visitInput.Date.HasSameDate(progression.Calendar.OriginalDate),
                "Friend script visit input captures original pre-Estimate grade/date with no stale background");
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1, storyMode: story))));
            session = new LovePlusStoryModeSession(restored.Progression, restored.ScenarioState,
                restored.StoryMode, content);
            Require(session.CreateSpotVisitContext().Grade == visitInput.Grade &&
                session.CreateSpotVisitContext().Date.HasSameDate(visitInput.Date),
                "Friend visit input resumes the same schedule grade and date");
            session.CompleteScheduledEvent();
            session.SettleNormalResult();
            Require(session.AcknowledgeNormalResult() == null && restored.Progression.Calendar.DayPart == 1,
                "preselected category 02 must survive save/load and settle once");
        }

        private static void CheckLegacyOutingEstimate()
        {
            const int visitIndex = 56; // Category 02, variant 39/0 from the Android report.
            var legacy = CompleteOutingEstimate(null);
            var complete = CompleteOutingEstimate(0x00abcd81u);
            Require(legacy.ActionId == "original-02-39-0" && legacy.Grade == complete.Grade &&
                legacy.AbilityDeltas.SequenceEqual(complete.AbilityDeltas) &&
                legacy.ResultingAbilities.SequenceEqual(complete.ResultingAbilities),
                "missing map history does not alter the grade or ability effects");

            LovePlusNormalActionResult CompleteOutingEstimate(uint? visitRecord)
            {
                var progression = new LovePlusProgressionState();
                var state = new ScenarioGameState();
                if (visitRecord.HasValue) state.WriteNativeValue(0xa5f60100u + visitIndex, visitRecord.Value);
                var story = new LovePlusStoryModeState();
                var content = LovePlusStoryModeDemoContent.Create();
                var session = new LovePlusStoryModeSession(progression, state, story, content, originalEvents: null);
                session.BeginOpening();
                story.CompleteOpening();
                var schedule = new LovePlusDaySchedule(0, 1, 1,
                    Enumerable.Range(0, 4).Select(slot => new LovePlusScheduleSlot(slot,
                        new[] { new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal,
                            slot == 0 ? new LovePlusScheduleAction(2, 39, 0) : new LovePlusScheduleAction(7),
                            slot == 0 ? new LovePlusEventState(3, 0, 0x0100370001040000ul) : null) })));
                story.SetSchedule(schedule);
                for (var slot = 0; slot < 4; slot++) schedule.Commit(slot, 0);
                session.ConfirmSchedule();
                Require(session.ExecuteNextSlot().IsStoryEvent && story.LastNormalResult.NeedsSettlement,
                    "captured outing route presents its story event before Estimate");

                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                    LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1, storyMode: story))));
                session = new LovePlusStoryModeSession(restored.Progression, restored.ScenarioState,
                    restored.StoryMode, content, originalEvents: null);
                session.CompleteScheduledEvent();
                var pending = restored.StoryMode.LastNormalResult;
                var result = session.SettleNormalResult();
                Require(!result.NeedsSettlement && result.Grade == pending.Grade &&
                    ReferenceEquals(result, session.SettleNormalResult()) && restored.Progression.Calendar.DayPart == 1,
                    "legacy outing retains its grade and advances exactly once");
                Require(LovePlusFriendSpotHistory.TryReadRecord(restored.ScenarioState, visitIndex, out var record) ==
                    visitRecord.HasValue && (!visitRecord.HasValue || record == (visitRecord.Value | 2u)),
                    "only known outing history can receive the original visit bit");
                Require(session.AcknowledgeNormalResult() == null && session.ExecuteNextSlot().Slot == 1,
                    "legacy outing can continue into the next scheduled slot");
                return result;
            }
        }

        private static bool CheckExecution(uint seed)
        {
            var progression = new LovePlusProgressionState(originalDate:
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var state = new ScenarioGameState();
            var seedSnapshot = state.CaptureSnapshot();
            seedSnapshot.random_state = seed;
            seedSnapshot.random_state_words = Array.Empty<uint>();
            state.RestoreSnapshot(seedSnapshot);
            state.WriteBitFlag(0x94000005u, 1);
            var abilities = new LovePlusPlayerAbilityState(state);
            abilities.InitializeOriginalDefaults();
            var story = new LovePlusStoryModeState();
            var content = LovePlusStoryModeDemoContent.Create();
            var session = new LovePlusStoryModeSession(progression, state, story, content);
            session.BeginOpening();
            session.CompleteOpeningAndBuildSchedule(1);
            for (var slot = 0; slot < 4; slot++)
                session.CommitCandidate(slot, story.CurrentDaySchedule.Slots[slot].Candidates
                    .Select((candidate, index) => new { candidate, index })
                    .OrderBy(value => value.candidate.Action.Category == 0x03 ? 0 : 1)
                    .First(value => value.candidate.Source == LovePlusScheduleCandidateSource.Normal &&
                        !value.candidate.EventState.IsEvent).index);
            session.ConfirmSchedule();
            var before = abilities.Snapshot();
            var execution = session.ExecuteNextSlot();
            if (story.LastNormalResult?.Grade < 2) return false;
            Require(execution.IsStoryEvent && story.LastNormalResult?.NeedsSettlement == true,
                "ordinary action must query original p011 before Estimate, retaining its grade: " +
                story.Phase + " token=" + execution.EventState?.Token.ToString("x16"));
            Require(progression.Calendar.DayPart == 0 && session.MailOwnerSlot == 0 &&
                abilities.Snapshot().SequenceEqual(before), "query must see unsettled current-slot state");
            var token = execution.EventState.Token;
            var grade = story.LastNormalResult.Grade;
            var random = state.CaptureSnapshot().random_state_words;
            // Use the real save codec, not direct model-field construction.
            var document = LovePlusSaveCodec.Capture(progression, state, 1, storyMode: story);
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                LovePlusSaveCodec.Serialize(document)));
            session = new LovePlusStoryModeSession(restored.Progression, restored.ScenarioState,
                restored.StoryMode, content);
            story = restored.StoryMode;
            state = restored.ScenarioState;
            progression = restored.Progression;
            Require(session.CurrentExecutingEvent.Token == token && story.LastNormalResult.Grade == grade,
                "save in event must retain token and already-rolled grade");
            session.AbortScheduledEvent("test load failure");
            restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                    progression, state, 2, storyMode: story))));
            session = new LovePlusStoryModeSession(restored.Progression, restored.ScenarioState,
                restored.StoryMode, content);
            story = restored.StoryMode;
            state = restored.ScenarioState;
            progression = restored.Progression;
            session.RecoverFromFault();
            Require(story.Phase == LovePlusStoryModePhase.ExecutingScenario &&
                session.CurrentExecutingEvent.Token == token &&
                random.SequenceEqual(state.CaptureSnapshot().random_state_words), "retry must not requery or reroll");
            session.CompleteScheduledEvent();
            Require(story.Phase == LovePlusStoryModePhase.PresentingNormalResult &&
                story.LastNormalResult.Grade == grade && progression.Calendar.DayPart == 0,
                "ExecEventCommand must return to Estimate, not next slot");
            // Original 4d2324 writes abilities, but its player-axis tail
            // only mutates a stack copy. Use nondefault persistent values.
            progression.FriendMode.MailCallbacks.Add10(17);
            progression.FriendMode.MailCallbacks.Add1C(-23);
            var axis10 = progression.FriendMode.MailCallbacks.Value10;
            var axis1C = progression.FriendMode.MailCallbacks.Value1C;
            var result = session.SettleNormalResult();
            var settled = new LovePlusPlayerAbilityState(state).Snapshot();
            session.SettleNormalResult();
            Require(new LovePlusPlayerAbilityState(state).Snapshot().SequenceEqual(settled) &&
                progression.Calendar.DayPart == 1 && session.MailOwnerSlot == 1 && !result.NeedsSettlement,
                "Estimate submits once and advances mail owner exactly once");
            Require(progression.FriendMode.MailCallbacks.Value10 == axis10 &&
                progression.FriendMode.MailCallbacks.Value1C == axis1C,
                "Estimate must not persist native stack-local player-axis changes");
            Require(session.AcknowledgeNormalResult() == null &&
                story.Phase == LovePlusStoryModePhase.ReadyToExecute,
                "Estimate exit must not perform another execution query");
            return true;
        }

        private static void Require(bool value, string detail)
        {
            if (!value) throw new InvalidOperationException(detail);
        }
    }
}
