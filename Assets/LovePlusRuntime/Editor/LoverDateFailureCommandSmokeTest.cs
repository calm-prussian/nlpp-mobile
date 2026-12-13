using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateFailureCommandSmokeTest
    {
        private static int checks;
        private static readonly DateTime Clock = new DateTime(2012, 4, 15, 12, 0, 0);

        public static void RunFromCommandLine()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_failure_native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Original date failure proof differs.");
            foreach (var row in proof["opcode_matrix"]) VerifyOpcode(row);
            VerifyLegacy();
            VerifyLifecycle();
            VerifySaveAndCancellation();
            Debug.Log("LOVEPLUS_DATE_FAILURE_COMMAND_PASS checks=" + checks +
                " original_opcode=840; arity/ignored-arguments/both-replay-gates/saturation/previous/absence/legacy/save/cancel/VM-lifetime; UI=none device=0");
        }

        private static void VerifyOpcode(JToken row)
        {
            var native = (uint)row["native"];
            var state = NewState();
            Poison(state);
            var countKey = native == 158 ? LovePlusLoverDateAngerState.CountKey : LovePlusLoverDateNeglectState.CountKey;
            var previousKey = native == 158 ? LovePlusLoverDateAngerState.PreviousKey : LovePlusLoverDateNeglectState.PreviousKey;
            state.WriteNativeValue(countKey, (uint)row["initial"]);
            state.WriteNativeValue(previousKey, (uint)row["previous"]);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var process = (bool)row["process_present"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null;
            vm.LoverScriptProcess = process;
            LovePlusLoverDateStageContext stage = null;
            //The native matrix distinguishes three missing pointer levels.
            //All map to an absent Date binding in this typed host composition.
            if (!((string)row["owner"]).StartsWith("no_", StringComparison.Ordinal))
            {
                var date = new LovePlusLoverDateScriptState((byte)row["context_replay"] != 0);
                stage = Stage(vm, commands, date, process);
            }
            var expected = new ScenarioGameState(); expected.RestoreSnapshot(state.CaptureSnapshot());
            expected.WriteNativeValue(countKey, (uint)row["final"]);
            expected.WriteNativeValue(previousKey, (uint)row["final_previous"]);
            var arguments = row["arguments"].Values<uint>().ToArray();
            Need(vm.Start(Object(Call(native, arguments))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"],
                "Date failure opcode contract differs: " + row);
            Need(Fingerprint(state) == Fingerprint(expected), "Date failure changed unrelated history, generic KVS, globals or RNG.");
            Need(commands.GetImplementationStatus(native) == NativeCommandImplementationStatus.Verified,
                "Date failure command remained portable.");
            stage?.Dispose();
        }

        private static void VerifyLegacy()
        {
            foreach (var native in new uint[] { 158, 159 })
            foreach (var mask in Enumerable.Range(0, 8))
            {
                var state = new ScenarioGameState();
                var availability = native == 158 ? LovePlusLoverDateAngerState.AvailabilityKey : LovePlusLoverDateNeglectState.AvailabilityKey;
                if ((mask & 1) != 0) state.WriteNativeValue(availability, 1);
                if ((mask & 2) != 0) state.WriteNativeValue(availability + 1, 7);
                if ((mask & 4) != 0) state.WriteNativeValue(availability + 2, 3);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                using (Stage(vm, commands, new LovePlusLoverDateScriptState(), new LovePlusLoverScriptProcessState()))
                {
                    var before = Fingerprint(state);
                    Need(vm.Start(Object(Call(native))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0,
                        "Missing old cumulative history prevented the ending.");
                    if ((mask & 3) == 3)
                        Need(state.ReadNativeValue(availability + 1) == 8 && state.ReadNativeValue(availability + 2) == 7,
                            "Known current failed to establish previous on its actual increment.");
                    else Need(Fingerprint(state) == before, "Partial legacy count was invented or generic KVS consulted.");
                    var saved = new ScenarioGameState(); saved.RestoreSnapshot(state.CaptureSnapshot());
                    Need(Fingerprint(saved) == Fingerprint(state), "Unknown legacy count was invented by snapshot restore.");
                }
            }
            foreach (var key in new uint[] { LovePlusLoverDateAngerState.AvailabilityKey, LovePlusLoverDateAngerState.CountKey,
                LovePlusLoverDateAngerState.PreviousKey, LovePlusLoverDateNeglectState.AvailabilityKey,
                LovePlusLoverDateNeglectState.CountKey, LovePlusLoverDateNeglectState.PreviousKey })
            {
                var partial = new ScenarioGameState(); partial.WriteNativeValue(key, 0);
                var before = Fingerprint(partial);
                Reject(() => new LovePlusLoverStatisticsState(partial).InitializeNewSave());
                Need(Fingerprint(partial) == before, "New-save initialization partially overwrote historical owners.");
            }
            //Replay gates precede historical reads, including invalid legacy data.
            foreach (var contextReplay in new[] { false, true })
            foreach (var processReplay in new byte[] { 0, 1, 2, 255 })
            {
                if (!contextReplay && processReplay == 0) continue;
                var state = NewState();
                state.WriteNativeValue(LovePlusLoverDateAngerState.CountKey, uint.MaxValue);
                state.WriteNativeValue(LovePlusLoverDateNeglectState.CountKey, uint.MaxValue);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                using (Stage(vm, commands, new LovePlusLoverDateScriptState(contextReplay), new LovePlusLoverScriptProcessState(processReplay)))
                {
                    var before = Fingerprint(state);
                    Need(vm.Start(Object(Call(158), Call(159))) == ScenarioRuntimeStatus.Completed && Fingerprint(state) == before,
                        "A replay read or changed unavailable history before checking both gates.");
                }
            }
        }

        private static void VerifyLifecycle()
        {
            var state = NewState(); var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var date = new LovePlusLoverDateScriptState();
            var stage = Stage(vm, commands, date, new LovePlusLoverScriptProcessState());
            Need(vm.Start(Object(Call(158))) == ScenarioRuntimeStatus.Completed, "Current Date owner failed.");
            var before = Fingerprint(state);
            Reject(() => LovePlusLoverDateFailureCommands.Bind(vm, new LovePlusLoverDateScriptState(), stage));
            var other = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            Need(other.Start(Object(Call(159))) == ScenarioRuntimeStatus.Completed && Fingerprint(state) == before,
                "Shared registry leaked another VM's Date singleton binding.");
            other.LoverDateStageContext = stage;
            Need(other.Start(Object(Call(159))) == ScenarioRuntimeStatus.Faulted && Fingerprint(state) == before,
                "A foreign VM borrowed the bound Date stage.");
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Need(vm.Start(Object(Call(159))) == ScenarioRuntimeStatus.Faulted && Fingerprint(state) == before,
                "Date statistics borrowed another Process.");
            vm.LoverScriptProcess = null;
            stage.Dispose();
            Need(vm.Start(Object(Call(159))) == ScenarioRuntimeStatus.Faulted && Fingerprint(state) == before,
                "Disposed Date stage still wrote statistics.");
            var second = Stage(vm, commands, date, new LovePlusLoverScriptProcessState());
            Need(vm.Start(Object(Call(158), Call(159))) == ScenarioRuntimeStatus.Completed &&
                new LovePlusLoverDateAngerState(state).Count == 2 && new LovePlusLoverDateNeglectState(state).Count == 1,
                "Next stage reset cumulative history or retained an expired binding.");
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Timer, 1);
            commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket));
            Need(vm.Start(Object(Call(158), Call(65000), Call(159))) == ScenarioRuntimeStatus.Suspended,
                "Real ticket did not suspend the current Date VM.");
            Need(vm.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed && new LovePlusLoverDateAngerState(state).Count == 3 &&
                new LovePlusLoverDateNeglectState(state).Count == 2, "Resume repeated an already executed increment.");
            second.Dispose();
        }

        private static void VerifySaveAndCancellation()
        {
            var source = NewState(); var before = Fingerprint(source);
            var work = new ScenarioGameState(); work.RestoreSnapshot(source.CaptureSnapshot());
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(work, commands) { RejectGenericPortableCommands = true };
            using (Stage(vm, commands, new LovePlusLoverDateScriptState(), new LovePlusLoverScriptProcessState()))
                Need(vm.Start(Object(Call(158), Call(159))) == ScenarioRuntimeStatus.Completed, "Working Date failed.");
            Need(Fingerprint(source) == before, "Cancelled transaction wrote the source root.");
            var progression = new LovePlusProgressionState();
            var folder = Path.GetFullPath("build/date-failure-20261113/save");
            var store = new LovePlusJsonSaveStore(folder);
            var document = LovePlusSaveCodec.Capture(progression, work, 2, DateTimeOffset.UnixEpoch);
            store.Save("complete", document);
            Need(store.TryLoad("complete", out var loaded), "Completed statistics were not saved.");
            var restored = LovePlusSaveCodec.Restore(loaded).ScenarioState;
            Need(new LovePlusLoverDateAngerState(restored).Count == 1 && new LovePlusLoverDateNeglectState(restored).Count == 1 &&
                new LovePlusLoverDateAngerState(restored).TryReadPrevious(out var angry) && angry == 0 &&
                new LovePlusLoverDateNeglectState(restored).TryReadPrevious(out var neglect) && neglect == 0,
                "Current/previous date failure values were lost on disk restore.");
            store.Save("complete", document); //Save retries never execute a native again.
            Need(new LovePlusLoverDateAngerState(work).Count == 1 && new LovePlusLoverDateNeglectState(work).Count == 1,
                "Saving an already completed result repeated the increment.");
            var blockedSlot = "blocked-" + Guid.NewGuid().ToString("N").Substring(0, 16);
            var blocker = Path.Combine(folder, blockedSlot + ".json");
            Directory.CreateDirectory(blocker);
            var completed = Fingerprint(work);
            try
            {
                var failed = false;
                try { store.Save(blockedSlot, document); } catch (IOException) { failed = true; }
                Need(failed && Fingerprint(work) == completed, "Disk failure changed the frozen completed result.");
            }
            finally { Directory.Delete(blocker); }
            store.Save(blockedSlot, document);
            Need(store.TryLoad(blockedSlot, out var retried) &&
                Fingerprint(LovePlusSaveCodec.Restore(retried).ScenarioState) == completed,
                "Retry after a real disk error repeated or lost a failure increment.");
        }

        private static ScenarioGameState NewState()
        {
            var state = new ScenarioGameState();
            new LovePlusLoverDateAngerState(state).InitializeNewSave();
            new LovePlusLoverDateNeglectState(state).InitializeNewSave();
            return state;
        }
        private static void Poison(ScenarioGameState state)
        {
            foreach (var id in new uint[] { 158, 159 })
            {
                state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(id), uint.MaxValue);
                state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(id, 99), 0xdeadbeef);
            }
        }
        private static LovePlusLoverDateStageContext Stage(ScenarioRuntime vm, NativeCommandRegistry commands,
            LovePlusLoverDateScriptState date, LovePlusLoverScriptProcessState process)
        {
            var stage = new LovePlusLoverDateStageContext(date, LovePlusLoverDateEntryContext.FromArchive(0, 201, Clock, 12, 0));
            if (process != null) stage.BindProcess(commands, process);
            stage.Bind(vm);
            LovePlusLoverDateFailureCommands.Bind(vm, date, stage);
            return stage;
        }
        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
        private static void Reject(Action action)
        {
            try { action(); } catch (InvalidOperationException) { checks++; return; }
            throw new InvalidOperationException("An invalid Date owner was accepted.");
        }
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static ScenarioOperation Call(uint id, params uint[] arguments) => new ScenarioOperation
        {
            op = "call_native", function_id = id, argument_count = arguments.Length,
            arguments = arguments.Select((value, index) => new ScenarioArgument { push_index = index, value = Constant(value) }).ToArray()
        };
        private static ScenarioObjectIr Object(params ScenarioOperation[] operations)
        {
            for (var i = 0; i < operations.Length; i++) operations[i].source_offsets = new[] { i * 10 };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = (operations.Length - 1) * 10 };
            return new ScenarioObjectIr { index = 0, entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = Constant(0) },
                    terminator = new ScenarioTerminator { op = "return", value = result } } } };
        }
    }
}
