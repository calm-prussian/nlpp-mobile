using System;
using System.Linq;
using LovePlus.Demo;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryModeHeroineCoverageSmokeTest
    {
        [MenuItem("LovePlus/Verify Story Mode Heroine Coverage M8")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Story Mode heroine coverage M8 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_STORY_MODE_HEROINE_COVERAGE_M8_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        internal static void RunAll()
        {
            var content = LovePlusStoryModeDemoContent.Create();
            var routes = LovePlusStoryModeDemoContent.CreateRouteCatalog();
            Require(content.EventConditions.Count == 7 && routes.Routes.Count == 10,
                "seven conditional events plus three native category-0x21 routes exist");
            Require(content.EventConditions.Select(value => value.EventState.HeroineIndex)
                    .Distinct().OrderBy(value => value).SequenceEqual(new[] { 0, 1, 2 }),
                "all heroine indices are covered");
            Require(content.EventConditions.Select(value => value.EventState.Token)
                    .Distinct().Count() == content.EventConditions.Count &&
                    content.EventConditions.Select(value => value.Id).Distinct().Count() ==
                    content.EventConditions.Count,
                "tokens and stable event ids are unique");
            Require(content.EventConditions.All(value =>
                    value.Status == LovePlusStoryContentStatus.Provisional) &&
                    routes.Routes.All(value =>
                        value.Status == LovePlusStoryContentStatus.Verified),
                "development eligibility remains provisional while route identities are verified");

            var progression = new LovePlusProgressionState();
            var scenarioState = new ScenarioGameState();
            var story = new LovePlusStoryModeState(new LovePlusPlayerProfile(
                "测试", "主人公", "てすと", "しゅじんこう", 7, 22));
            var session = new LovePlusStoryModeSession(
                progression, scenarioState, story, content, null);
            session.BeginOpening();
            var schedule = session.CompleteOpeningAndBuildSchedule(dayKind: 0);
            for (var slot = 0; slot < 3; slot++)
            {
                var heroine = slot;
                var candidateIndex = schedule.Slots[slot].Candidates.ToList().FindIndex(value =>
                    value.EventState.IsEvent &&
                    value.EventState.HeroineIndex == heroine);
                Require(candidateIndex >= 0, $"heroine {heroine} candidate appears in slot {slot}");
                session.CommitCandidate(slot, candidateIndex);
            }
            session.CommitCandidate(3, 0);
            session.ConfirmSchedule();

            for (var heroine = 0; heroine < 3; heroine++)
            {
                var execution = session.ExecuteNextSlot();
                Require(execution.IsStoryEvent &&
                        execution.EventState.HeroineIndex == heroine &&
                        progression.Calendar.DayPart == heroine,
                    $"heroine {heroine} uses the scheduled-event branch");
                var route = routes.Require(execution.EventState);
                var packaged = LovePlusDemoStoryFlow.Default.RequireScenarioRoute(
                    route.SceneId, route.ObjectIndex, route.ScenarioIrFile);
                Require(packaged.ObjectIndex == 0 && route.EntrySelector == 0,
                    $"heroine {heroine} route resolves to an exact packaged entry");
                session.CompleteScheduledEvent();
                Require(schedule.Slots[heroine].Grade ==
                        LovePlusScheduleSlot.UnresolvedGrade,
                    $"heroine {heroine} event does not receive an ordinary grade");
            }

            var normal = session.ExecuteNextSlot();
            Require(!normal.IsStoryEvent && progression.Calendar.DayPart == 3 &&
                    progression.Calendar.Day == 0,
                "ordinary final slot remains in the current day until sleep");
            session.SettleNormalResult();
            session.AcknowledgeNormalResult();
            Require(story.Phase == LovePlusStoryModePhase.DayComplete,
                "three-route development day closes through the common scheduler");
            session.SleepAndBuildNextDay();
            Require(progression.Calendar.DayPart == 0 &&
                    progression.Calendar.Day == 1,
                "sleep advances the three-route development day exactly once");
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Story Mode heroine coverage M8 smoke failed: " + label);
            }
        }
    }
}
