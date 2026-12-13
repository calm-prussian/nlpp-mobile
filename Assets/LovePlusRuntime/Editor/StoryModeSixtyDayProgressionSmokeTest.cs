using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Demo;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryModeSixtyDayProgressionSmokeTest
    {
        private const int SimulatedDayCount = 60;

        [MenuItem("LovePlus/Verify Story Mode Sixty Day Progression")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog(
                "LovePlus",
                "Story Mode sixty-day progression passed.",
                "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_STORY_MODE_SIXTY_DAY_PROGRESSION_OK");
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
            for (var openingGirl = 0; openingGirl <
                 LovePlusProgressionState.GirlCount; openingGirl++)
            {
                RunForOpeningGirl(openingGirl);
            }
        }

        private static void RunForOpeningGirl(int openingGirl)
        {
            var startDate = new DateTime(2026, 4, 6);
            var progression = new LovePlusProgressionState(
                originalDate: LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(startDate));
            progression.OpeningProfile.SetCharacter(openingGirl);
            progression.OpeningProfile.SetInitialSeason(
                progression.Calendar.OriginalDate.SeasonIndex);
            var scenarioState = new ScenarioGameState();
            // The actual p000 branch must establish the initial encounter;
            // a pre-written flag would conceal a broken script side effect.
            ScenarioRuntimeSmokeTest.ExecuteFriendFirstAppearanceTokenForTest(
                0x1000000000000000ul, scenarioState, openingGirl);
            Require(
                Enumerable.Range(0, LovePlusProgressionState.GirlCount).All(index =>
                    LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(
                        checked((uint)index), scenarioState) ==
                    (index == openingGirl)) &&
                scenarioState.ReadEncounterLog(0) == openingGirl,
                $"p000 did not establish exactly opening girl {openingGirl}");
            var abilities = new LovePlusPlayerAbilityState(scenarioState);
            for (var index = 0; index < LovePlusPlayerAbilityState.AbilityCount; index++)
            {
                abilities.Set(index, 200);
            }
            // This long-run test covers an already active selectable quest.
            // Natural no-icon quest activation is independently exercised by
            // StoryModeScheduledEventSmokeTest with original conditions and
            // deterministic native RNG seeds.
            LovePlusFriendQuestState.Activate(scenarioState, 120);
            var story = new LovePlusStoryModeState();
            var originalEvents = new LovePlusFriendScheduleEventResolver(
                LovePlusFriendConditionDatabase.LoadFromResources());
            var session = new LovePlusStoryModeSession(
                progression,
                scenarioState,
                story,
                LovePlusStoryModeDemoContent.Create(),
                originalEvents);

            session.BeginOpening();
            session.CompleteOpeningAndBuildSchedule(
                LovePlusFriendModeDayKindResolver.Resolve(
                    progression.Calendar));

            var scheduledEventCount = 0;
            var questionMarkCount = 0;
            var heroineMarkerCount = 0;
            var followupEventCount = 0;
            var firstAppearances = new HashSet<int>();
            for (var day = 0; day < SimulatedDayCount; day++)
            {
                Require(
                    story.Phase == LovePlusStoryModePhase.Planning &&
                    story.CurrentDaySchedule != null &&
                    story.CurrentDaySchedule.GameDay == day &&
                    story.CurrentDaySchedule.Slots.Count ==
                        LovePlusCalendarState.OriginalDayPartCount,
                    $"day {day} did not enter four-slot planning");

                foreach (var slot in story.CurrentDaySchedule.Slots)
                {
                    Require(slot.Candidates.Count > 0, $"day {day} slot {slot.Slot} is empty");
                    var eventIndex = slot.Candidates
                        .Select((candidate, index) => new { candidate, index })
                        .LastOrDefault(value => value.candidate.EventState.IsEvent)?.index;
                    var candidateIndex = eventIndex ??
                        slot.Candidates
                            .Select((candidate, index) => new { candidate, index })
                            .Where(value => value.candidate.Source ==
                                LovePlusScheduleCandidateSource.Normal)
                            .Select(value => value.index)
                            .ElementAt((day + slot.Slot) % slot.Candidates.Count(value =>
                                value.Source == LovePlusScheduleCandidateSource.Normal));
                    session.CommitCandidate(slot.Slot, candidateIndex);
                }
                session.ConfirmSchedule();

                var executedSlots = 0;
                while (story.Phase == LovePlusStoryModePhase.ReadyToExecute)
                {
                    Require(++executedSlots <= LovePlusCalendarState.OriginalDayPartCount,
                        $"day {day} repeated a schedule slot");
                    var slot = story.CurrentDaySchedule.NextExecutableSlot().Slot;
                    var execution = session.ExecuteNextSlot();
                    Require(execution.Slot == slot, $"day {day} executed slots out of order");
                    if (execution.IsStoryEvent)
                    {
                        scheduledEventCount++;
                        if (story.LastNormalResult?.NeedsSettlement == true &&
                            !story.CurrentDaySchedule.Slots[slot].CommittedCandidate.EventState.IsEvent)
                            followupEventCount++;
                        if (story.CurrentDaySchedule.Slots[slot].CommittedCandidate.Source ==
                            LovePlusScheduleCandidateSource.PartQuest)
                        {
                            questionMarkCount++;
                            if (LovePlusStoryScheduleIconPlayer.EventFaceResourceFor(
                                    story.CurrentDaySchedule.Slots[slot].CommittedCandidate) != null)
                            {
                                heroineMarkerCount++;
                            }
                        }
                        if (TryFirstAppearanceGirl(execution.EventState.Token, out var girl))
                        {
                            ScenarioRuntimeSmokeTest
                                .ExecuteFriendFirstAppearanceTokenForTest(
                                    execution.EventState.Token,
                                    scenarioState);
                            firstAppearances.Add(girl);
                        }
                        session.CompleteScheduledEvent();
                    }
                    if (story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                    {
                        Require(
                            story.LastNormalResult != null &&
                            story.LastNormalResult.ResultingAbilities.Count ==
                                LovePlusPlayerAbilityState.AbilityCount,
                            $"day {day} slot {slot} did not settle its normal action");
                        session.SettleNormalResult();
                        var followup = session.AcknowledgeNormalResult();
                        if (followup != null)
                        {
                            followupEventCount++;
                            session.CompleteScheduledEvent();
                        }
                    }
                }

                Require(
                    story.Phase == LovePlusStoryModePhase.DayComplete &&
                    story.CurrentDaySchedule.IsComplete &&
                    progression.Calendar.Day == day &&
                    progression.Calendar.DayPart ==
                        LovePlusCalendarState.OriginalDayPartCount - 1 &&
                    Enumerable.Range(0, LovePlusPlayerAbilityState.AbilityCount)
                        .All(index => abilities.Get(index) >= 0 && abilities.Get(index) <= 255),
                    $"day {day} did not settle cleanly");

                if (day + 1 < SimulatedDayCount)
                {
                    session.SleepAndBuildNextDay();
                }
            }

            Require(
                progression.Calendar.OriginalDate.HasSameDate(
                    LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(
                        startDate,
                        SimulatedDayCount - 1)) &&
                progression.Calendar.OriginalDate.SeasonIndex == 1,
                "the sixty-day calendar did not cross spring into summer exactly");
            Require(
                scheduledEventCount > 0 && questionMarkCount > 0 &&
                heroineMarkerCount > 0 && followupEventCount > 0,
                $"long run missed an original event path: scheduled={scheduledEventCount}, " +
                $"question={questionMarkCount}, heroineMarker={heroineMarkerCount}, " +
                $"followup={followupEventCount}");
            Require(
                firstAppearances.SetEquals(
                    Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                        .Where(index => index != openingGirl)) &&
                LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(0, scenarioState) &&
                LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(1, scenarioState) &&
                LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(2, scenarioState),
                $"opening girl {openingGirl}: sixty days did not reach both others");
        }

        private static bool TryFirstAppearanceGirl(ulong token, out int girl)
        {
            switch (token)
            {
                case 0x10000000c9000000ul: girl = 0; return true;
                case 0x10000000d3000000ul: girl = 1; return true;
                case 0x10000000dd000000ul: girl = 2; return true;
                default: girl = -1; return false;
            }
        }

        private static void Require(bool condition, string detail)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Story Mode sixty-day progression smoke failed: " + detail);
            }
        }
    }
}
