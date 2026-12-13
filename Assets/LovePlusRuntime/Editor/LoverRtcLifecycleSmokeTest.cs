using System;
using System.IO;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverRtcLifecycleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_LOVER_RTC_LIFECYCLE_OK");
        }

        public static void RunAll()
        {
            var progression = new LovePlusProgressionState(originalDate:
                new LovePlusOriginalCalendarDate(2042, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            progression.FriendMode.Complete(1);
            progression.LoverMode.CompleteConfession(1, progression.Relationship(1), progression.Calendar.OriginalDate);
            var story = new LovePlusStoryModeState();
            story.BeginOpening(); story.CompleteOpening(); story.CompleteFriendMode();
            var state = new ScenarioGameState();
            LovePlusSharedMapState.InitializeNewPlayer(state);
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            new LovePlusLoverMailFeelingClock(state).InitializeNewSave();
            new LovePlusLoverDateParentReturn(state).InitializeNewSave();
            LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            var host = Host(progression, state, story);
            var first = new DateTime(2012, 4, 9, 17, 30, 0);
            host.InitializeLoverHome(observedTime: first);
            Require(host.LoverCurrentDay.Date == first.Date && progression.Calendar.OriginalDate.Year == 2042,
                "Entering RTC reused or changed the accelerated Friend calendar.");
            var input = new LovePlusLoverFeelingTickInput(0, 0, 0, 4482, false, 0, 0, (flag, hour) => false);
            var expected = LovePlusLoverFeelingTick.Evaluate(128, 0, 1, 5, input);
            host.ObserveLoverClock(first.Date.AddHours(18));
            Require(progression.LoverMode.Feeling == expected, "Same-day original unit5 was not consumed.");
            var saved = Roundtrip(progression, state, story);
            host = Host(saved.Progression, saved.ScenarioState, saved.StoryMode);
            var before = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(saved.Progression, saved.ScenarioState, 1, DateTimeOffset.UnixEpoch, saved.StoryMode).progression);
            host.ObserveLoverClock(first.Date.AddHours(18));
            Require(JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(saved.Progression, saved.ScenarioState, 1, DateTimeOffset.UnixEpoch, saved.StoryMode).progression) == before,
                "Reloading the exact observed boundary consumed it twice.");
            // Sleep must finish at its saved timestamp before any RTC rollover.
            try { host.BeginLoverSleep(first.Date.AddHours(22), _ => throw new NotSupportedException("fixture pending")); }
            catch (NotSupportedException) { }
            Require(LovePlusFriendTimeFlags.IsClockFrozen(saved.ScenarioState), "Original Sleep context was not frozen.");
            host.ObserveLoverClock(first.Date.AddDays(1).AddHours(8));
            Require(host.LoverCurrentDay.Date == first.Date, "Pending sleep changed dates.");
            host.ContinueLoverSleep(_ => null);
            Require(!LovePlusFriendTimeFlags.IsClockFrozen(saved.ScenarioState), "Completed Sleep did not return to the RTC Home clock.");
            var next = first.Date.AddDays(1).AddHours(8);
            // First finish old unit6 with yesterday's counters, then use the
            // advanced counters for today's units1,2 (4cf2e0).
            expected = LovePlusLoverFeelingTick.Evaluate(expected, 0, 1, 6, input);
            //4cf018 applies the actual daily relationship helper between
            //yesterday's last tick and today's first tick, with advanced+a4.
            expected = saved.Progression.LoverMode.DailyRelationship.Copy().AdvanceDays(1,
                expected, 0, saved.Progression.LoverMode.CharacterType.Value, 1);
            input = new LovePlusLoverFeelingTickInput(1, 1, 1, 4483, false, 1, 0, (flag, hour) => false);
            expected = LovePlusLoverFeelingTick.Evaluate(expected, 0, 1, 1, input);
            expected = LovePlusLoverFeelingTick.Evaluate(expected, 0, 1, 2, input);
            host.ObserveLoverClock(next);
            Require(saved.Progression.LoverMode.Feeling == expected && host.LoverCurrentDay.Date == next.Date &&
                host.LoverCurrentDay.ElapsedDays == 1 && saved.Progression.Calendar.Day == 0 &&
                saved.Progression.Calendar.OriginalDate.Year == 2042, "RTC rollover mixed owners or tick order.");
            new LovePlusLoverStatisticsState(saved.ScenarioState).TryReadClockFeelingOwners(
                out var a4, out var e0, out var f4, out var contact, out _);
            Require(a4 == 1 && e0 == 1 && f4 == 1 && contact == 1, "RTC counters did not advance exactly once.");
            Require(saved.Progression.LoverMode.FashionRelationship.value_70 == 8 &&
                saved.Progression.LoverMode.FashionRelationship.growth_value_7c == 1,
                "Original RTC hair growth did not follow4cf018 once.");
            saved = Roundtrip(saved.Progression, saved.ScenarioState, saved.StoryMode);
            host = Host(saved.Progression, saved.ScenarioState, saved.StoryMode);
            Require(host.LoverCurrentDay.ObservedAt == next && host.LoverCurrentDay.ElapsedDays == 1,
                "Full codec lost the independent RTC boundary.");
            host.ObserveLoverClock(first);
            Require(host.LoverCurrentDay.ObservedAt == first && host.LoverCurrentDay.IsEmpty &&
                host.LoverCurrentDay.ElapsedDays == 1 && saved.StoryMode.LoverDiary.Current.Date == first.Date,
                "Ordinary backwards RTC did not reset only the current day owners.");
            new LovePlusLoverStatisticsState(saved.ScenarioState).TryReadClockFeelingOwners(
                out a4, out e0, out f4, out contact, out _);
            Require(a4 == 1 && e0 == 1 && f4 == 1 && contact == 1,
                "Ordinary backwards RTC incorrectly reversed or cleared daily counters.");
            const uint flag = 0x04000005;
            LovePlusFriendTimeFlags.SetClock(saved.ScenarioState, 1, 8, 0);
            LovePlusFriendTimeFlags.Add(saved.ScenarioState, flag, 2);
            LovePlusFriendTimeFlags.Add(saved.ScenarioState, flag, 4);
            Require(LovePlusFriendTimeFlags.IsEnabled(saved.ScenarioState, flag, 7, 23, 0) &&
                !LovePlusFriendTimeFlags.IsEnabled(saved.ScenarioState, flag, 8, 0, 0) &&
                !LovePlusFriendTimeFlags.IsEnabled(saved.ScenarioState, flag, 2, 8, 1),
                "RTC time flag did not extend its original mode0 deadline.");
            Require(!LovePlusFriendTimeFlags.TestAndExpire(saved.ScenarioState, flag, 8, 0, 0) &&
                !LovePlusFriendTimeFlags.IsEnabled(saved.ScenarioState, flag, 1, 0, 0),
                "25ce00 failed to clear the expired time flag.");
        }

        private static LovePlusStoryModeSession Host(LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusStoryModeState story) =>
            new LovePlusStoryModeSession(progression, state, story, LovePlusStoryModeDemoContent.Create(),
                new LovePlusFriendScheduleEventResolver(LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(
                    Path.Combine(Directory.GetCurrentDirectory(), "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")))));
        private static LovePlusLoadedSave Roundtrip(LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusStoryModeState story) =>
            LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, story))));
        private static void Require(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
        }
    }
}
