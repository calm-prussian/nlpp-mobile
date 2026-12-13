using System;
using System.Linq;
using LovePlus.Demo;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryModeDemoFlowSmokeTest
    {
        [MenuItem("LovePlus/Verify Story Mode Demo Flow M4")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Story Mode demo flow M4 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_STORY_MODE_DEMO_FLOW_M4_OK");
        }

        private static void RunAll()
        {
            var content = LovePlusStoryModeDemoContent.Create();
            Require(content.NormalActions.Count == 17, "seventeen original ordinary categories");
            Require(content.NormalActions.Select(value => value.Action.Category)
                    .SequenceEqual(new byte[]
                    {
                        0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09,
                        0x0a, 0x0b, 0x0c, 0x0d, 0x0e, 0x13, 0x1f, 0x20, 0x21
                    }),
                "stable action category ordering");
            Require(content.IsReleaseReady,
                "the staged content records are verified independently of evidence blockers");

            var progression = new LovePlusProgressionState();
            var scenarioState = new ScenarioGameState();
            var story = new LovePlusStoryModeState(new LovePlusPlayerProfile(
                "高橋", "一郎", "たかはし", "いちろう", 7, 22));
            var session = new LovePlusStoryModeSession(
                progression, scenarioState, story, content);
            session.BeginOpening();

            var beforeOpening = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(
                progression,
                scenarioState,
                revision: 1,
                savedAt: DateTimeOffset.Parse("2026-07-22T12:00:00Z"),
                storyMode: story));
            Require(beforeOpening.StoryMode.Phase == LovePlusStoryModePhase.Opening &&
                    beforeOpening.StoryMode.Profile.DisplayName == "高橋 一郎",
                "new-game profile resumes immediately before p000");

            session = new LovePlusStoryModeSession(
                beforeOpening.Progression,
                beforeOpening.ScenarioState,
                beforeOpening.StoryMode,
                content);
            var schedule = session.CompleteOpeningAndBuildSchedule(dayKind: 0);
            Require(schedule.Slots.All(value => value.Candidates.Count == 5),
                "p000 hands off to the five original ordinary candidates per slot");
            for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                session.CommitCandidate(slot, slot);
            }
            session.ConfirmSchedule();

            for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                var execution = session.ExecuteNextSlot();
                if (execution.IsStoryEvent) session.CompleteScheduledEvent();
                Require(execution.Slot == slot &&
                        beforeOpening.StoryMode.Phase == LovePlusStoryModePhase.PresentingNormalResult &&
                        beforeOpening.StoryMode.LastNormalResult != null,
                    "normal action result is persisted for slot " + slot);
                session.SettleNormalResult();
                var followup = session.AcknowledgeNormalResult();
                if (followup != null)
                {
                    session.CompleteScheduledEvent();
                }
            }
            Require(beforeOpening.Progression.Calendar.Day == 0 &&
                    beforeOpening.Progression.Calendar.DayPart == 3 &&
                    beforeOpening.StoryMode.Phase == LovePlusStoryModePhase.DayComplete,
                "four result acknowledgements stop at the sleep state");
            session.SleepAndBuildNextDay();
            Require(beforeOpening.StoryMode.Phase == LovePlusStoryModePhase.Planning &&
                    beforeOpening.Progression.Calendar.Day == 1 &&
                    beforeOpening.Progression.Calendar.DayPart == 0 &&
                    beforeOpening.StoryMode.CurrentDaySchedule.GameDay == 1,
                "sleep advances the date and returns the next day to planning");
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Story Mode demo flow M4 smoke failed: " + label);
            }
        }
    }
}
