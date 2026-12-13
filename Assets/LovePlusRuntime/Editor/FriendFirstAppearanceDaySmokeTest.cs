using System;
using System.Linq;
using LovePlus.Demo;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendFirstAppearanceDaySmokeTest
    {
        private const ulong RinkoIntroduction = 0x10000000d3000000ul;

#if UNITY_EDITOR
        public static void RunRegressionFromCommandLine()
        {
            RunFromCommandLine();
            FriendConditionDatabaseSmokeTest.RunFromCommandLine();
            FriendScheduleQuerySelectionSmokeTest.RunFromCommandLine();
            FriendScheduleExecutionOrderSmokeTest.RunFromCommandLine();
            StoryModeSchedulerSmokeTest.RunFromCommandLine();
            StoryModeScheduledEventSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_FRIEND_FIRST_APPEARANCE_REGRESSION_OK");
        }
#endif

        public static void RunFromCommandLine()
        {
            Verify(LovePlusFriendConditionDatabase.LoadFromResources(), executeSlots: true);
            Debug.Log("LOVEPLUS_FRIEND_FIRST_APPEARANCE_DAY_OK");
        }

        // Original 4a31a4 -> 499d44 initializes Player+24 to 1; 4cdf24
        // advances it before the next directory. STAT's compensation gates
        // are counter >= 3 with one introduction, >= 5 with two.
        // These are component fixtures, not claims of full natural play.
        public static void Verify(LovePlusFriendConditionDatabase database, bool executeSlots = false)
        {
            foreach (var met in new[] { 1, 2 })
            {
                var thresholdDay = met == 1 ? 2 : 4; // Portable zero-based day.
                foreach (var day in new[] { thresholdDay - 1, thresholdDay })
                {
                    var progression = new LovePlusProgressionState(day: day);
                    var state = new ScenarioGameState();
                    state.WriteBitFlag(0x94000002u, 1);
                    if (met == 2) state.WriteBitFlag(0x81000002u, 1);
                    var before = state.CaptureSnapshot().random_state_words;
                    var context = new LovePlusFriendConditionContext(progression, state,
                        new LovePlusPlayerAbilityState(state), (day + 1) % 7, 2, 0x0c, -1);
                    var results = database.Evaluate("condition_000kby_appearance_00", context.Evaluate);
                    Require(results.Any(row => row.Token == RinkoIntroduction) == (day == thresholdDay),
                        "compensation gate: met=" + met + " zero-based day=" + day);
                    Require(before.SequenceEqual(state.CaptureSnapshot().random_state_words),
                        "first-appearance gate must not consume RNG");
                }
            }

            var p = new LovePlusProgressionState(day: 4);
            var s = new ScenarioGameState();
            s.WriteBitFlag(0x94000002u, 1);
            s.WriteBitFlag(0x81000002u, 1);
            var resolver = new LovePlusFriendScheduleEventResolver(database);
            var content = LovePlusStoryModeDemoContent.Create();
            var directory = new LovePlusScheduleCandidateBuilder(content, resolver).Build(p, s, 5, 1);
            var restaurant = directory.Slots[2].Candidates.Single(candidate =>
                candidate.Action.Category == 0x0e);
            Require(restaurant.EventState.Token == RinkoIntroduction,
                "day-five restaurant candidate must retain the compensation introduction");

            var story = new LovePlusStoryModeState();
            story.BeginOpening();
            story.CompleteOpening();
            story.SetSchedule(directory);
            var session = new LovePlusStoryModeSession(p, s, story, content, resolver);
            for (var slot = 0; slot < 4; slot++)
            {
                var category = slot < 2 ? 0x0b : slot == 2 ? 0x0e : 0x03;
                session.CommitCandidate(slot, directory.Slots[slot].Candidates.Select((candidate, index) =>
                    new { candidate, index }).First(row => row.candidate.Action.Category == category).index);
            }
            session.ConfirmSchedule();
            var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(p, s, 1, storyMode: story))));
            Require(loaded.Progression.Calendar.Day == 4 &&
                loaded.StoryMode.CurrentDaySchedule.Slots[2].CommittedCandidate.EventState.Token == RinkoIntroduction,
                "save/load must preserve the selected event and zero-based calendar");

            // Estimate's mail pulse loads Unity resources. The standalone Mono
            // harness verifies directory/codec; the Editor runner also executes.
            if (executeSlots)
            {
                session = new LovePlusStoryModeSession(loaded.Progression, loaded.ScenarioState,
                    loaded.StoryMode, content, resolver);
                for (var slot = 0; slot < 2; slot++)
                {
                    var execution = session.ExecuteNextSlot();
                    // Complete only the scheduler boundary; this fixture does not
                    // replay these earlier scripts' presentation or side effects.
                    if (execution.IsStoryEvent) session.CompleteScheduledEvent();
                    session.SettleNormalResult();
                    session.AcknowledgeNormalResult();
                }
                var introduction = session.ExecuteNextSlot();
                Require(introduction.IsStoryEvent && introduction.EventState.Token == RinkoIntroduction &&
                    loaded.Progression.Calendar.DayPart == 2 && loaded.StoryMode.LastNormalResult.NeedsSettlement,
                    "the confirmed evening event must execute before its ordinary Estimate");
                var pending = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState, 2, storyMode: loaded.StoryMode))));
                Require(new LovePlusStoryModeSession(pending.Progression, pending.ScenarioState,
                    pending.StoryMode, content, resolver).CurrentExecutingEvent.Token == RinkoIntroduction,
                    "save/load during the introduction must retain the same event");
            }

            // The real k000 entry writes an introduction flag. No repeat once
            // that producer has run; the direct library route needs no day gate.
            s.WriteBitFlag(0x8b000002u, 1);
            var contextAfter = new LovePlusFriendConditionContext(p, s, new LovePlusPlayerAbilityState(s), 5, 2, 0x0e, -1);
            Require(database.Evaluate("condition_000kby_appearance_00", contextAfter.Evaluate).Count == 0,
                "an introduced girl must not re-enter the compensation event");
            var earlyState = new ScenarioGameState();
            earlyState.WriteBitFlag(0x94000002u, 1);
            Require(resolver.ResolveBeforeActionEvent(new LovePlusProgressionState(), earlyState,
                new LovePlusPlayerAbilityState(earlyState), 1, 2, new LovePlusScheduleAction(0x0d))?.Token == RinkoIntroduction,
                "the direct first-appearance route must remain available before compensation");
            Require(!LovePlusFriendModeNativeRules.IsNoConfessionEndingDay(99) &&
                LovePlusFriendModeNativeRules.IsNoConfessionEndingDay(100),
                "the original >100 ending boundary must remain unchanged");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
