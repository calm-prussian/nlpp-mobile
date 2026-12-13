using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ExamCorrectCommandSmokeTest
    {
        private const ulong RootToken = 0x1403840000100000UL;
        private const ulong ChildToken = 0x1403840000110000UL;
        private static int checks;

        public static void RunFromCommandLine()
        {
            checks = 0;
            VerifyOriginalOpcodeMatrix();
            VerifyAbi();
            VerifyUnknownAndLifetime();
            VerifyTypedOwners();
            VerifyNestedAndRootRestart();
            VerifyArchiveWrapper();
            Debug.Log("LOVEPLUS_EXAM_CORRECT_COMMAND_PASS checks=" + checks +
                " full-u32/last-argument/arity/replay0-1-2-FF/explicit-absence/unknown/root-reset/nested/resume/fault/VM-isolation/typed-Date/ordinary-archive/no-KVS-RNG; UI=existing784 natural_scene=0 device=0");
        }

        private static void VerifyOriginalOpcodeMatrix()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/exam_correct_native.json"));
            Need((string)proof["schema"] == "loveplus-exam-correct-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "The original exam evidence identity differs.");
            foreach (var row in proof["opcode_matrix"])
            {
                var state = PoisonState(); var baseline = Fingerprint(state);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var inputs = new LovePlusExamCorrectCommands.Inputs();
                LovePlusExamCorrectCommands.Bind(vm, inputs);
                //The root is admitted first. Explicit raw opcode seam inputs
                //then reproduce the original initial field and replay byte;
                //these rows do not assert a valid3f4180 launch for replayFF.
                commands.Register(65004, _ =>
                {
                    inputs.ProcessPresent = (bool)row["process_present"]; inputs.Replay = (byte)row["replay"];
                    return ScenarioCommandResult.Completed();
                });
                commands.Register(65005, _ => { inputs.ProcessPresent = true; inputs.Replay = 0; return ScenarioCommandResult.Completed(); });
                var observed = new List<uint>();
                commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                Need(vm.Start(Object(RootToken, new[] { Call(1078, 10, (uint)row["initial"]), Call(65004, 20),
                    Call((int)row["native"], 30, row["arguments"].Values<uint>().ToArray()), Observe(40, 30),
                    Call(65005, 50), Call(1079, 60) }, Result(60))) == ScenarioRuntimeStatus.Completed &&
                    observed.SequenceEqual(new[] { (uint)row["result"] }) && vm.ReturnValue == (uint)row["final"],
                    "Exam opcode differs from the actual original dispatcher: " + row);
                Need(Fingerprint(state) == baseline, "Original exam opcode matrix changed saved state/RNG.");
            }
        }

        private static void VerifyAbi()
        {
            foreach (var present in new[] { false, true })
            foreach (var replay in new byte[] { 0, 1, 2 })
            foreach (var input in new uint[] { 0, 1, 3, 4, 255, 256, 65535, 65536, 0x80000000, uint.MaxValue })
            foreach (var arity in new[] { 0, 1, 2, 3 })
            {
                var state = PoisonState(); var baseline = Fingerprint(state);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var reads = 0;
                LovePlusExamCorrectCommands.Bind(vm, new LovePlusExamCorrectCommands.Inputs
                { ProcessPresent = present, Replay = replay, Validate = () => reads++ });
                var expected = present && replay != 1 && arity != 0 ? input : 0u;
                var setter = Enumerable.Repeat(0xdeadbeefu, arity).ToArray();
                if (setter.Length != 0) setter[setter.Length - 1] = input;
                var observed = new List<uint>();
                commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                var operations = new[] { Call(1078, 10, setter), Observe(20, 10), Call(1079, 30, 77, uint.MaxValue), Observe(40, 30) };
                Need(vm.Start(Object(RootToken, operations, Result(30))) == ScenarioRuntimeStatus.Completed &&
                    observed.SequenceEqual(new[] { (uint)arity, expected }) && vm.ReturnValue == expected,
                    "Exam counter changed full width, arity, last argument or its independent replay1 gate.");
                Need(reads == (arity == 0 ? 1 : 2), "Zero-argument1078 inspected its owner or1079 imposed an arity gate.");
                Need(Fingerprint(state) == baseline, "Exam counter wrote persistent native/global/RNG state.");
                Need(commands.GetImplementationStatus(1078) == NativeCommandImplementationStatus.Verified &&
                    commands.GetImplementationStatus(1079) == NativeCommandImplementationStatus.Verified,
                    "Exam commands still rely on portable name-based registration.");
            }
        }

        private static void VerifyUnknownAndLifetime()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null); var state = PoisonState();
            var baseline = Fingerprint(state);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            Need(vm.Start(Object(RootToken, new[] { Call(1078, 0) }, Result(0))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0,
                "Zero-argument1078 required an unobserved owner.");
            Need(vm.Start(Object(RootToken, new[] { Call(1079, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException,
                "An unmodelled Process was treated as original explicit absence.");
            Need(vm.Start(Object(RootToken, new[] { Call(1078, 0, 99) }, Result(0))) == ScenarioRuntimeStatus.Faulted && vm.Error is NotSupportedException,
                "1078 guessed the missing ordinary Process.");
            var current = false; var reads = 0;
            LovePlusExamCorrectCommands.Bind(vm, new LovePlusExamCorrectCommands.Inputs { Validate = () =>
            { reads++; if (!current) throw new InvalidOperationException("Retired explicit Process"); } });
            Need(vm.Start(Object(RootToken, new[] { Call(1078, 0) }, Result(0))) == ScenarioRuntimeStatus.Completed && reads == 0,
                "Zero-argument1078 validated a retired Process.");
            Need(vm.Start(Object(RootToken, new[] { Call(1079, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted && reads == 1,
                "A retired Process's getter remained callable.");
            current = true;
            var observed = new List<uint>();
            commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
            Need(vm.Start(Object(RootToken, new[] { Call(1078, 10, 0xfedcba98), Call(1078, 20), Call(1079, 30), Observe(40, 30) }, Result(30))) ==
                ScenarioRuntimeStatus.Completed && observed.SequenceEqual(new[] { 0xfedcba98u }), "Zero-argument1078 cleared the existing value.");
            var foreign = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            Need(foreign.Start(Object(RootToken, new[] { Call(1079, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                foreign.Error is NotSupportedException, "A registry shared another VM's explicit Process binding.");
            Need(Fingerprint(state) == baseline, "Unknown/retired/foreign exam requests changed saved state.");
        }

        private static void VerifyTypedOwners()
        {
            foreach (var replay in new byte[] { 0, 1, 2 })
            {
                var commands = LovePlusNativeCommands.CreateDefault(null); var state = PoisonState();
                var before = Fingerprint(state);
                var process = new LovePlusLoverScriptProcessState(replay);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true, LoverScriptProcess = process };
                Need(vm.Start(Object(RootToken, new[] { Call(1078, 10, uint.MaxValue), Call(1079, 20, 999) }, Result(20))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == (replay == 1 ? 0 : uint.MaxValue), "Actual typed Process was ignored.");
                var other = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true, LoverScriptProcess = process };
                Need(other.Start(Object(RootToken, new[] { Call(1079, 0) }, Result(0))) == ScenarioRuntimeStatus.Completed && other.ReturnValue == 0,
                    "A new root VM inherited another Process execution's exam count.");
                var date = new LovePlusLoverDateScriptState();
                var entry = LovePlusLoverDateEntryContext.FromArchive(0, 201, new DateTime(2026, 11, 13, 12, 0, 0), 12, 0);
                using (var stage = new LovePlusLoverDateStageContext(date, entry))
                {
                    stage.BindProcess(commands, process); stage.Bind(vm); vm.LoverScriptProcess = null;
                    Need(vm.Start(Object(RootToken, new[] { Call(1078, 10, 0x80000000), Call(1079, 20) }, Result(20))) ==
                        ScenarioRuntimeStatus.Completed && vm.ReturnValue == (replay == 1 ? 0 : 0x80000000u), "Actual Date Process fallback was ignored.");
                    stage.Dispose();
                    Need(vm.Start(Object(RootToken, new[] { Call(1079, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                        vm.Error is InvalidOperationException, "Retired Date stage remained an exam owner.");
                }
                Need(Fingerprint(state) == before, "Typed exam state leaked into the player snapshot.");
            }
        }

        private static void VerifyNestedAndRootRestart()
        {
            var state = PoisonState(); var before = Fingerprint(state);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var observed = new List<uint>();
            commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
            commands.Register(65002, _ => ScenarioCommandResult.CallingScript(ChildToken));
            var child = Object(ChildToken, new[] { Call(1079, 100), Observe(101, 100), Call(1078, 110, 0x12345678),
                Call(1079, 120), Observe(121, 120) }, Result(120), 1);
            var vm = new ScenarioRuntime(state, commands, scriptResolver: new ScenarioScriptCatalog().Add(child))
                { RejectGenericPortableCommands = true };
            LovePlusExamCorrectCommands.Bind(vm, new LovePlusExamCorrectCommands.Inputs());
            var starts = 0; vm.ExecutionStarted += (_, __, ___) => starts++;
            Need(vm.Start(Object(RootToken, new[] { Call(1078, 10, uint.MaxValue), Call(1079, 20), Observe(21, 20),
                Call(65002, 30), Call(1079, 40), Observe(41, 40) }, Result(40))) == ScenarioRuntimeStatus.Completed &&
                observed.SequenceEqual(new[] { uint.MaxValue, uint.MaxValue, 0x12345678u, 0x12345678u }) && starts == 1,
                "Nested VM calls reset or separated ScriptProcess+2f0.");
            Need(vm.Start(Object(RootToken, new[] { Call(1079, 10) }, Result(10))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0 && starts == 2,
                "The next root did not execute3f4180's exam reset.");
            var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Timer, 1);
            commands.Register(65000, _ => ScenarioCommandResult.Suspended(ticket));
            Need(vm.Start(Object(RootToken, new[] { Call(1078, 10, 65536), Call(65000, 20), Call(1079, 30) }, Result(30))) ==
                ScenarioRuntimeStatus.Suspended, "The current root did not suspend at its real ticket.");
            var rejected = false;
            try { vm.Start(Object(RootToken, new[] { Call(1079, 10) }, Result(10))); }
            catch (InvalidOperationException) { rejected = true; }
            Need(rejected && starts == 3, "An inadmissible active-root replacement raised ExecutionStarted.");
            Need(vm.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 65536 && starts == 3,
                "Resume cleared the current root's exam value.");
            commands.Register(65003, _ => throw new InvalidOperationException("Explicit root fault"));
            Need(vm.Start(Object(RootToken, new[] { Call(1078, 10, 65535), Call(65003, 20) }, Result(20))) == ScenarioRuntimeStatus.Faulted,
                "Root fixture did not fault at its actual native.");
            Need(vm.Start(Object(RootToken, new[] { Call(1079, 10) }, Result(10))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0,
                "A new root inherited an aborted root's exam value.");
            Need(Fingerprint(state) == before, "Exam root/nested/resume/fault changed player state or RNG.");
        }

        private static void VerifyArchiveWrapper()
        {
            var source = new ScenarioGameState(); var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            progression.OpeningProfile.SetRoomStyle(0);
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(source).Set(axis, 20 + axis);
            var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 2, 2);
            var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 2, 17); writer.RecordQuery(1079, 0xabcdef12);
            var clock = new DateTime(2026, 11, 13, 12, 0, 0);
            var entry = LovePlusLoverArchiveSummaryState.CreateCaptured(LovePlusLoverArchiveSummaryState.EncodeClock(clock),
                LovePlusLoverArchiveSummaryState.EncodeClock(clock), 10, root, 0x02000000,
                LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, source));
            var before = Fingerprint(source); var beforeProgression = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(progression, source, 0, DateTimeOffset.UnixEpoch).progression);
            var beforeArchive = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            using (var context = LovePlusLoverDiaryReplayContext.Apply(entry, source, progression, profile))
            using (var reader = new LovePlusLoverDateArchiveReader(archive))
            {
                Need(reader.Select(root, 0), "Explicit ordinary exam archive was not selectable.");
                using (var session = new LovePlusLoverEventReplaySession(context, reader, 2))
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    commands.Register(33, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
                    commands.Register(181, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
                    var vm = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
                    session.Bind(commands, vm, (_, __) => { }, _ => { });
                    Need(vm.Start(Object(RootToken, new[] { Call(1078, 10, uint.MaxValue), Call(1079, 20) }, Result(20))) ==
                        ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0xabcdef12 && !reader.HasReadableWord,
                        "Ordinary1079 lost the archive callback after its replay1 raw-zero gate.");
                    session.Complete(vm);
                }
            }
            Need(Fingerprint(source) == before && beforeProgression == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(progression, source, 0, DateTimeOffset.UnixEpoch).progression) &&
                beforeArchive == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Ordinary exam replay changed its source owners.");
        }

        private static ScenarioGameState PoisonState()
        {
            var state = new ScenarioGameState();
            state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(1078), 0xdeadbeef);
            state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(1079), 0xcafebabe);
            state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(1079, 999), 0x12345678);
            return state;
        }
        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static void Need(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException(message); }
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static ScenarioExpression Result(int offset) => new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = offset };
        private static ScenarioOperation Call(int id, int offset, params uint[] arguments) => new ScenarioOperation
        {
            op = "call_native", function_id = id, function = id == 1078 ? "setExamCorrectNum" : id == 1079 ? "getExamCorrectNum" : null,
            argument_count = arguments.Length, source_offsets = new[] { offset },
            arguments = arguments.Select((value, index) => new ScenarioArgument { push_index = index, value = Constant(value) }).ToArray()
        };
        private static ScenarioOperation Observe(int offset, int source) => new ScenarioOperation
        {
            op = "call_native", function_id = 65001, argument_count = 1, source_offsets = new[] { offset },
            arguments = new[] { new ScenarioArgument { push_index = 0, value = Result(source) } }
        };
        private static ScenarioObjectIr Object(ulong token, ScenarioOperation[] operations, ScenarioExpression result, int index = 0) => new ScenarioObjectIr
        {
            index = index, route = new ScenarioDispatchRoute { dispatch_route_high = (uint)(token >> 32), dispatch_route_low = (uint)(token & 0xffff0000) },
            entry_points = new[] { new ScenarioEntryPoint { selector = (int)(token & 0xffff), target = "main" } },
            blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                state_out = new ScenarioBlockState { accumulator = result, condition_flag = Constant(0) },
                terminator = new ScenarioTerminator { op = "return", value = result } } }
        };
    }
}
