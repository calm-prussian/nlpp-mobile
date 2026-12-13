using System;
using System.IO;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public static class LoverCounterCompatibilityHarness
{
    private static int checks;
    public static void Run(string root)
    {
        for (var kind = 0; kind < 4; kind++) for (var field = 0; field < 2; field++)
        {
            var state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state);
            state.WriteNativeValue(LovePlusLoverStatisticsState.DateResultKnownKey, 1u << kind);
            var key = LovePlusLoverStatisticsState.DateStartCounterKey + (uint)kind * 2;
            state.WriteNativeValue(key + (uint)field, 7);
            Need(!stats.TryReadDateStartCounter(kind, out _, out _), "Partial date counter became a saved zero pair.");
            var before = Snapshot(state);
            stats.RecordDateStartCounters(kind == 0 ? 99u : kind == 1 ? 0u : kind == 2 ? 1u : 3u);
            if (field == 0)
                Need(stats.TryReadDateStartCounter(kind, out var current, out var previous) && current == 8 && previous == 7,
                    "Actual increment lost its known current or failed to establish the overwritten previous value.");
            else Need(!stats.TryReadDateStartCounter(kind, out _, out _) && Snapshot(state) == before,
                "Unknown additive date count became a new total.");
        }
        foreach (var bad in new[] { 32768u, uint.MaxValue })
        {
            var state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state);
            state.WriteNativeValue(LovePlusLoverStatisticsState.DateResultKnownKey, 3);
            state.WriteNativeValue(LovePlusLoverStatisticsState.DateStartCounterKey, 7);
            state.WriteNativeValue(LovePlusLoverStatisticsState.DateStartCounterKey + 1, 6);
            state.WriteNativeValue(LovePlusLoverStatisticsState.DateStartCounterKey + 2, bad);
            state.WriteNativeValue(LovePlusLoverStatisticsState.DateStartCounterKey + 3, 6);
            var before = Snapshot(state); var rejected = false;
            try { stats.RecordDateStartCounters(0); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && Snapshot(state) == before, "Invalid second date counter changed the first counter.");
        }
        for (var field = 0; field < 2; field++)
        {
            var state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state);
            state.WriteNativeValue(LovePlusLoverStatisticsState.PlayerRoomKnownKey, 1);
            state.WriteNativeValue(LovePlusLoverStatisticsState.PlayerRoomCountKey + (uint)field, 7);
            Need(!stats.TryReadPlayerRoomCounter(out _, out _), "Partial room counter became a saved zero pair.");
            var before = Snapshot(state); var rejected = false;
            try { stats.IncrementPlayerRoomCounter(); } catch (NotSupportedException) { rejected = true; }
            if (field == 0) Need(!rejected && stats.TryReadPlayerRoomCounter(out var current, out var previous) &&
                current == 8 && previous == 7, "Actual room increment failed to retain its known total.");
            else Need(rejected && before == Snapshot(state), "Room visit fabricated an unknown total.");
        }
        for (var field = 0; field < 2; field++)
        {
            var state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state);
            state.WriteNativeValue(LovePlusLoverStatisticsState.ReturnAppearanceKnownKey, 1);
            state.WriteNativeValue(LovePlusLoverStatisticsState.ReturnCount40Key + (uint)field, field == 0 ? 101u : 1u);
            Need(!stats.TryReadReturnAppearance(out _, out _), "Partial return appearance became known.");
            var appearance = new LovePlusLoverAppearanceState(); var rejected = false;
            try { stats.ApplyReturnAppearance(appearance); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && appearance.flags_20c == 0, "Partial return history silently chose an appearance branch.");
            appearance.flags_20c = 0x100; stats.ApplyReturnAppearance(appearance);
            Need(appearance.flags_20c == 0x100, "Original already-set return bit no longer short-circuits missing statistics.");
        }
        {
            var state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state);
            state.WriteNativeValue(LovePlusLoverStatisticsState.DateResultKnownKey, 16);
            state.WriteNativeValue(LovePlusLoverStatisticsState.DateEvaluationAvailableKey, 1);
            Need(!stats.TryReadLatestDateResult(out _) && !stats.TryRead(159, 0, out _), "Missing result/evaluation became grade zero.");
            stats.RecordDateResult(3, false);
            Need(stats.TryReadLatestDateResult(out var result) && result == 3 && !stats.TryRead(159, 0, out _),
                "Non-real result fabricated real-date evaluation history.");
            stats.RecordDateResult(4, true);
            Need(stats.TryRead(159, 0, out var grade) && grade == 4, "Actual real date did not establish its evaluation.");
        }
        foreach (var key in new[] { LovePlusLoverDateAngerState.AvailabilityKey, LovePlusLoverDateAngerState.CountKey })
        {
            var state = new ScenarioGameState(); state.WriteNativeValue(key, key == LovePlusLoverDateAngerState.CountKey ? 7u : 1u);
            var anger = new LovePlusLoverDateAngerState(state); Need(!anger.IsAvailable, "Partial anger counter became available.");
            var before = Snapshot(state); var rejected = false;
            try { anger.InitializeNewSave(); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && Snapshot(state) == before, "Anger initialization overwrote a partial record.");
            rejected = false;
            try { new LovePlusLoverStatisticsState(state).InitializeNewSave(); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && Snapshot(state) == before, "Parent initialization wrote event dates before detecting partial anger history.");
            rejected = false;
            try { anger.Increment(false); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && Snapshot(state) == before, "Anger mutation invented missing history.");
            anger.Increment(true); Need(Snapshot(state) == before, "Replay mutated the partial anger counter.");
        }
        foreach (var replay in new[] { false, true })
        {
            var state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state);
            state.WriteNativeValue(LovePlusLoverStatisticsState.PlayerRoomKnownKey, 1);
            state.WriteNativeValue(LovePlusLoverStatisticsState.PlayerRoomCountKey, 7);
            ushort recorded = 19;
            var commands = new NativeCommandRegistry(); stats.ConfigurePlayerRoomCommands(commands, replay, () => recorded, x => recorded = x);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            Need(Call(vm, 823) == (replay ? 19u : 7u) && recorded == (replay ? 19 : 7) &&
                !state.TryReadNativeValue(LovePlusLoverStatisticsState.PlayerRoomPreviousKey, out _),
                "823 fabricated previous history or lost the independently saved current count.");
            Call(vm, 822);
            Need(replay ? !stats.TryReadPlayerRoomCounter(out _, out _) :
                stats.TryReadPlayerRoomCounter(out var current, out var previous) && current == 8 && previous == 7,
                "Native822 replay/live partial-history handling differs.");
            RoundTrip(state);
        }
        VerifyNative(root);
        Console.WriteLine("COUNTER_COMPATIBILITY checks=" + checks);
    }

    private static void VerifyNative(string root)
    {
        var proof = Load(root, "lover_date_results_native.json");
        foreach (var row in proof["starts"])
        {
            var state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state); stats.InitializeNewSave();
            for (uint i = 0; i < 4; i++)
            {
                state.WriteNativeValue(LovePlusLoverStatisticsState.DateStartCounterKey + i * 2, (uint)row["before"][(int)i]);
                state.WriteNativeValue(LovePlusLoverStatisticsState.DateStartCounterKey + i * 2 + 1, (uint)row["previous"]);
            }
            stats.RecordDateStartCounters((uint)row["kind"]);
            for (var i = 0; i < 4; i++) Need(stats.TryReadDateStartCounter(i, out var current, out var previous) &&
                current == (short)row["after"][i] && previous == (short)row["after_previous"][i], "Native date counter differs.");
            RoundTrip(state);
        }
        foreach (var row in proof["results"])
        {
            var state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state); stats.InitializeNewSave();
            state.WriteNativeValue(LovePlusLoverStatisticsState.LatestDateResultKey, (uint)row["before"]);
            stats.RecordDateEvaluation((uint)row["history"]);
            var evaluation = new LovePlusLoverDateEvaluationState(); evaluation.Add((int)row["points"], (int)row["possible"]);
            Need(stats.RecordDateResult(evaluation.Grade, (byte)row["real_date"] != 0) &&
                stats.TryReadLatestDateResult(out var result) && result == (uint)row["result"] &&
                stats.TryRead(159, 0, out var grade) && grade == (uint)row["history_after"], "Native result/evaluation differs.");
        }
        foreach (var row in Load(root, "lover_player_room_native.json")["increment"])
        {
            var state = new ScenarioGameState(); var stats = new LovePlusLoverStatisticsState(state);
            stats.ObservePlayerRoomCounter((ushort)row["before"], 1); stats.IncrementPlayerRoomCounter();
            Need(stats.TryReadPlayerRoomCounter(out var current, out var previous) &&
                current == (ushort)row["after"][0] && previous == (ushort)row["after"][1], "Native room counter truncation/cap differs.");
        }
        foreach (var row in Load(root, "lover_date_return_appearance_native.json")["cases"])
        {
            var state = new ScenarioGameState();
            state.WriteNativeValue(LovePlusLoverStatisticsState.ReturnAppearanceKnownKey, 1);
            state.WriteNativeValue(LovePlusLoverStatisticsState.ReturnCount40Key, (uint)row["count"]);
            state.WriteNativeValue(LovePlusLoverStatisticsState.ReturnMarkerB9Key, (uint)row["marker"]);
            var appearance = new LovePlusLoverAppearanceState { flags_20c = (uint)row["flags"] };
            if ((bool)row["statistics"]) new LovePlusLoverStatisticsState(state).ApplyReturnAppearance(appearance);
            Need(appearance.flags_20c == (uint)row["result"], "Native return appearance differs.");
        }
        foreach (var row in Load(root, "lover_date_evaluation_native.json")["anger"])
        {
            var state = new ScenarioGameState(); var anger = new LovePlusLoverDateAngerState(state); anger.InitializeNewSave();
            state.WriteNativeValue(LovePlusLoverDateAngerState.CountKey, (uint)row[1]); anger.Increment((int)row[0] != 0);
            Need(anger.Count == (int)row[2], "Native anger counter/replay differs.");
        }
    }
    private static JObject Load(string root, string name) => JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data", name)));
    private static uint Call(ScenarioRuntime vm, int native)
    {
        var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 4 };
        var script = new ScenarioObjectIr
        {
            index = 0, entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "entry" } },
            blocks = new[] { new ScenarioBasicBlock { label = "entry", offset = 0,
                operations = new[] { new ScenarioOperation { op = "call_native", function_id = native,
                    argument_count = 0, source_offsets = new[] { 4 }, arguments = Array.Empty<ScenarioArgument>() } },
                state_out = new ScenarioBlockState { accumulator = result,
                    condition_flag = new ScenarioExpression { kind = "constant", value = new JValue(0) } },
                terminator = new ScenarioTerminator { op = "return", value = result } } }
        };
        Need(vm.Start(script) == ScenarioRuntimeStatus.Completed, "Strict room native failed: " + vm.Error);
        return vm.ReturnValue;
    }
    private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
    private static void RoundTrip(ScenarioGameState state)
    {
        var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
            LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 1, DateTimeOffset.UnixEpoch)))).ScenarioState;
        Need(Snapshot(restored) == Snapshot(state), "Counter fields did not survive SaveCodec round trip.");
    }
    private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
}
