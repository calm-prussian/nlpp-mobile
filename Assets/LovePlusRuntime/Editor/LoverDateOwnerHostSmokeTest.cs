using System;
using LovePlus.Demo;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateOwnerHostSmokeTest
    {
        private static readonly DateTime Observed = new DateTime(2020, 1, 1);
        private static readonly DateTime Accepted = new DateTime(2020, 1, 4, 22, 31, 12);

        public static void RunFromCommandLine()
        {
            var coda = new uint[] { 0x94000036, 0x8b000036, 0x81000036 };
            var blockers = new uint[] { 0x01000020, 0x02000020, 0x03000020 };
            for (var girl = 0; girl < 3; girl++)
            for (var type = 0; type < 3; type++)
            foreach (var blocked in new[] { false, true })
            {
                var loaded = Fixture(girl, 3, 0);
                loaded.ScenarioState.WriteBitFlag(coda[girl] + (uint)type, 1);
                if (blocked) loaded.ScenarioState.WriteBitFlag(blockers[girl], 1);
                loaded.Progression.LoginDayCounter.TryObserveDate(Observed.AddDays(2));
                var host = Host(loaded);
                host.AbortScheduledEvent("Injected coda interruption");
                Require(!loaded.Progression.ProfileConfessionDate.HasValue, "Failed coda wrote its date.");
                Require(loaded.Progression.ProfileGirl == uint.MaxValue, "Failed coda wrote Profile+34.");
                loaded = Roundtrip(loaded);
                host = Host(loaded);
                host.RecoverFromFault();
                host.CompleteScheduledEvent();
                loaded = Roundtrip(loaded);
                Require(loaded.Progression.ProfileConfessionDate == (blocked ? (DateTime?)null : Accepted),
                    "Ordinary coda clock/refusal gate differs.");
                Require(loaded.Progression.ProfileGirl == (blocked ? uint.MaxValue : (uint)girl), "Accepted coda/blocked Profile+34 differs after readback.");
                Require(loaded.Progression.LoginDayCounter.Value == 2,
                    "Confession reset or added to the independent cumulative counter.");
                if (!blocked)
                {
                    Require(loaded.Progression.LoginDayCounter.LastObservedDate == Accepted.Date,
                        "Confession did not move the original clock baseline.");
                    var origCal = loaded.Progression.Calendar.OriginalDate;
                    Require(new DateTime(origCal.Year, origCal.Month, origCal.Day) != Accepted.Date &&
                        loaded.Progression.LoverMode.RelationshipStartedDate == Accepted.Date,
                        "Fixture must distinguish simulated Friend calendar from original RTC time source.");
                    var context = Context(loaded, Accepted.AddDays(-1));
                    Require(context.Evaluate(117, 7, 0, 0) && loaded.Progression.LoginDayCounter.Value == 7,
                        "Live selector117 failed to persist its rollback floor.");
                    loaded = Roundtrip(loaded);
                    loaded.Progression.LoginDayCounter.TryObserveDate(Accepted.AddDays(2));
                    Require(loaded.Progression.LoginDayCounter.Value == 9,
                        "Restored date observation did not use its independent baseline.");
                }
            }
            var ending = Fixture(0, 2, 0x22);
            ending.ScenarioState.WriteBitFlag(coda[0], 1);
            Host(ending).CompleteScheduledEvent();
            Require(!ending.Progression.ProfileConfessionDate.HasValue,
                "Ending migration manufactured a profile confession date.");
            Require(ending.Progression.ProfileGirl == uint.MaxValue, "Ending migration must not write Profile+34.");
            var legacy = LovePlusSaveCodec.Capture(ending.Progression, ending.ScenarioState, 1,
                DateTimeOffset.UnixEpoch, ending.StoryMode);
            legacy.progression.login_day_counter = null;
            legacy.progression.profile_confession_date = null;
            legacy.progression.profile_girl = null;
            var restored = LovePlusSaveCodec.Restore(legacy);
            Require(!restored.Progression.LoginDayCounter.IsAvailable &&
                !Context(restored, Accepted).TryEvaluate(117, 7, 0, 0, out _, out _),
                "Old save manufactured date/counter history.");
            Require(restored.Progression.ProfileGirl == null, "Old missing Profile+34 inferred from Ending/Relationship.");
            legacy.progression.profile_confession_date = "invalid";
            try { LovePlusSaveCodec.Serialize(legacy); }
            catch (FormatException)
            {
                Debug.Log("LOVEPLUS_LOVER_DATE_OWNER_HOST_OK: 18 coda gates, fault/reload, separate clocks, rollback floor, ending and legacy");
                return;
            }
            throw new InvalidOperationException("Malformed profile date accepted.");
        }

        private static LovePlusLoadedSave Fixture(int girl, byte type, byte subtype)
        {
            var progression = new LovePlusProgressionState(originalDate:
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id),
                observedDate: Observed);
            progression.FriendMode.RequestEnding((uint)girl + 1);
            progression.FriendMode.Complete(girl);
            var story = new LovePlusStoryModeState();
            story.BeginOpening();
            story.CompleteOpening();
            story.BeginDayBoundaryEvent(new LovePlusEventState(type, subtype, 0x10000a0000000000ul, girl));
            return LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(progression,
                new ScenarioGameState(), 1, DateTimeOffset.UnixEpoch, story));
        }

        private static LovePlusStoryModeSession Host(LovePlusLoadedSave save) =>
            new LovePlusStoryModeSession(save.Progression, save.ScenarioState, save.StoryMode,
                LovePlusStoryModeDemoContent.Create()) { CurrentNativeTime = () => Accepted };

        private static LovePlusLoadedSave Roundtrip(LovePlusLoadedSave save) =>
            LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(save.Progression, save.ScenarioState, 1,
                    DateTimeOffset.UnixEpoch, save.StoryMode))));

        private static LovePlusLoverDreamConditionContext Context(LovePlusLoadedSave save, DateTime date) =>
            new LovePlusLoverDreamConditionContext(save.ScenarioState,
                new LovePlusLoverDreamProgressionInput(save.Progression, date));

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
