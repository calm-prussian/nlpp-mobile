using System;
using System.Linq;
using LovePlus.Demo;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverHomeLifecycleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_LOVER_HOME_LIFECYCLE_OK");
        }

        public static void RunAll()
        {
            var progression = new LovePlusProgressionState(originalDate:
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            progression.FriendMode.Complete(1);
            progression.LoverMode.CompleteConfession(1, progression.Relationship(1), progression.Calendar.OriginalDate);
            var story = new LovePlusStoryModeState();
            story.BeginOpening();
            story.CompleteOpening();
            story.CompleteFriendMode();
            var state = new ScenarioGameState();
            var host = Host(progression, state, story);
            Require(host.LoverCurrentDay == null, "Missing legacy owner must remain unknown.");
            host.EnterLoverHome();
            var legacy = Roundtrip(progression, state, story);
            Require(legacy.StoryMode.LoverCurrentDay == null, "Saving Home fabricated missing action history.");
            host.InitializeLoverHome(enterHome: false, observedTime: new DateTime(2012, 4, 9, 22, 0, 0));
            Require(Enumerable.Range(0, 4).All(slot => host.LoverCurrentDay.Grade(slot) == 5 &&
                host.LoverCurrentDay.Category(slot) == 0), "Fresh action constructor differs from original ARM.");
            Reject(() => host.InitializeLoverHome(), "Repeated fresh constructor");
            var loaded = Roundtrip(progression, state, story);
            host = Host(loaded.Progression, loaded.ScenarioState, loaded.StoryMode);
            Require(host.LoverCurrentDay.Date == new DateTime(2012, 4, 9), "Full codec lost current-day date.");
            var date = new DateTime(2012, 4, 9, 22, 0, 0);
            var calls = 0;
            // Explicit empty selection verifies the actual home/sleep handoff;
            // it does not claim all natural dream predicates are eligible.
            host.BeginOrContinueLoverSleep(date, _ => { calls++; return null; });
            Require(calls == 2 && loaded.Progression.LoverMode.CurrentSleep.IsComplete &&
                loaded.Progression.Calendar.Day == 0, "Empty sleep did not preserve the RTC date boundary.");
            loaded = Roundtrip(loaded.Progression, loaded.ScenarioState, loaded.StoryMode);
            host = Host(loaded.Progression, loaded.ScenarioState, loaded.StoryMode);
            Require(host.BeginOrContinueLoverSleep(date.AddMinutes(10), _ =>
                throw new InvalidOperationException("Repeated sleep rerolled")) == null,
                "The same completed night must be idempotent.");
            var malformed = LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState,
                1, DateTimeOffset.UnixEpoch, loaded.StoryMode);
            malformed.story_mode.lover_current_day.date = "2012-04-10";
            Reject(() => LovePlusSaveCodec.Restore(malformed), "Mismatched RTC timestamp owner");
        }

        private static LovePlusStoryModeSession Host(LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusStoryModeState story) =>
            new LovePlusStoryModeSession(progression, state, story, LovePlusStoryModeDemoContent.Create());
        private static LovePlusLoadedSave Roundtrip(LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusStoryModeState story) =>
            LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, story))));
        private static void Reject(Action action, string label)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            catch (FormatException) { return; }
            throw new InvalidOperationException(label + " was accepted.");
        }
        private static void Require(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
        }
    }
}
