using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverRoomEventSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_room_event_native.json"));
            var queries = 0;
            foreach (var row in proof["rows"])
            {
                var snapshot = new ScenarioGameState().CaptureSnapshot();
                snapshot.random_state_words = row["seed"].Values<uint>().ToArray();
                var state = ScenarioGameState.FromSnapshot(snapshot);
                foreach (var bit in row["before"]) state.WriteBitFlag((uint)bit[0], (uint)bit[1]);
                var result = Probe(state, (uint)row["command"], new[] { (uint)row["girl"] },
                    new LovePlusLoverScriptProcessState(), database);
                Need(result.ScriptCallToken == Convert.ToUInt64((string)row["selected"], 16), "Original room token differs: " + row);
                Need(state.CaptureRandomState().SequenceEqual(row["rng_after"].Values<uint>()), "Original room RNG differs: " + row);
                foreach (var bit in row["after"])
                    Need(state.ReadBitFlag((uint)bit[0]) == (uint)bit[1], "Exhausted room group reset differs: " + bit);
                queries++;
            }
            var histories = 0;
            foreach (var row in JObject.Parse(File.ReadAllText("tools/data/lover_room_history_native.json"))["rows"])
            {
                var history = History((bool)row["present"], (byte)row["mode"], (ushort)row["current"], (byte)row["used"]);
                var before = history.records?.ToArray();
                history.WriteScriptToken(Convert.ToUInt64((string)row["token"], 16));
                Need(history.ScriptToken == Convert.ToUInt64((string)row["read"], 16), "Original history token read differs: " + row);
                if (before != null)
                {
                    var changed = Enumerable.Range(0, before.Length).Where(index => before[index] != history.records[index]);
                    Need(changed.SequenceEqual(row["changed"].Values<int>()), "History token changed unrelated fields: " + row);
                    var current = history.current == ushort.MaxValue ? 0 : history.current;
                    Need(BitConverter.ToUInt64(history.records, current * 48 + 0x10) == Convert.ToUInt64((string)row["token_after"], 16), "History token bytes differ.");
                }
                histories++;
            }
            var guards = 0;
            foreach (var row in JObject.Parse(File.ReadAllText("tools/data/lover_room_event_guards_native.json"))["rows"])
            {
                var result = Probe(new ScenarioGameState(), (uint)row["native"], row["arguments"].Values<uint>().ToArray(),
                    (bool)row["process"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null, database);
                Need(result.ScriptCallToken == 0 && result.ReturnValue == (uint)row["result"], "Original room opcode guard differs: " + row);
                guards++;
            }
            VerifyRecordingReplayAndNestedCall(database);
            VerifyDateAdapter(proof);
            LoverCallingTalkSmokeTest.RunFromCommandLine();
            Debug.Log("LOVER_ROOM_EVENT_OK graph=" + queries + " history=" + histories + " opcode=" + guards + " + actual nested VM wait/return and recorded replay");
        }

        private static LovePlusNativeWeatherHistory History(bool present, byte mode, ushort current, byte used)
        {
            var result = new LovePlusNativeWeatherHistory { records = present ? new byte[192 * 48] : null,
                mode = mode, current = current, next = 1 };
            if (!present) return result;
            for (var index = 0; index < 192; index++)
                result.records[index * 48 + 0x20] = result.records[index * 48 + 0x21] = 255;
            if (current != ushort.MaxValue) result.records[current * 48 + 0xc] = used;
            return result;
        }

        private static void VerifyDateAdapter(JObject proof)
        {
            var catalog = new ScenarioScriptCatalog();
            foreach (var token in proof["graph"]["queries"].SelectMany(query => query["paths"])
                .Select(row => Convert.ToUInt64((string)row["token"], 16)).Distinct())
                catalog.Add(new ScenarioObjectIr { route = new ScenarioDispatchRoute {
                    dispatch_route_high = (uint)(token >> 32), dispatch_route_low = (uint)(token & 0xffff0000UL) },
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "child" } },
                    blocks = new[] { new ScenarioBasicBlock { label = "child", operations = Array.Empty<ScenarioOperation>(),
                        state_out = StateOut(Constant(0)), terminator = new ScenarioTerminator { op = "return", value = Constant(0) } } } });
            foreach (var native in new uint[] { 802, 803 })
            foreach (var girl in new uint[] { 0, 1, 2 })
            {
                var state = new ScenarioGameState();
                state.NativeWeather.enabled = true; state.NativeWeather.history = History(true, 1, 0, 1);
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                var appointments = new LovePlusLoverAppointmentState();
                var clock = new DateTime(2026, 10, 30, 12, 0, 0);
                appointments.BeginDraft(0); appointments.SelectDate(clock); appointments.SelectSpot(201); appointments.CommitDraft(false);
                var date = new LovePlusLoverDateScriptState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands, scriptResolver: catalog);
                var stage = new LovePlusLoverDateStageContext(date, LovePlusLoverDateEntryContext.FromMainDateTask(appointments, clock));
                stage.Bind(runtime); stage.BindProcess(commands, new LovePlusLoverScriptProcessState());
                var profile = new LovePlusPlayerProfile("主", "公", "しゅ", "こう", 4, 14);
                new LovePlusLoverDateTalkSession(state, progression.LoverMode, date).Configure(commands,
                    new LovePlusLoverCallingConditionContext(state,
                        new LovePlusLoverDreamProgressionInput(progression, clock, scenarioState: state, playerProfile: profile),
                        () => 0, clock, profile, progression.LoverMode));
                var calls = 0;
                runtime.ScriptCallStarted += (_, __) => calls++;
                Need(runtime.LoverScriptProcess == null && runtime.LoverDateStageContext.Process != null,
                    "Date-adapter fixture must use the actual stage-owned process.");
                Need(runtime.Start(Caller(native, new[] { girl })) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 1 && calls == 1 &&
                    state.NativeWeather.history.current == 1, "Actual Date home adapter did not share the original process/history or accepted only the active girl: " + runtime.Error);
            }
        }

        private static void VerifyRecordingReplayAndNestedCall(LovePlusFriendConditionDatabase database)
        {
            foreach (var command in new uint[] { 802, 803 })
            {
                var state = new ScenarioGameState();
                state.NativeWeather.enabled = true;
                state.NativeWeather.history = History(true, 1, 0, 1);
                var selected = Probe(state, command, new uint[] { 0 }, new LovePlusLoverScriptProcessState(), database);
                var history = state.NativeWeather.history;
                Need(history.current == 1 && history.records[48 + 0xc] == 1 &&
                    BitConverter.ToUInt64(history.records, 48 + 0x10) == selected.ScriptCallToken && selected.ScriptCallToken != 0,
                    "Actual room selection did not produce its replay record.");
                history.mode = 0; history.current = 0;
                var copied = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                var before = copied.CaptureRandomState();
                var replay = Probe(copied, command, new uint[] { uint.MaxValue }, new LovePlusLoverScriptProcessState(1), database);
                Need(replay.ScriptCallToken == 0 && copied.CaptureRandomState().SequenceEqual(before) &&
                    copied.NativeWeather.history.current == 0, "A replay without an archive reader consumed the weather record.");
                var archive = LovePlusLoverDateArchive.CreateNew();
                var root = archive.BeginRecord();
                archive.WriteCurrentToken(1);
                var recordedEvent = archive.AppendEvent();
                archive.WriteCurrentToken(selected.ScriptCallToken);
                using var reader = new LovePlusLoverDateArchiveReader(archive);
                Need(reader.Select(root, 0), "Room replay root was unavailable.");
                var process = new LovePlusLoverScriptProcessState(1, archiveReplay: reader);
                replay = Probe(copied, command, new[] { 0u }, process, database);
                Need(replay.ScriptCallToken == 0 && reader.CurrentEvent == root, "Disabled room replay advanced the archive.");
                Need(reader.Select(root, 1), "Room replay root could not enable recording.");
                //Execute the actual Process registration with a nested callee
                //and real asynchronous ticket, retaining the same VM and owner.
                var callee = new ScenarioObjectIr { index = 2, route = new ScenarioDispatchRoute {
                    dispatch_route_high = (uint)(selected.ScriptCallToken >> 32),
                    dispatch_route_low = (uint)(selected.ScriptCallToken & 0xffff0000UL) },
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "child" } },
                    blocks = new[] { new ScenarioBasicBlock { label = "child", operations = new[] {
                        new ScenarioOperation { op = "call_native", function_id = 65500, source_offsets = new[] { 20 } } },
                        state_out = StateOut(Constant(7)), terminator = new ScenarioTerminator { op = "return", value = Constant(7) } } } };
                var commands = LovePlusNativeCommands.CreateDefault(null);
                process.Configure(commands);
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Timer);
                commands.Register(65500, _ => ScenarioCommandResult.Suspended(ticket));
                var nestedState = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                var runtime = new ScenarioRuntime(nestedState, commands, scriptResolver: new ScenarioScriptCatalog().Add(callee));
                runtime.LoverScriptProcess = process;
                Need(runtime.Start(Caller(command, new uint[] { 0 })) == ScenarioRuntimeStatus.Suspended &&
                    runtime.PendingTicket == ticket && runtime.TokenCallDepth == 1, "Room event did not enter its actual nested frame.");
                Need(runtime.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 1 &&
                    runtime.CaptureDebugSnapshot().arguments.Any(slot => slot.slot == 1 && slot.value == 7) &&
                    runtime.TokenCallDepth == 0 && ReferenceEquals(runtime.LoverScriptProcess, process) &&
                    reader.CurrentEvent == recordedEvent && nestedState.NativeWeather.history.current == 0 &&
                    nestedState.CaptureRandomState().SequenceEqual(before),
                    "Room replay lost its owner, caller arity, child return or archive isolation.");
            }
        }

        private static ScenarioCommandResult Probe(ScenarioGameState state, uint native, uint[] args,
            LovePlusLoverScriptProcessState process, LovePlusFriendConditionDatabase database)
        {
            var result = ScenarioCommandResult.Completed();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            commands.Register(native, context => { result = LovePlusLoverRoomEventCommands.Execute(context, process, database);
                return ScenarioCommandResult.Completed(); }, replace: true);
            var runtime = new ScenarioRuntime(state, commands);
            Need(runtime.Start(Caller(native, args)) == ScenarioRuntimeStatus.Completed, "Room probe VM failed: " + runtime.Error);
            return result;
        }

        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static ScenarioBlockState StateOut(ScenarioExpression value) => new ScenarioBlockState { accumulator = value, condition_flag = Constant(0) };
        private static ScenarioObjectIr Caller(uint native, uint[] args)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { new ScenarioOperation {
                    op = "call_native", function_id = native, argument_count = args.Length, source_offsets = new[] { 0, 1 },
                    arguments = args.Select((value, index) => new ScenarioArgument { push_index = index, value = Constant(value) }).ToArray() } },
                    state_out = StateOut(result), terminator = new ScenarioTerminator { op = "return", value = result } } } };
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
