using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static partial class LegacyInteractionLifecycleHarness
{
    private static void SetRefrainRecord(ScenarioGameState state, uint days, uint marker)
    {
        var key = LovePlusLegacyKissPlayerState.FirstKey;
        state.WriteNativeValue(key + 6, 1); state.WriteNativeValue(key + 7, days);
        state.WriteNativeValue(key + 8, 1); state.WriteNativeValue(key + 9, marker);
    }

    private static void VerifyRefrainState()
    {
        var original = JObject.Parse(File.ReadAllText("tools/data/legacy_refrain_days_native.json"));
        foreach (var row in original["daily"])
        {
            var state = new ScenarioGameState();
            SetRefrainRecord(state, (uint)row["streak"], (uint)row["marked"]);
            // Exercise the same public daily update called by the RTC host.
            new LovePlusLoverStatisticsState(state).TryAdvanceContactDay((uint)row["elapsed"]);
            Need(LovePlusLegacyKissPlayerState.TryReadRefrainDays(state, out var days) && days == (uint)row["after"][0] &&
                LovePlusLegacyKissPlayerState.TryRead(state, 4, out var marker) && marker == (uint)row["after"][1],
                "Original refrain rollover differs: " + row);
        }
        foreach (var row in original["commands"].Where(row => (bool)row["player"]))
        using (var f = new Fixture(0))
        {
            SetRefrainRecord(f.Game, (uint)row["streak"], (uint)row["marked"]);
            Need(Call(f.Vm, (uint)row["native"]) == ScenarioRuntimeStatus.Completed && f.Vm.ReturnValue == (uint)row["result"],
                "Actual legacy refrain command failed.");
            Need(LovePlusLegacyKissPlayerState.TryReadRefrainDays(f.Game, out var days) && days == (uint)row["after"][0] &&
                LovePlusLegacyKissPlayerState.TryRead(f.Game, 4, out var marker) && marker == (uint)row["after"][1],
                "Original command day marker differs.");
            Need(LovePlusRenewalKissStatistics.TryReadChainTotals(f.Game, out var chains, out var bonuses) &&
                chains == (uint)row["counts"][0] && bonuses == (uint)row["counts"][1], "Original totals changed.");
        }
        // Test the existing complete finish calculation with the newly restored
        // no-Date predicate. Internal input fields are explicit rule fixtures,
        // not claims of a natural successful kiss or a wired scheduled D6 UI.
        foreach (var row in original["finishes"])
        using (var f = new Fixture(0, scheduled: true))
        {
            SetRefrainRecord(f.Game, (uint)row["streak"], 0);
            var ability = new LovePlusPlayerAbilityState(f.Game);
            for (var axis = 0; axis < 4; axis++) ability.Set(axis, (int)row["abilities"][axis]);
            f.Progression.LoverMode.SetLegacyRelationship40(1);
            f.Progression.LoverMode.ApplyClockFeeling((int)row["feeling"]);
            typeof(LovePlusLegacySkinshipSession).GetProperty("KissCount").SetValue(f.Session, (ushort)1);
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(LovePlusLegacySkinshipSession).GetField("kissPleasure", flags).SetValue(f.Session, (ushort)row["score"]);
            typeof(LovePlusLegacySkinshipSession).GetField("kissTarget", flags).SetValue(f.Session, 1);
            typeof(LovePlusLegacySkinshipSession).GetMethod("ComputeKissFinish", flags).Invoke(f.Session, null);
            Need((byte)typeof(LovePlusLegacySkinshipSession).GetField("kissRefrain", flags).GetValue(f.Session) == (byte)row["repeat"] &&
                (byte)typeof(LovePlusLegacySkinshipSession).GetField("kissEnding", flags).GetValue(f.Session) == (byte)row["ending"],
                "Original no-Date finish differs: " + row);
        }
        VerifyRefrainCompatibility();
        using (var f = new Fixture(0, scheduled: true))
        {
            var ability = new LovePlusPlayerAbilityState(f.Game);
            for (var axis = 0; axis < 4; axis++) ability.Set(axis, 252);
            for (var day = 1; day <= 3; day++)
            {
                Need(Call(f.Vm, 267) == ScenarioRuntimeStatus.Completed, "Refrain producer failed.");
                Need(Call(f.Vm, 267) == ScenarioRuntimeStatus.Completed, "Second refrain producer failed.");
                Need(LovePlusLegacyKissPlayerState.TryReadRefrainDays(f.Game, out var before) && before == day - 1,
                    "Same-day chain incorrectly advanced consecutive days.");
                new LovePlusLoverStatisticsState(f.Game).TryAdvanceContactDay(1);
                Need(LovePlusLegacyKissPlayerState.QualifiesScheduledForever(f.Game) == (day == 3),
                    "Original three-day boundary differs.");
                var snapshot = JsonConvert.SerializeObject(f.Game.CaptureSnapshot());
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(f.Progression, f.Game, 0, DateTimeOffset.UnixEpoch))));
                Need(snapshot == JsonConvert.SerializeObject(restored.ScenarioState.CaptureSnapshot()), "Refrain save round trip differs.");
            }
            // A completed day without the legacy refrain clears the streak.
            new LovePlusLoverStatisticsState(f.Game).TryAdvanceContactDay(1);
            Need(!LovePlusLegacyKissPlayerState.QualifiesScheduledForever(f.Game), "Missing day did not break refrain streak.");
            Need(Call(f.Vm, 267) == ScenarioRuntimeStatus.Completed, "Next day's producer failed.");
            new LovePlusLoverStatisticsState(f.Game).TryAdvanceContactDay(2);
            Need(LovePlusLegacyKissPlayerState.TryReadRefrainDays(f.Game, out var days) && days == 0, "Multi-day catchup manufactured a streak.");
        }
    }

    private static void VerifyRefrainCompatibility()
    {
        var key = LovePlusLegacyKissPlayerState.FirstKey;
        foreach (var partial in new[] { 0, 1, 2, 3 })
        {
            var state = new ScenarioGameState();
            if (partial == 1) state.WriteNativeValue(key + 6, 1); // Marker without value.
            if (partial == 2) state.WriteNativeValue(key + 7, 55); // Value without marker.
            if (partial == 3) { state.WriteNativeValue(key + 6, 1); state.WriteNativeValue(key + 7, 55); }
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            new LovePlusLoverStatisticsState(state).TryAdvanceContactDay(0);
            Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Zero elapsed days wrote migration state.");
            if (partial == 3) new LovePlusLoverStatisticsState(state).TryAdvanceContactDay(1);
            LovePlusLegacyKissPlayerState.RecordRefrain(state);
            new LovePlusLoverStatisticsState(state).TryAdvanceContactDay(1);
            Need(!LovePlusLegacyKissPlayerState.TryReadRefrainDays(state, out _), "Unknown prior days became a fabricated total.");
            // The next unmarked day is an observed reset, so zero is now known.
            new LovePlusLoverStatisticsState(state).TryAdvanceContactDay(1);
            Need(LovePlusLegacyKissPlayerState.TryReadRefrainDays(state, out var days) && days == 0,
                "Observed reset failed to establish a known streak.");
        }
        var unknown = new ScenarioGameState();
        var ability = new LovePlusPlayerAbilityState(unknown);
        for (var axis = 0; axis < 4; axis++) ability.Set(axis, 252);
        Throws<NotSupportedException>(() => LovePlusLegacyKissPlayerState.QualifiesScheduledForever(unknown));
        ability.Set(0, 251);
        Need(!LovePlusLegacyKissPlayerState.QualifiesScheduledForever(unknown), "Ability gate queried missing history prematurely.");
        var independent = new ScenarioGameState();
        LovePlusRenewalKissStatistics.InitializeNewPlayer(independent);
        LovePlusRenewalKissStatistics.RecordChainResult(independent, 5, 2);
        Need(LovePlusLegacyKissPlayerState.TryRead(independent, 4, out var marked) && marked == 0,
            "Renewal totals incorrectly produced the legacy daily marker.");
        using (var f = new Fixture(0))
        {
            SetRefrainRecord(f.Game, 3, 1);
            var flags = BindingFlags.Static | BindingFlags.NonPublic;
            var story = new LovePlusStoryModeState(new LovePlusPlayerProfile("A", "B", "a", "b", 4, 14));
            var owner = (LovePlusRetrospectOwnerSnapshot)typeof(LovePlusRetrospectState).GetMethod("Capture", flags)
                .Invoke(null, new object[] { f.Progression, f.Game, story });
            SetRefrainRecord(f.Game, 50, 0);
            var apply = typeof(LovePlusRetrospectState).GetMethod("Apply", flags);
            apply.Invoke(null, new object[] { owner, typeof(LovePlusProgressionState).GetMethod("CaptureSnapshot", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(f.Progression, null), f.Game });
            Need(LovePlusLegacyKissPlayerState.TryReadRefrainDays(f.Game, out var days) && days == 3 &&
                LovePlusLegacyKissPlayerState.TryRead(f.Game, 4, out var marker) && marker == 1,
                "Retrospect player swap lost the refrain fields.");
            // An older inactive player bank has neither new pair: the current
            // player's fields must be removed, not inherited by that old bank.
            owner.native_values = owner.native_values.Where(v => v.id < key + 6 || v.id >= key + 10).ToArray();
            apply.Invoke(null, new object[] { owner, typeof(LovePlusProgressionState).GetMethod("CaptureSnapshot", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(f.Progression, null), f.Game });
            Need(!LovePlusLegacyKissPlayerState.TryReadRefrainDays(f.Game, out _) &&
                !LovePlusLegacyKissPlayerState.TryRead(f.Game, 4, out _), "Old inactive player bank inherited current history.");
        }
        for (uint offset = 0; offset < LovePlusLegacyKissPlayerState.KeyCount; offset++)
        {
            Need(LovePlusRetrospectState.IsOwnerKey(key + offset), "Retrospect omitted a legacy player field.");
            var partial = new ScenarioGameState(); partial.WriteNativeValue(key + offset, 0);
            var before = JsonConvert.SerializeObject(partial.CaptureSnapshot());
            Throws<InvalidOperationException>(() => LovePlusRenewalKissStatistics.InitializeNewPlayer(partial));
            Need(before == JsonConvert.SerializeObject(partial.CaptureSnapshot()), "Failed new-player initialization partially wrote history.");
        }
    }
}
