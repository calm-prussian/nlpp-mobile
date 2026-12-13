using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Portable-save compatibility, not an Android touch/visual acceptance test.</summary>
    public static class LoverSkinshipCompatibilitySmokeTest
    {
        private const uint Known = 0xa5f67000, Total = Known + 1, Additional = Known + 2;
        private static readonly LovePlusOriginalCalendarDate Date =
            new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_SKINSHIP_COMPATIBILITY_OK");
        }

        public static void RunAll()
        {
            for (var girl = 0; girl < 3; girl++)
            {
                for (var partial = 0; partial < 6; partial++) VerifyOldSave(girl, partial);
                VerifyKnown(girl);
            }
            VerifyInvalidAndOverflow();
            VerifyInitializationProtection();
            VerifyInactiveOwner();
        }

        private static LovePlusProgressionState NewLover(int girl)
        {
            var progression = new LovePlusProgressionState(originalDate: Date);
            progression.FriendMode.Complete(girl);
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), Date);
            return progression;
        }

        private static void VerifyOldSave(int girl, int partial)
        {
            var progression = NewLover(girl);
            var state = new ScenarioGameState();
            if (partial == 1) state.WriteNativeValue(Known, 0);
            if (partial == 2) state.WriteNativeValue(Total, 42);
            if (partial == 3) state.WriteNativeValue(Known, 1); // Missing value is not zero.
            if (partial == 4) state.WriteNativeValue(Additional, 7);
            if (partial == 5)
            {
                state.WriteNativeValue(Known, 0);
                state.WriteNativeValue(Total, 42);
                state.WriteNativeValue(Additional, 7);
            }
            var previous = state.SnapshotNativeValues();
            var before = LovePlusLoverActivityStatistics.ReadKnownAdditionalSkinshipStarts(state);
            var lover = progression.LoverMode;
            lover.AdvanceRtcDays(new DateTime(2012, 4, 9), new DateTime(2012, 4, 12), false);
            var presentations = 0;
            var backgroundReads = 0;
            var failPresentation = true;
            var host = new LovePlusLoverSkinshipHost(state, lover, () => { backgroundReads++; return 56; }, id =>
            {
                presentations++;
                if (failPresentation) throw new InvalidOperationException("Fixture: resource load failed.");
            });
            Throws<InvalidOperationException>(() => host.RequestProgress());
            Need(!host.ProgressRequested && backgroundReads == 0, "Failed presenter must permit retry.");
            failPresentation = false;
            host.Prepare();
            var canceled = host.RequestProgress();
            host.Close(canceled);
            Need(LovePlusLoverActivityStatistics.ReadKnownAdditionalSkinshipStarts(state) == before &&
                lover.DaysSinceCounterReset == 3, "Cancel before entry must not change history.");
            var active = host.RequestProgress();
            Need(host.RequestProgress() == active && presentations == 3, "Repeated request must reuse its presenter.");
            host.EnterProgress(active);
            host.EnterProgress(active);
            Need(backgroundReads == 1 && host.CapturedKissBackground == 56, "Entry must capture its background once.");
            Need(lover.DaysSinceCounterReset == 0, "Real entry must reset elapsed days.");
            // Original 56034c fixture: background 56 increments counter 19 only.
            for (uint index = 0; index < 87; index++)
                Need(lover.TryReadCounter(index, out var count) && count == (index == 19 ? 1 : 0),
                    "Original location counter differs.");
            Throws<InvalidOperationException>(() => host.CompleteProgress(active, 2));
            host.CompleteProgress(active, 1);
            host.Close(active);
            Need(!LovePlusLoverActivityStatistics.TryReadSkinshipStarts(state, out _) &&
                LovePlusLoverActivityStatistics.ReadKnownAdditionalSkinshipStarts(state) == before + 1,
                "Unknown total must retain exactly one observed entry, including failure.");
            foreach (var key in new[] { Known, Total })
                Need(previous.ContainsKey(key) == state.SnapshotNativeValues().ContainsKey(key) &&
                    (!previous.ContainsKey(key) || previous[key] == state.ReadNativeValue(key)),
                    "Compatibility must preserve absent and explicit historical values.");
            var restored = RoundTrip(progression, state);
            Need(!LovePlusLoverActivityStatistics.TryReadSkinshipStarts(restored.ScenarioState, out _) &&
                LovePlusLoverActivityStatistics.ReadKnownAdditionalSkinshipStarts(restored.ScenarioState) == before + 1,
                "Save codec must retain unknown history and observed entries independently.");
            var next = new LovePlusLoverSkinshipHost(restored.ScenarioState, restored.Progression.LoverMode,
                () => -1, id => { });
            var nextId = next.RequestProgress();
            next.EnterProgress(nextId);
            next.RecordAcceptedInput(nextId);
            next.CompleteProgress(nextId, 2);
            next.Close(nextId);
            Need(LovePlusLoverActivityStatistics.ReadKnownAdditionalSkinshipStarts(restored.ScenarioState) == before + 2 &&
                restored.Progression.LoverMode.TryReadCounter(19, out var savedCounter) && savedCounter == 1,
                "Reload then unmapped entry must count once without changing a location.");
        }

        private static void VerifyKnown(int girl)
        {
            var progression = NewLover(girl);
            var state = new ScenarioGameState();
            LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            LovePlusLoverActivityStatistics.RecordSkinshipStart(state, progression.LoverMode, 56);
            Need(LovePlusLoverActivityStatistics.TryReadSkinshipStarts(state, out var total) && total == 1,
                "Fresh relationship must retain native total semantics.");
            state.WriteNativeValue(Total, 65529);
            for (var i = 0; i < 3; i++)
                LovePlusLoverActivityStatistics.RecordSkinshipStart(state, progression.LoverMode, -1);
            Need(LovePlusLoverActivityStatistics.TryReadSkinshipStarts(state, out total) && total == 65530 &&
                !state.SnapshotNativeValues().ContainsKey(Additional), "Known total must saturate without adding a delta.");
            var loaded = RoundTrip(progression, state);
            Need(LovePlusLoverActivityStatistics.TryReadSkinshipStarts(loaded.ScenarioState, out total) && total == 65530,
                "Known total must round trip unchanged.");
        }

        private static void VerifyInvalidAndOverflow()
        {
            var lover = NewLover(0).LoverMode;
            lover.AdvanceRtcDays(new DateTime(2012, 4, 9), new DateTime(2012, 4, 12), false);
            var state = new ScenarioGameState();
            state.WriteNativeValue(Known, 1);
            state.WriteNativeValue(Total, 65531);
            var host = new LovePlusLoverSkinshipHost(state, lover, () => 56,
                id => { throw new Exception("Invalid total reached presenter."); });
            var before = JsonConvert.SerializeObject(lover.CaptureSnapshot());
            Throws<FormatException>(() => host.RequestProgress());
            Need(!host.ProgressRequested && state.ReadNativeValue(Total) == 65531, "Invalid history must fail before request.");
            state = new ScenarioGameState();
            state.WriteNativeValue(Additional, uint.MaxValue);
            Throws<OverflowException>(() => LovePlusLoverActivityStatistics.RecordSkinshipStart(state, lover, 56));
            Need(state.ReadNativeValue(Additional) == uint.MaxValue &&
                JsonConvert.SerializeObject(lover.CaptureSnapshot()) == before, "Overflow must not partially apply entry.");
        }

        private static void VerifyInitializationProtection()
        {
            foreach (var key in new[] { Known, Total, Additional })
            {
                var state = new ScenarioGameState();
                state.WriteNativeValue(key, 0); // Explicit zero is also an existing record.
                Throws<InvalidOperationException>(() => LovePlusLoverActivityStatistics.InitializeNewRelationship(state));
                Need(state.SnapshotNativeValues().Count == 1 && state.ReadNativeValue(key) == 0,
                    "Fresh initialization must not overwrite partial history.");
            }
        }

        private static void VerifyInactiveOwner()
        {
            var state = new ScenarioGameState();
            var lover = NewLover(0).LoverMode;
            lover.SuspendForFriendReplay();
            Throws<InvalidOperationException>(() => new LovePlusLoverSkinshipHost(state, lover, () => 56, id => { }));
            Throws<InvalidOperationException>(() => LovePlusLoverActivityStatistics.RecordSkinshipStart(state, lover, 56));
            Need(!state.SnapshotNativeValues().Any(), "Compatibility must not fabricate an active Lover owner.");
        }

        private static LovePlusLoadedSave RoundTrip(LovePlusProgressionState progression, ScenarioGameState state)
        {
            var story = new LovePlusStoryModeState();
            story.BeginOpening(); story.CompleteOpening(); story.CompleteFriendMode();
            var json = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state,
                progression.LoverMode.GirlId, DateTimeOffset.UnixEpoch, story));
            var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(json));
            Need(json == LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState,
                progression.LoverMode.GirlId, DateTimeOffset.UnixEpoch, loaded.StoryMode)), "Save must be byte-stable after restore.");
            return loaded;
        }

        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Skinship compatibility: " + message);
        }
    }
}
