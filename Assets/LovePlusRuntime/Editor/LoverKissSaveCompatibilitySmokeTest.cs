using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverKissSaveCompatibilitySmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Directory.GetCurrentDirectory());
            Debug.Log("LOVEPLUS_KISS_SAVE_COMPATIBILITY_OK");
        }

        public static void RunAll(string root)
        {
            VerifyMissingValues();
            VerifyPartialChains();
            VerifyPartialSessions();
            VerifyCallingNameAndLegacyFields();
            VerifyInitializationIsAtomic();
            VerifyOriginalSamples(root);
            VerifyHostStages();
            VerifyPlayerBankIsolation();
        }

        private static void VerifyMissingValues()
        {
            var state = new ScenarioGameState();
            state.WriteNativeValue(0xa5f67100, 1);
            state.WriteNativeValue(0xa5f67110, 1);
            Need(!LovePlusRenewalKissStatistics.TryReadTotal(state, out _) &&
                !LovePlusKissDontCount.TryRead(state, out _), "Missing scalar values became known zero.");
            LovePlusRenewalKissStatistics.RecordAttempts(state, 3);
            LovePlusKissDontCount.Record(state);
            Need(!state.SnapshotNativeValues().ContainsKey(0xa5f67101) &&
                !state.SnapshotNativeValues().ContainsKey(0xa5f67111) &&
                LovePlusRenewalKissStatistics.ReadKnownAdditionalAttempts(state) == 3 &&
                LovePlusKissDontCount.ReadKnownAdditional(state) == 1, "Missing totals must keep independent deltas.");
            for (var girl = 0; girl < 3; girl++)
            {
                var key = 0xa5f67200u + (uint)girl * 4;
                state.WriteNativeValue(key, 1);
                Need(!LovePlusRenewalRomanticStatistics.TryReadTotal(state, girl, out _), "Romantic marker is not a value.");
                LovePlusRenewalRomanticStatistics.RecordSuccess(state, girl);
                Need(!state.SnapshotNativeValues().ContainsKey(key + 1) &&
                    LovePlusRenewalRomanticStatistics.ReadKnownAdditionalSuccesses(state, girl) == 1,
                    "Romantic success must not invent another heroine's total.");
            }
            RoundTrip(state);
        }

        private static void VerifyPartialChains()
        {
            foreach (var preserved in new[] { 0xa5f67104u, 0xa5f67105u })
            {
                var state = new ScenarioGameState();
                state.WriteNativeValue(0xa5f67103, 1);
                state.WriteNativeValue(preserved, 9);
                Need(!LovePlusRenewalKissStatistics.TryReadChainTotals(state, out _, out _), "Partial chain pair became complete.");
                LovePlusRenewalKissStatistics.RecordChainResult(state, 3, 2);
                var missing = preserved == 0xa5f67104 ? 0xa5f67105u : 0xa5f67104u;
                Need(state.ReadNativeValue(preserved) == 10 && !state.SnapshotNativeValues().ContainsKey(missing) &&
                    state.ReadNativeValue(missing + 2) == 1, "Each chain field must preserve its own knownness.");
                RoundTrip(state);
            }
            var unknown = new ScenarioGameState();
            unknown.WriteNativeValue(0xa5f67107, uint.MaxValue);
            UnchangedOnFailure<OverflowException>(unknown, () => LovePlusRenewalKissStatistics.RecordChainResult(unknown, 1, 2));
            var partial = new ScenarioGameState();
            partial.WriteNativeValue(0xa5f67103, 1);
            partial.WriteNativeValue(0xa5f67104, 9);
            partial.WriteNativeValue(0xa5f67107, uint.MaxValue);
            UnchangedOnFailure<OverflowException>(partial, () => LovePlusRenewalKissStatistics.RecordChainResult(partial, 1, 2));
            partial.WriteNativeValue(0xa5f67105, 65531);
            UnchangedOnFailure<FormatException>(partial, () => LovePlusRenewalKissStatistics.RecordChainResult(partial, 1, 2));
            partial.WriteNativeValue(0xa5f67105, 65530);
            LovePlusRenewalKissStatistics.RecordChainResult(partial, 1, 2);
            Need(LovePlusRenewalKissStatistics.TryReadChainTotals(partial, out var chains, out var bonus) &&
                chains == 10 && bonus == 65530, "Valid chain pair did not commit once after retry.");
        }

        private static void VerifyPartialSessions()
        {
            var totalOnly = new ScenarioGameState();
            totalOnly.WriteNativeValue(0xa5f67108, 1);
            totalOnly.WriteNativeValue(0xa5f67109, 9);
            Need(!LovePlusKissSessionCounters.TryRead(totalOnly, out _, out _) &&
                !LovePlusKissSessionCounters.TryConsumeCafeThreshold(totalOnly, out _), "Missing pending became a known café count.");
            LovePlusKissSessionCounters.RecordStarted(totalOnly);
            Need(totalOnly.ReadNativeValue(0xa5f67109) == 10 &&
                !totalOnly.SnapshotNativeValues().ContainsKey(0xa5f6710a) &&
                LovePlusKissSessionCounters.ReadKnownAdditionalStarts(totalOnly) == 0,
                "Known lifetime total must advance without manufacturing pending history.");
            RoundTrip(totalOnly);

            foreach (var marker in new[] { 0xa5f67108u, 0xa5f6710cu })
            {
                var pendingOnly = new ScenarioGameState();
                pendingOnly.WriteNativeValue(marker, 1);
                Need(!LovePlusKissSessionCounters.TryConsumeCafeThreshold(pendingOnly, out _), "Marker alone cannot unlock café.");
                pendingOnly.WriteNativeValue(0xa5f6710a, 9);
                LovePlusKissSessionCounters.RecordStarted(pendingOnly);
                Need(pendingOnly.ReadNativeValue(0xa5f6710a) == 10 &&
                    !pendingOnly.SnapshotNativeValues().ContainsKey(0xa5f67109) &&
                    LovePlusKissSessionCounters.ReadKnownAdditionalStarts(pendingOnly) == 1,
                    "Known pending count must advance independently of unknown lifetime total.");
                Need(LovePlusKissSessionCounters.TryConsumeCafeThreshold(pendingOnly, out var consumed) && consumed &&
                    pendingOnly.ReadNativeValue(0xa5f6710a) == 0 &&
                    !LovePlusKissSessionCounters.TryRead(pendingOnly, out _, out _), "Original café gate changed knownness.");
                Need(LovePlusKissSessionCounters.TryConsumeCafeThreshold(pendingOnly, out consumed) && !consumed,
                    "Café threshold consumed twice.");
                RoundTrip(pendingOnly);
            }
            var reset = new ScenarioGameState();
            LovePlusKissSessionCounters.ClearPendingForCallingName(reset);
            for (var i = 0; i < 10; i++) LovePlusKissSessionCounters.RecordStarted(reset);
            Need(LovePlusKissSessionCounters.TryConsumeCafeThreshold(reset, out var unlocked) && unlocked &&
                LovePlusKissSessionCounters.ReadKnownAdditionalStarts(reset) == 10, "Actual calling-name reset must establish pending history.");
            var invalid = new ScenarioGameState();
            invalid.WriteNativeValue(0xa5f6710c, 1); invalid.WriteNativeValue(0xa5f6710a, 65531);
            UnchangedOnFailure<FormatException>(invalid, () => LovePlusKissSessionCounters.RecordStarted(invalid));
            invalid.WriteNativeValue(0xa5f6710a, 9); invalid.WriteNativeValue(0xa5f6710b, uint.MaxValue);
            UnchangedOnFailure<OverflowException>(invalid, () => LovePlusKissSessionCounters.RecordStarted(invalid));
        }

        private static void VerifyCallingNameAndLegacyFields()
        {
            var state = new ScenarioGameState();
            state.WriteNativeValue(0xa5f6710d, 1);
            state.WriteNativeValue(0xa5f6710e, 7);
            LovePlusCallingNameKissCounters.Record(state, 133, 4);
            Need(!LovePlusCallingNameKissCounters.TryRead(state, out _, out _) &&
                state.ReadNativeValue(0xa5f6710e) == 8 && !state.SnapshotNativeValues().ContainsKey(0xa5f6710f),
                "Original area-five branch must advance its known field and precede kind-four.");
            LovePlusCallingNameKissCounters.Record(state, 0, 4);
            Need(!state.SnapshotNativeValues().ContainsKey(0xa5f6710f), "Missing calling-name history became known.");
            var other = new ScenarioGameState();
            other.WriteNativeValue(0xa5f6710d, 1); other.WriteNativeValue(0xa5f6710f, 7);
            LovePlusCallingNameKissCounters.Record(other, 133, 4);
            Need(other.ReadNativeValue(0xa5f6710f) == 7, "Missing area field must not fall through to kind-four.");
            LovePlusCallingNameKissCounters.Record(other, 0, 4);
            Need(other.ReadNativeValue(0xa5f6710f) == 8, "Known kind-four count must still advance.");
            for (var field = 0; field < 3; field++)
            {
                state.WriteNativeValue(LovePlusLegacyKissPlayerState.FirstKey + (uint)field * 2, 1);
                Need(!LovePlusLegacyKissPlayerState.TryRead(state, field, out _), "Legacy scalar marker became a known value.");
            }
            LovePlusLegacyKissPlayerState.RecordAttempt(state);
            Need(LovePlusLegacyKissPlayerState.TryRead(state, 0, out var value) && value == 0 &&
                LovePlusLegacyKissPlayerState.TryRead(state, 1, out value) && value == 1 &&
                !LovePlusLegacyKissPlayerState.TryRead(state, 2, out _), "Actual attempt writes only its two scalar fields.");
            LovePlusLegacyKissPlayerState.RecordFinish(state, 5);
            Need(LovePlusLegacyKissPlayerState.TryRead(state, 2, out value) && value == 4, "Actual finish must establish result field.");
            RoundTrip(state);
        }

        private static void VerifyInitializationIsAtomic()
        {
            for (uint key = 0xa5f67100; key <= 0xa5f67112; key++)
            {
                var state = new ScenarioGameState();
                state.WriteNativeValue(key, 0);
                UnchangedOnFailure<InvalidOperationException>(state, () => LovePlusRenewalKissStatistics.InitializeNewPlayer(state));
            }
            for (uint offset = 0; offset < LovePlusLegacyKissPlayerState.KeyCount; offset++)
            {
                var state = new ScenarioGameState();
                state.WriteNativeValue(LovePlusLegacyKissPlayerState.FirstKey + offset, 0);
                UnchangedOnFailure<InvalidOperationException>(state, () => LovePlusRenewalKissStatistics.InitializeNewPlayer(state));
                UnchangedOnFailure<InvalidOperationException>(state, () => LovePlusLegacyKissPlayerState.InitializeNewPlayer(state));
            }
            for (var girl = 0; girl < 3; girl++)
                for (uint offset = 0; offset < 3; offset++)
                {
                    var state = new ScenarioGameState();
                    state.WriteNativeValue(0xa5f67200u + (uint)girl * 4 + offset, 0);
                    UnchangedOnFailure<InvalidOperationException>(state, () => LovePlusRenewalRomanticStatistics.InitializeNewRelationship(state, girl));
                }
            for (uint key = 0xa5f67108; key <= 0xa5f6710f; key++)
            {
                var state = new ScenarioGameState(); state.WriteNativeValue(key, 0);
                if (key <= 0xa5f6710c)
                    UnchangedOnFailure<InvalidOperationException>(state, () => LovePlusKissSessionCounters.InitializeNewPlayer(state));
                else UnchangedOnFailure<InvalidOperationException>(state, () => LovePlusCallingNameKissCounters.InitializeNewPlayer(state));
            }
            var fresh = new ScenarioGameState();
            LovePlusRenewalKissStatistics.InitializeNewPlayer(fresh);
            Need(LovePlusRenewalKissStatistics.TryReadTotal(fresh, out var total) && total == 0 &&
                LovePlusKissSessionCounters.TryRead(fresh, out total, out var pending) && total == 0 && pending == 0,
                "Fresh player initialization no longer creates complete counters.");
        }

        private static void VerifyOriginalSamples(string root)
        {
            var effects = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/renewal_effects_native.json")));
            foreach (var row in effects["kiss"])
            {
                var state = new ScenarioGameState(); LovePlusRenewalKissStatistics.InitializeNewPlayer(state);
                state.WriteNativeValue(0xa5f67101, (uint)row[0]);
                LovePlusRenewalKissStatistics.RecordAttempts(state, (int)row[1]);
                Need(LovePlusRenewalKissStatistics.TryReadTotal(state, out var total) && total == (int)row[2], "Original attempt narrowing changed.");
            }
            foreach (var row in effects["romantic"])
                for (var girl = 0; girl < 3; girl++)
                {
                    var state = new ScenarioGameState(); LovePlusRenewalRomanticStatistics.InitializeNewRelationship(state, girl);
                    state.WriteNativeValue(0xa5f67201u + (uint)girl * 4, (uint)row[0]);
                    LovePlusRenewalRomanticStatistics.RecordSuccess(state, girl);
                    Need(LovePlusRenewalRomanticStatistics.TryReadTotal(state, girl, out var total) && total == (int)row[1],
                        "Original heroine success saturation changed.");
                }
            var sessions = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/kiss_session_counters_native.json")));
            foreach (var row in sessions["increments"])
            {
                var state = new ScenarioGameState(); LovePlusKissSessionCounters.InitializeNewPlayer(state);
                state.WriteNativeValue(0xa5f67109, (uint)row["total"]); state.WriteNativeValue(0xa5f6710a, (uint)row["pending"]);
                Need(LovePlusKissSessionCounters.TryApplyDelta(state, (short)row["delta"]) &&
                    LovePlusKissSessionCounters.TryRead(state, out var total, out var pending) &&
                    total == (ushort)row["after"][0] && pending == (ushort)row["after"][1], "Original session arithmetic changed.");
            }
        }

        private static void VerifyHostStages()
        {
            for (var girl = 0; girl < 3; girl++)
            {
                var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
                var progression = new LovePlusProgressionState(originalDate: date);
                progression.FriendMode.Complete(girl);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), date);
                var state = new ScenarioGameState();
                var host = new LovePlusLoverSkinshipHost(state, progression.LoverMode, () => 56, id => { });
                host.ConfigureRenewalPresentation(request => { });
                host.Prepare();
                var id = host.RequestProgress();
                host.EnterProgress(id); host.RecordAcceptedInput(id); host.CompleteProgress(id, 2);
                id = host.RequestStage(LovePlusRenewalSkinshipStage.Romantic);
                host.EnterProgress(id); host.RecordAcceptedInput(id);
                host.CompleteProgress(id, 2); host.CompleteProgress(id, 2);
                Need(LovePlusRenewalRomanticStatistics.ReadKnownAdditionalSuccesses(state, girl) == 1,
                    "Duplicate romantic completion counted twice.");
                id = host.RequestStage(LovePlusRenewalSkinshipStage.Kiss);
                host.EnterProgress(id); host.RecordKissStarted(id); host.RecordAcceptedInput(id);
                host.RecordKissAttempts(id, 3); host.RecordKissChainResult(id, 1, 2, 3);
                host.CompleteProgress(id, 3); host.Close(id);
                Need(!LovePlusRenewalKissStatistics.TryReadTotal(state, out _) &&
                    !LovePlusRenewalKissStatistics.TryReadChainTotals(state, out _, out _) &&
                    LovePlusRenewalKissStatistics.ReadKnownAdditionalAttempts(state) == 3 &&
                    LovePlusKissSessionCounters.ReadKnownAdditionalStarts(state) == 1 &&
                    state.ReadNativeValue(0xa5f67106) == 1 && state.ReadNativeValue(0xa5f67107) == 1,
                    "Host stage transitions must retain unknown history and observed effects.");
                var story = new LovePlusStoryModeState();
                story.BeginOpening(); story.CompleteOpening(); story.CompleteFriendMode();
                RoundTrip(state, progression, story);
            }
        }

        private static void VerifyPlayerBankIsolation()
        {
            // Exercise the actual owner capture/apply methods without a graphics
            // host or natural replay fixture. This proves bank isolation only.
            var now = new DateTime(2026, 10, 29, 12, 0, 0);
            var progression = new LovePlusProgressionState();
            progression.FriendMode.Complete(0);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2026, 10, 29, LovePlusOriginalCalendarDateSeed.Id));
            var story = new LovePlusStoryModeState();
            story.BeginOpening(); story.CompleteOpening(); story.CompleteFriendMode();
            var state = new ScenarioGameState();
            state.WriteNativeValue(0xa5f67100, 1); // Known marker with missing attempt total.
            state.WriteNativeValue(0xa5f67102, 7);
            state.WriteNativeValue(0xa5f67108, 1); state.WriteNativeValue(0xa5f6710a, 9);
            state.WriteNativeValue(LovePlusLegacyKissPlayerState.FirstKey, 1);
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            var ownerType = typeof(LovePlusRetrospectState);
            var original = ownerType.GetMethod("Capture", flags).Invoke(null, new object[] { progression, state, story });
            var originalValues = JsonConvert.SerializeObject(state.CaptureSnapshot().native_values);
            var replay = ownerType.GetMethod("Create", flags).Invoke(null, new object[] { now, story.Profile });
            var snapshot = LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch, story).progression;
            ownerType.GetMethod("Apply", flags).Invoke(null, new[] { replay, snapshot, state });
            Need(LovePlusRenewalKissStatistics.TryReadTotal(state, out var total) && total == 0,
                "Fresh replay bank failed initialization.");
            LovePlusRenewalKissStatistics.RecordAttempts(state, 5);
            ownerType.GetMethod("Apply", flags).Invoke(null, new[] { original, snapshot, state });
            Need(JsonConvert.SerializeObject(state.CaptureSnapshot().native_values.Where(value =>
                    LovePlusRetrospectState.IsOwnerKey(value.id)).ToArray()) == originalValues,
                "Replay statistics leaked into partial normal history.");
            Need(!LovePlusRenewalKissStatistics.TryReadTotal(state, out _) &&
                LovePlusRenewalKissStatistics.ReadKnownAdditionalAttempts(state) == 7,
                "Returning to normal bank manufactured lifetime history.");
        }

        private static void RoundTrip(ScenarioGameState state, LovePlusProgressionState progression = null,
            LovePlusStoryModeState story = null)
        {
            progression = progression ?? new LovePlusProgressionState();
            story = story ?? new LovePlusStoryModeState();
            var json = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch, story));
            var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(json));
            Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == JsonConvert.SerializeObject(loaded.ScenarioState.CaptureSnapshot()),
                "Partial fields or deltas changed in complete save round trip.");
        }

        private static void UnchangedOnFailure<T>(ScenarioGameState state, Action action) where T : Exception
        {
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            try { action(); }
            catch (T)
            {
                Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Rejected operation partially wrote state.");
                return;
            }
            throw new InvalidOperationException("Expected " + typeof(T).Name);
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Kiss save compatibility: " + message);
        }
    }
}
