using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverMainEventLiveOwnerSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var resolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
            var failures = new HashSet<string>();
            var count = 0;
            for (var girl = 0; girl < 3; girl++)
            foreach (var month in new[] { 1, 4, 7, 10 })
            for (var slot = 0; slot < 4; slot++)
            foreach (var category in Enumerable.Range(3, 17).Select(value => (byte)value))
            foreach (var grade in new byte[] { 0, 2, 4 })
            {
                var date = LovePlusLoverScheduleDirectory.SlotTime(new DateTime(2026, month, 16), slot);
                var state = new ScenarioGameState();
                new LovePlusPlayerAbilityState(state).InitializeOriginalDefaults();
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
                var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                    date.Year, date.Month, date.Day, LovePlusOriginalCalendarDateSeed.Id));
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                var document = LovePlusSaveCodec.Capture(progression, state, 0);
                document.progression.profile_confession_date = date.AddDays(-1).ToString("O");
                progression = LovePlusSaveCodec.Restore(document).Progression;
                var daySnapshot = LovePlusLoverDayState.CreateFreshClock(date).CaptureSnapshot();
                var plan = LovePlusLoverSchedulePlanState.CreateFresh();
                var selections = Enumerable.Range(0, 4).Select(_ => new LovePlusScheduleAction(category)).ToArray();
                if (!plan.TryApplySelection(selections, progression.PlayerActive.Copy(), null, null, out _))
                    throw new InvalidOperationException("Main event fixture plan failed.");
                plan.SetNativeSlotState(slot, grade, 0, 0, 1);
                daySnapshot.plan = plan.CaptureSnapshot();
                for (var index = 0; index < 4; index++)
                { daySnapshot.categories[index] = category; daySnapshot.grades[index] = (byte)plan.Grade(index); }
                var day = LovePlusLoverDayState.Restore(daySnapshot);
                var profile = LovePlusPlayerProfile.CreateDefault();
                var calendar = new LovePlusLoverCalendar(profile, progression.ProfileConfessionDate, girl);
                var weather = LovePlusLoverWeatherResolver.TryApply(state, date, calendar.ForcedSunny(date));
                var input = new LovePlusLoverDreamProgressionInput(progression, date,
                    bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                    scenarioState: state, playerProfile: profile, weatherAvailable: weather,
                    currentDay: day, calendarEnabled: true)
                {
                    CurrentActionCategory = category, PreviousActionCategory = slot == 0 ? (byte)0 : category,
                    CurrentActionGrade = grade, IsFriendContext = false, IgnoreFixedStudySessionCapacity = true
                };
                var context = new LovePlusLoverDreamConditionContext(state, input);
                try
                {
                    var selected = resolver.ResolveMain(date, context.Evaluate, null,
                        bound => (int)state.NextRandom((uint)bound));
                    if (selected == null || selected.Type != 3) throw new InvalidOperationException("Main descriptor missing.");
                    count++;
                }
                catch (NotSupportedException exception) { failures.Add(exception.Message); }
            }
            if (failures.Count > 0)
                throw new InvalidOperationException("Main live owner queries incomplete: " + string.Join("; ", failures));
            Debug.Log("LOVEPLUS_LOVER_MAIN_LIVE_OWNERS_OK queries=" + count);
        }
    }
}
