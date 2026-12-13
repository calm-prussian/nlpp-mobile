using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverLiveSleepSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var resolver = LovePlusLoverSleepEventResolver.LoadFromResources();
            var observations = new System.Collections.Generic.List<object>();
            // Explicit new-relationship boundary fixtures. Every condition reads
            // a real initialized owner; no predicate result is overridden.
            for (var girl = 0; girl < 3; girl++)
            for (var month = 1; month <= 12; month++)
            {
                var date = new DateTime(2026, month, 16, 23, 0, 0);
                var progression = new LovePlusProgressionState(originalDate:
                    new LovePlusOriginalCalendarDate(date.Year, date.Month, date.Day, LovePlusOriginalCalendarDateSeed.Id));
                var snapshot = LovePlusSaveCodec.Capture(progression, new ScenarioGameState(), 0);
                snapshot.progression.profile_confession_date = date.ToString("O");
                progression = LovePlusSaveCodec.Restore(snapshot).Progression;
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                var state = new ScenarioGameState();
                new LovePlusPlayerAbilityState(state).InitializeOriginalDefaults();
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
                var profile = LovePlusPlayerProfile.CreateDefault();
                var calendar = new LovePlusLoverCalendar(profile, progression.ProfileConfessionDate, girl);
                if (!LovePlusLoverWeatherResolver.TryApply(state, date, calendar.ForcedSunny(date)))
                    throw new InvalidOperationException("New relationship weather is unavailable.");
                var input = new LovePlusLoverDreamProgressionInput(progression, date,
                    bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                    scenarioState: state, playerProfile: profile, weatherAvailable: true,
                    currentDay: LovePlusLoverDayState.CreateFresh(date), calendarEnabled: true) { IgnoreFixedStudySessionCapacity = true };
                var context = new LovePlusLoverDreamConditionContext(state, input);
                var candidates = resolver.Collect(context.Evaluate);
                observations.Add(new { girl, month, candidates = candidates.Select(c => c.Result.Token.ToString("x16")).ToArray() });
            }
            var directory = Path.Combine(Application.dataPath, "../build/lover-completion");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "live-sleep-report.json"), JsonConvert.SerializeObject(new
            {
                scope = "36 fresh relationship boundary fixtures with actual initialized owners and original refine/STAT; no eligibility overrides, not full natural playthroughs",
                observations
            }, Formatting.Indented));
            Debug.Log("LOVEPLUS_LOVER_LIVE_SLEEP_OK: 36 real-owner condition queries");
        }
    }
}
