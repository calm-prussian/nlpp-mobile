using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDeferredStateSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/lover_deferred_archive_native.json"));
            foreach (var row in data["chains"]["rows"]) CheckNative(row);
            foreach (var row in data["merge_variants"]) CheckMergeVariant(row);
            CheckPartial(false); CheckPartial(true); CheckDifferentIdentity(); CheckRetired();
            CheckHistoricalContextWithoutRelationshipByte();
            Debug.Log("LOVEPLUS_DEFERRED_STATE_OK checks=" + checks +
                " original-growth-merge/room-clock/names/shared-writes/RNG/partial-flags/identity/disposal/source-isolation");
        }

        private static void CheckHistoricalContextWithoutRelationshipByte()
        {
            var clock = new DateTime(2026, 11, 20, 8, 0, 0);
            Create(clock, out var state, out var progression, out var profile, out var historical);
            historical.context.record_50 = null;
            historical.context.shared.byte_50 = null;
            using var transaction = new LovePlusLoverDeferredEventState(historical, state, progression, profile, clock.AddDays(1));
            Need(!transaction.Progression.LoverMode.RecordByte50.HasValue,
                "The old archive fixture unexpectedly invented a relationship byte.");
            using var completed = transaction.Complete();
            Need(completed.Progression.LoverMode.RecordByte50 == 2,
                "An archive with no relationship byte did not preserve the live value.");
        }
        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine();
            LoverDeferredArchiveSmokeTest.RunFromCommandLine();
            LoverEventArchiveSmokeTest.RunRegressionsFromCommandLine();
            LoverDiaryReplayContextSmokeTest.RunFromCommandLine();
            LoverEmptyScriptTextSmokeTest.RunFromCommandLine();
            LoverSharedScriptTextSmokeTest.RunFromCommandLine();
            LoverScriptTextInitializationSmokeTest.RunFromCommandLine();
        }
        private static void Create(DateTime clock, out ScenarioGameState state, out LovePlusProgressionState progression,
            out LovePlusPlayerProfile profile, out LovePlusLoverArchiveSummaryState.Entry selected)
        {
            state = new ScenarioGameState(); progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var document = LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch);
            var saved = document.progression;
            saved.opening_profile.room_style = 1; saved.lover_mode.feeling = 150;
            saved.lover_mode.shared.native_personality = LovePlusNativePersonalityState.CreateFriend(0);
            saved.lover_mode.shared.byte_40 = 2; saved.lover_mode.shared.byte_50 = 2;
            progression = LovePlusSaveCodec.Restore(document).Progression;
            for (var axis = 0; axis < 4; axis++)
            {
                new LovePlusPlayerAbilityState(state).Set(axis, 100 + axis);
                for (var flag = 0; flag < 2; flag++) state.WriteNativeValue(
                    LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(axis, flag), 0);
            }
            state.WriteNativeValue(0x4c510180, 1);
            for (uint i = 0; i < 5; i++) state.WriteNativeValue(0x4c510181 + i, 0);
            state.WriteNativeValue(0x4c510186, 0);
            state.WriteNativeValue(0x4c510195, 0);
            profile = new LovePlusPlayerProfile("姓", "名", "せい", "な", 2, 2);
            var context = LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, state);
            context.abilities = new[] { 20, 21, 22, 23 }; context.feeling = 100; context.summary_record_30 = 2;
            selected = LovePlusLoverArchiveSummaryState.CreateCaptured(LovePlusLoverArchiveSummaryState.EncodeClock(clock),
                LovePlusLoverArchiveSummaryState.EncodeClock(clock), 10, 0, 1, context);
        }
        private static void CheckNative(JToken row)
        {
            Create((DateTime)row["selected"], out var state, out var progression, out var profile, out var selected);
            var before = Fingerprint(state, progression);
            using (var activity = new LovePlusLoverDeferredEventState(selected, state, progression, profile, (DateTime)row["current"]))
            {
                Need(activity.Clock == (DateTime)row["selected"] && activity.Progression.OpeningProfile.RoomStyle == 2,
                    "Historical overlay did not use the selected clock/room.");
                for (var i = 0; i < 4; i++) new LovePlusPlayerAbilityState(activity.State).Set(i, (int)row["during"]["abilities"][i]);
                activity.Progression.LoverMode.ApplyDateFeelingDelta(9);
                activity.Progression.LoverMode.AddFriendshipDelta(2);
                var friendship = activity.Progression.LoverMode.Friendship;
                activity.State.WriteBitFlag(0x04000022, 1); activity.State.WriteNativeValue(0xdeadbeef, 0x12345678);
                activity.State.NextRandom(123);
                var rng = activity.State.CaptureRandomState();
                using (var completed = activity.Complete())
                {
                    Need(completed.SceneClock == (DateTime)row["current"] && completed.RoomStyle == (int)row["restored"]["room"],
                        "Deferred restoration retained the historical room or clock.");
                    for (var i = 0; i < 4; i++) Need(new LovePlusPlayerAbilityState(completed.State).Get(i) ==
                        (int)row["restored"]["abilities"][i], "Original ability growth merge became integer addition.");
                    Need(completed.Progression.LoverMode.Feeling == (int)row["restored"]["feeling"] &&
                        completed.Progression.LoverMode.Friendship == friendship, "Feeling merge or shared friendship write was lost.");
                    Need(completed.State.ReadBitFlag(0x04000022) == 1 && completed.State.ReadNativeValue(0xdeadbeef) == 0x12345678 &&
                        completed.State.CaptureRandomState().SequenceEqual(rng), "Restoration discarded live shared writes or RNG.");
                }
                Reject(() => activity.Complete(), "Deferred roots were returned twice.");
            }
            Need(Fingerprint(state, progression) == before, "Deferred overlay or merge mutated the source transaction.");
        }
        private static void CheckPartial(bool positive)
        {
            Create(new DateTime(2026, 10, 31, 12, 0, 0), out var state, out var progression, out var profile, out var selected);
            var missing = LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(0, 0);
            var snapshot = state.CaptureSnapshot(); snapshot.native_values = snapshot.native_values.Where(v => v.id != missing).ToArray();
            state = ScenarioGameState.FromSnapshot(snapshot); var before = Fingerprint(state, progression);
            using (var activity = new LovePlusLoverDeferredEventState(selected, state, progression, profile, new DateTime(2026, 11, 1)))
            {
                for (var i = 0; i < 4; i++) new LovePlusPlayerAbilityState(activity.State).Set(i, 20 + i + (positive ? 1 : -1));
                if (positive) Reject(() => activity.Complete(), "Unknown baseline flag became0 in positive merge.");
                else using (var result = activity.Complete())
                {
                    Need(!result.State.TryReadNativeValue(missing, out _), "Missing baseline growth flag was fabricated.");
                    for (var i = 0; i < 4; i++)
                    {
                        Need(new LovePlusPlayerAbilityState(result.State).Get(i) == 99 + i, "Nonpositive merge incorrectly required growth flags.");
                        var other = LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(i, 1);
                        Need(result.State.TryReadNativeValue(other, out var value) && value == 0, "Known adjacent growth byte was discarded.");
                    }
                }
            }
            Need(Fingerprint(state, progression) == before, "Failed/partial merge changed source roots.");
        }
        private static void CheckDifferentIdentity()
        {
            Create(new DateTime(2026, 10, 31), out var state, out var progression, out var profile, out var selected);
            selected.context.girl = 1; selected.context.shared.native_personality = LovePlusNativePersonalityState.CreateFriend(1);
            selected.context.calling_names = null;
            using (var activity = new LovePlusLoverDeferredEventState(selected, state, progression, profile, new DateTime(2026, 11, 1)))
            using (var result = activity.Complete())
                Need(result.Progression.LoverMode.GirlId == 0 && new LovePlusPlayerAbilityState(result.State).Get(0) == 100,
                    "Identity mismatch merged unavailable history or retained its girl.");
        }
        private static void CheckRetired()
        {
            Create(new DateTime(2026, 10, 31), out var state, out var progression, out var profile, out var selected);
            var activity = new LovePlusLoverDeferredEventState(selected, state, progression, profile, new DateTime(2026, 11, 1));
            activity.Dispose(); Reject(() => activity.Complete(), "Retired deferred state accepted completion.");
        }
        private static string Fingerprint(ScenarioGameState state, LovePlusProgressionState progression) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch));
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
        private static void Reject(Action action, string message)
        {
            try { action(); } catch (Exception e) when (e is NotSupportedException || e is InvalidOperationException || e is ObjectDisposedException)
            { checks++; return; }
            throw new InvalidOperationException(message);
        }
    }
}
