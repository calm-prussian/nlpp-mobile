using System;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryModeFourteenDayProgressionSmokeTest
    {
        [MenuItem("LovePlus/Verify Story Mode Fourteen Day Progression")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog(
                "LovePlus",
                "Story Mode fourteen-day progression passed.",
                "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_STORY_MODE_FOURTEEN_DAY_PROGRESSION_OK");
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
            TestUnseenEventsRemainEligibleAtDayFourteen();
            TestCompletedEventDoesNotReturn();
            TestApprovedManakaEventsUnlockInSequence();
            TestStalePlanningScheduleRefreshes();
        }

        private static void TestUnseenEventsRemainEligibleAtDayFourteen()
        {
            var progression = new LovePlusProgressionState(day: 14);
            var schedule = new LovePlusScheduleCandidateBuilder(
                    LovePlusStoryModeDemoContent.Create(), null)
                .Build(
                    progression,
                    new ScenarioGameState(),
                    dayKind: progression.Calendar.Day % 7,
                    generationRevision: 1);
            var heroineIndices = schedule.Slots
                .SelectMany(slot => slot.Candidates)
                .Where(candidate => candidate.EventState.IsEvent)
                .Select(candidate => candidate.EventState.HeroineIndex)
                .OrderBy(value => value)
                .ToArray();

            Require(
                heroineIndices.SequenceEqual(new[] { 0, 1, 2 }),
                "all three unseen development events remain candidates on day fourteen");
        }

        private static void TestCompletedEventDoesNotReturn()
        {
            var root = Path.Combine(
                Path.GetTempPath(),
                "loveplus-story-fourteen-day-" + Guid.NewGuid().ToString("N"));
            try
            {
                var persistent = new LovePlusPersistentSession(
                    new LovePlusJsonSaveStore(root));
                persistent.BeginEvent(
                    LovePlusStoryModeDemoContent.DevelopmentManakaTennisEventId);
                persistent.CompleteEvent(recordCompletion: true);

                var schedule = new LovePlusScheduleCandidateBuilder(
                        LovePlusStoryModeDemoContent.Create(), null)
                    .Build(
                        persistent.Progression,
                        persistent.ScenarioState,
                        dayKind: 0,
                        generationRevision: 1);
                var eventIds = schedule.Slots
                    .SelectMany(slot => slot.Candidates)
                    .Where(candidate => candidate.EventState.IsEvent)
                    .Select(candidate => candidate.EventState.StableEventId)
                    .ToArray();

                Require(
                    !eventIds.Contains(
                        LovePlusStoryModeDemoContent.DevelopmentManakaTennisEventId),
                    "a completed event is not generated again");
                Require(
                    eventIds.Contains(
                        LovePlusStoryModeDemoContent.DevelopmentRinkoLibraryEventId) &&
                    eventIds.Contains(
                        LovePlusStoryModeDemoContent.DevelopmentNeneRestaurantEventId),
                    "other unseen events remain available");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, recursive: true);
                }
            }
        }

        private static void TestStalePlanningScheduleRefreshes()
        {
            var fullContent = LovePlusStoryModeDemoContent.Create();
            var staleContent = new LovePlusScheduleContent(
                fullContent.NormalActions,
                Array.Empty<LovePlusStoryEventCondition>());
            var progression = new LovePlusProgressionState(day: 14);
            var gameState = new ScenarioGameState();
            var story = new LovePlusStoryModeState();
            var staleSession = new LovePlusStoryModeSession(
                progression,
                gameState,
                story,
                staleContent,
                null);
            staleSession.BeginOpening();
            staleSession.CompleteOpeningAndBuildSchedule(dayKind: 0);
            story.CurrentDaySchedule.Commit(0, 0);

            var refreshedSession = new LovePlusStoryModeSession(
                progression,
                gameState,
                story,
                fullContent,
                null);
            Require(
                refreshedSession.RefreshPlanningScheduleIfEventSetChanged(dayKind: 0),
                "a stale planning schedule reports that its event set changed");
            Require(
                story.CurrentDaySchedule.Slots
                    .SelectMany(slot => slot.Candidates)
                    .Count(candidate => candidate.EventState.IsEvent) == 3,
                "refresh replaces the stale schedule with all eligible events");
            Require(
                story.CurrentDaySchedule.Slots.All(slot => slot.CommittedIndex == -1),
                "refresh clears obsolete selections before the player confirms");
            Require(
                !refreshedSession.RefreshPlanningScheduleIfEventSetChanged(dayKind: 0),
                "an up-to-date planning schedule is left untouched");
        }

        private static void TestApprovedManakaEventsUnlockInSequence()
        {
            var expected = new[]
            {
                LovePlusStoryModeDemoContent.DevelopmentManakaTennisEventId,
                LovePlusStoryModeDemoContent.DevelopmentManakaClubBurgerEventId,
                LovePlusStoryModeDemoContent.DevelopmentManakaRestaurantTalkEventId,
                LovePlusStoryModeDemoContent.DevelopmentManakaDoublesNoticeEventId,
                LovePlusStoryModeDemoContent.DevelopmentManakaDoublesDayEventId
            };
            var root = Path.Combine(
                Path.GetTempPath(),
                "loveplus-story-manaka-sequence-" + Guid.NewGuid().ToString("N"));
            try
            {
                var persistent = new LovePlusPersistentSession(
                    new LovePlusJsonSaveStore(root));
                var builder = new LovePlusScheduleCandidateBuilder(
                    LovePlusStoryModeDemoContent.Create(), null);
                for (var index = 0; index < expected.Length; index++)
                {
                    var schedule = builder.Build(
                        persistent.Progression,
                        persistent.ScenarioState,
                        dayKind: 0,
                        generationRevision: index + 1);
                    var manakaEvents = schedule.Slots
                        .SelectMany(slot => slot.Candidates)
                        .Where(candidate =>
                            candidate.EventState.IsEvent &&
                            candidate.EventState.HeroineIndex == 0)
                        .Select(candidate => candidate.EventState.StableEventId)
                        .ToArray();
                    Require(
                        manakaEvents.SequenceEqual(new[] { expected[index] }),
                        "only the next approved Manaka event is eligible at step " + index);
                    persistent.BeginEvent(expected[index]);
                    persistent.CompleteEvent(recordCompletion: true);
                }

                var completedSchedule = builder.Build(
                    persistent.Progression,
                    persistent.ScenarioState,
                    dayKind: 0,
                    generationRevision: expected.Length + 1);
                Require(
                    completedSchedule.Slots
                        .SelectMany(slot => slot.Candidates)
                        .All(candidate =>
                            !candidate.EventState.IsEvent ||
                            candidate.EventState.HeroineIndex != 0),
                    "the Manaka demo chain stops after its final approved event");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, recursive: true);
                }
            }
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Story Mode fourteen-day progression smoke failed: " + label);
            }
        }
    }
}
