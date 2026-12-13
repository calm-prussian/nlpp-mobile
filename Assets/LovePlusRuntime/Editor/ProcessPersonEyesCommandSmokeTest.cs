using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Real VM/registry/driver ownership checks, independent of
    /// the pure original-ARM numeric fixtures. No fake961 handler is installed.</summary>
    public static class ProcessPersonEyesCommandSmokeTest
    {
        private static int checks;
        private const int Prepare = 65000, Wait = 65001, Inspect = 65002, Fail = 65003;
        private static readonly DateTime Clock = new DateTime(2026, 11, 16, 12, 34, 56, 789);

        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            RunVmChecks();
            VerifyDriver();
            return "LOVEPLUS_PROCESS_PERSON_EYES_COMMAND_PASS checks=" + checks +
                   " actual-VM/registry/getter/root/nested/resume/shared-Process/retire/status/driver-pause";
        }

        private static void VerifyParentPreparation()
        {
            var lifetime = new object();
            var reads = 0;
            long now = 123;
            LovePlusProcessPersonEyesCommands.PrepareOwner(lifetime, () => { reads++; return Clock; }, () => now);
            Need(reads == 2, "Actual parent construction must capture its two RTC observations before a script.");
            now = 999999999;
            var fixture = new Fixture(lifetime: lifetime);
            var eyes = fixture.Eyes;
            var words = eyes.CaptureRandomState();
            Need(fixture.HardwareReads == 0 && fixture.MonotonicReads == 0 && eyes.LastScheduledNanoseconds == 123,
                "First script rebound/reseeded an already constructed parent Process.");
            Need(fixture.Vm.Start(Program(Call(961))) == ScenarioRuntimeStatus.Completed && fixture.Vm.ReturnValue == 2 &&
                eyes.CaptureRandomState().SequenceEqual(words) && eyes.LastScheduledNanoseconds == 123 && reads == 2,
                "Successful first root destroyed its parent's private seed/deadline.");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var unbound = new ScenarioRuntime(new ScenarioGameState(), commands)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            Need(unbound.Start(Program(Call(961))) == ScenarioRuntimeStatus.Faulted && unbound.Error is NotSupportedException,
                "An unobserved present Process masqueraded as an absent Process0.");
            var absent = new ScenarioRuntime(new ScenarioGameState(), commands);
            Need(absent.Start(Program(Call(961))) == ScenarioRuntimeStatus.Completed && absent.ReturnValue == 0,
                "A genuinely absent portable Process must retain the original zero query.");
        }

        //The VM subset can also execute in standalone Mono. Driver checks
        //above require actual Unity GameObject/Time services, not stubs.
        public static string RunVmChecks()
        {
            checks = 0;
            VerifyParentPreparation();
            VerifyGetter();
            VerifyLegacyStartGate();
            VerifyRootBoundaries();
            VerifyNestedAndResume();
            VerifySharedTypedProcess();
            VerifyExplicitLifetime();
            VerifyRetirementAndReplacement();
            VerifyTickStatus();
            return "LOVEPLUS_PROCESS_PERSON_EYES_VM_PASS checks=" + checks +
                   " actual-VM/registry/getter/root/nested/resume/shared-Process/retire/status; driver-separate";
        }

        private sealed class Fixture
        {
            public readonly ScenarioGameState Game = new ScenarioGameState();
            public readonly NativeCommandRegistry Commands = LovePlusNativeCommands.CreateDefault(null);
            public readonly ScenarioRuntime Vm;
            public readonly LovePlusProcessPersonEyesCommands.Inputs Input;
            public long Now;
            public int? Renewal;
            public int Base = 3;
            public int HardwareReads, MonotonicReads, ProcessClockReads, BaselineReads, RenewalReads, Publishes;
            public bool Alive = true;
            public Fixture(bool present = true, LovePlusLoverScriptProcessState process = null,
                IScenarioScriptResolver resolver = null, object lifetime = null)
            {
                Vm = new ScenarioRuntime(Game, Commands, scriptResolver: resolver)
                { LoverScriptProcess = process ?? new LovePlusLoverScriptProcessState() };
                Vm.LoverScriptProcess.Configure(Commands);
                Input = new LovePlusProcessPersonEyesCommands.Inputs
                {
                    ProcessPresent = present, ProcessOwner = lifetime, TickEnabled = true,
                    HardwareClock = () => { HardwareReads++; return Clock; },
                    MonotonicNanoseconds = () => { MonotonicReads++; return Now; },
                    ProcessClock = () => { ProcessClockReads++; return Clock; },
                    ResolveBaseline = (background, clock) =>
                    {
                        BaselineReads++;
                        Need(background == 123 && clock == Clock, "Actual captured Process clock/background reached the resolver.");
                        return Base;
                    },
                    ReadRenewalValue = () => { RenewalReads++; return Renewal; },
                    Publish = _ => Publishes++,
                    Validate = () => { if (!Alive) throw new ObjectDisposedException("person-eyes-fixture"); }
                };
                LovePlusProcessPersonEyesCommands.Bind(Vm, Input);
                Commands.Register(Wait, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Platform)));
                Commands.Register(Fail, _ => throw new InvalidOperationException("controlled VM failure"));
            }
            public LovePlusProcessPersonEyes Eyes => LovePlusProcessPersonEyesCommands.ForProcess(Vm);
            public string Reads => HardwareReads + "/" + MonotonicReads + "/" + ProcessClockReads + "/" + BaselineReads + "/" + RenewalReads;
        }

        private static void VerifyGetter()
        {
            foreach (var present in new[] { false, true })
            foreach (var value in new[] { 0, 3, 4, int.MinValue, -1 })
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 999 }, new uint[] { 1, 0x80000000, uint.MaxValue } })
            {
                var f = new Fixture(present);
                using var host = new LovePlusLoverSkinshipHost(f.Game, new LovePlusProgressionState().Relationship(0), () => -1, _ => { });
                host.PersonEyes = 99;
                f.Vm.LoverSkinshipHost = host;
                var key = unchecked(0xA5000000u + 961u * 65537u);
                f.Game.WriteNativeValue(key, 77);
                foreach (var arg in args) f.Game.WriteNativeValue(unchecked(key + arg), 88);
                var nativeValues = JsonConvert.SerializeObject(f.Game.CaptureSnapshot());
                var sharedRandom = f.Game.CaptureRandomState();
                string reads = null, core = null; var publishes = -1;
                f.Commands.Register(Prepare, _ =>
                {
                    f.Renewal = value;
                    LovePlusProcessPersonEyesCommands.Tick(f.Vm); //Actual Running VM path.
                    reads = f.Reads; publishes = f.Publishes;
                    core = present ? State(f.Eyes) : null;
                    return ScenarioCommandResult.Completed();
                });
                var status = f.Vm.Start(Program(Call(Prepare), Call(961, args)));
                Need(status == ScenarioRuntimeStatus.Completed && f.Vm.ReturnValue == (present ? unchecked((uint)value) : 0),
                    "Real961 ignores arity/arguments, reads raw U32 or absent Process0: " + f.Vm.Error);
                Need(f.Reads == reads && f.Publishes == publishes && (!present || State(f.Eyes) == core),
                    "Getter consumed a clock/RNG, advanced Renewal or published a new observation.");
                Need(f.Game.CaptureRandomState().SequenceEqual(sharedRandom) && JsonConvert.SerializeObject(f.Game.CaptureSnapshot()) == nativeValues,
                    "Person eyes borrowed/modified game RNG, Host or generic native save values.");
                Need(host.PersonEyes == 99 && f.Game.ReadNativeValue(key) == 77, "Getter borrowed the unrelated host/KVS value.");
                if (!present) Need(f.HardwareReads == 0 && f.Eyes == null, "Absent Process allocated a private owner.");
            }
        }

        private static void VerifyLegacyStartGate()
        {
            foreach (var present in new[] { false, true })
            foreach (var value in new[] { -1, 2, 3, 4 })
            foreach (var level in new[] { 1u, 3u, 4u })
            {
                var f = new Fixture(present);
                var progression = new LovePlusProgressionState();
                var lover = progression.LoverMode;
                lover.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                lover.ApplyDateFeelingLevel(level);
                LovePlusRelationshipParameterCommands.Bind(f.Vm, new LovePlusRelationshipParameterCommands.Inputs
                { ProcessPresent = present, Lover = lover, Friends = progression.Relationship });
                f.Commands.Register(Prepare, _ =>
                {
                    f.Renewal = value;
                    LovePlusProcessPersonEyesCommands.Tick(f.Vm);
                    return ScenarioCommandResult.Completed();
                });
                var expected = !present || value < (level == 1 ? 3 : 4) ? 1u : 0u;
                Need(f.Vm.Start(Program(Call(Prepare), Call(229, 0))) == ScenarioRuntimeStatus.Completed &&
                    f.Vm.ReturnValue == expected, "229 selected the wrong living relationship/person-eyes threshold: " + f.Vm.Error);
            }
        }

        private static void VerifyRootBoundaries()
        {
            foreach (byte replay in new byte[] { 0, 1, 2, 255 })
            {
                var f = new Fixture(); f.Input.Replay = replay;
                var eyes = f.Eyes;
                LovePlusProcessPersonEyesCommands.BackgroundChanged(f.Vm, 123);
                eyes.SetOffset(1); eyes.SetMode(3);
                var words = eyes.CaptureRandomState(); var stamp = eyes.LastScheduledNanoseconds; var interval = eyes.IntervalNanoseconds;
                var captured = eyes.CapturedClock; var reads = f.Reads;
                Throws<FormatException>(() => f.Vm.Start(Program(Call(961)), entrySelector: 99), "Missing root selector must fail.");
                Need(eyes.Value == 4 && eyes.Baseline == 4 && eyes.Offset == 1 && eyes.Background == 123 &&
                    eyes.Mode == (replay == 0 ? 2u : 0u) && words.SequenceEqual(eyes.CaptureRandomState()) &&
                    eyes.LastScheduledNanoseconds == stamp && eyes.IntervalNanoseconds == interval && f.Reads == reads,
                    "Failed root load reset/reseeded state instead of only setting the original mode.");
                Need(f.Vm.Start(Program(Call(961))) == ScenarioRuntimeStatus.Completed && f.Vm.ReturnValue == 2,
                    "Successful state2 resolution did not restore current2: " + f.Vm.Error);
                Need(ReferenceEquals(eyes, f.Eyes) && eyes.Baseline == 2 && eyes.Offset == 0 && eyes.Background == -1 && eyes.Mode == 2 &&
                    captured == eyes.CapturedClock && words.SequenceEqual(eyes.CaptureRandomState()) &&
                    eyes.LastScheduledNanoseconds == stamp && eyes.IntervalNanoseconds == interval && f.Reads == reads,
                    "Successful core reset must retain allocated private RNG/captured clock/deadline, including replay.");
            }
        }

        private static void VerifyNestedAndResume()
        {
            var callee = Program(Call(Inspect), Call(Wait), Call(961));
            callee.index = 1; callee.route = new ScenarioDispatchRoute { dispatch_route_high = 0x01020300, dispatch_route_low = 0x04050000 };
            var f = new Fixture(resolver: new ScenarioScriptCatalog().Add(callee));
            string retained = null;
            f.Commands.Register(Prepare, _ =>
            {
                LovePlusProcessPersonEyesCommands.BackgroundChanged(f.Vm, 123);
                f.Eyes.SetOffset(1); f.Eyes.SetMode(3); retained = State(f.Eyes);
                return ScenarioCommandResult.Completed();
            });
            f.Commands.Register(Inspect, _ =>
            {
                Need(f.Vm.TokenCallDepth == 1 && State(f.Eyes) == retained, "Nested token call reset/reseeded the parent's eye owner.");
                return ScenarioCommandResult.Completed();
            });
            var dispatch = new ScenarioOperation { op = "dispatch_token64", target_route_high = 0x01020300,
                target_route_low = 0x04050000, entry_selector = 0, token_hex = "0x0102030004050000" };
            Need(f.Vm.Start(Program(Call(Prepare), dispatch, Call(961))) == ScenarioRuntimeStatus.Suspended &&
                f.Vm.TokenCallDepth == 1 && State(f.Eyes) == retained, "Nested pending wait lost its actual Process owner.");
            var reads = f.Reads;
            Need(f.Vm.Resume(f.Vm.PendingTicket) == ScenarioRuntimeStatus.Completed && f.Vm.TokenCallDepth == 0 &&
                f.Vm.ReturnValue == 4 && State(f.Eyes) == retained && f.Reads == reads,
                "Resume/RETURN reset or sampled the parent owner: " + f.Vm.Error);
        }

        private static void VerifySharedTypedProcess()
        {
            var shared = new LovePlusLoverScriptProcessState();
            var first = new Fixture(process: shared);
            Need(first.Vm.Start(Program(Call(Wait), Call(961))) == ScenarioRuntimeStatus.Suspended, "Old VM fixture must suspend.");
            var retained = first.Eyes;
            LovePlusProcessPersonEyesCommands.BackgroundChanged(first.Vm, 123);
            var words = retained.CaptureRandomState(); var stamp = retained.LastScheduledNanoseconds; var interval = retained.IntervalNanoseconds;
            var second = new Fixture(process: shared);
            Need(ReferenceEquals(second.Eyes, retained) && second.HardwareReads == 0 && second.MonotonicReads == 0,
                "Successive VMs sharing one typed Process allocated another RNG owner.");
            Need(first.Vm.Resume(first.Vm.PendingTicket) == ScenarioRuntimeStatus.Faulted && first.Vm.Error is InvalidOperationException,
                "The old VM read the new VM's shared owner after replacement.");
            LovePlusProcessPersonEyesCommands.Retire(first.Vm);
            Need(second.Vm.Start(Program(Call(961))) == ScenarioRuntimeStatus.Completed && second.Vm.ReturnValue == 2 &&
                words.SequenceEqual(second.Eyes.CaptureRandomState()) && second.Eyes.LastScheduledNanoseconds == stamp &&
                second.Eyes.IntervalNanoseconds == interval, "Old VM retirement poisoned the replacement or root reset consumed RNG.");
            second.Renewal = 4;
            Need(second.Vm.Start(Program(Call(Wait), Call(961))) == ScenarioRuntimeStatus.Suspended, "New shared Process VM must suspend.");
            LovePlusProcessPersonEyesCommands.Tick(second.Vm);
            Need(second.Eyes.Value == 4 && second.RenewalReads == 1 && first.RenewalReads == 0,
                "Retained state delegates read the retired VM's inputs instead of the active binding.");
        }

        private static void VerifyExplicitLifetime()
        {
            var key = new object(); var first = new Fixture(lifetime: key);
            LovePlusProcessPersonEyesCommands.BackgroundChanged(first.Vm, 123);
            var state = first.Eyes; var words = state.CaptureRandomState(); var stamp = state.LastScheduledNanoseconds;
            var second = new Fixture(lifetime: key); //Different typed wrappers, same original B5 lifetime.
            Need(!ReferenceEquals(first.Vm.LoverScriptProcess, second.Vm.LoverScriptProcess) && ReferenceEquals(state, second.Eyes) &&
                second.HardwareReads == 0 && second.MonotonicReads == 0, "Explicit parent lifetime did not survive a portable Process wrapper replacement.");
            Need(second.Vm.Start(Program(Call(961))) == ScenarioRuntimeStatus.Completed && second.Vm.ReturnValue == 2 &&
                words.SequenceEqual(second.Eyes.CaptureRandomState()) && second.Eyes.LastScheduledNanoseconds == stamp,
                "Successive root on one parent lifetime lost its retained RNG/deadline.");
            LovePlusProcessPersonEyesCommands.RetireOwner(key);
            Throws<InvalidOperationException>(() => LovePlusProcessPersonEyesCommands.ForProcess(second.Vm), "Retired explicit owner remained readable.");
            Throws<InvalidOperationException>(() => new Fixture(lifetime: key), "A retired lifetime key was silently revived.");
            var next = new Fixture(lifetime: new object());
            Need(!ReferenceEquals(next.Eyes, state) && next.HardwareReads == 2 && next.Eyes.Value == 0,
                "A genuinely new Process lifetime failed to allocate its own original constructor state.");
        }

        private static void VerifyRetirementAndReplacement()
        {
            var retired = new Fixture();
            Need(retired.Vm.Start(Program(Call(Wait), Call(961))) == ScenarioRuntimeStatus.Suspended, "Retirement fixture must suspend.");
            LovePlusProcessPersonEyesCommands.Retire(retired.Vm);
            Need(retired.Vm.Resume(retired.Vm.PendingTicket) == ScenarioRuntimeStatus.Faulted && retired.Vm.Error is InvalidOperationException,
                "Retired VM resumed961 against a stale Process.");
            var replaced = new Fixture();
            Need(replaced.Vm.Start(Program(Call(Wait), Call(961))) == ScenarioRuntimeStatus.Suspended, "Replacement fixture must suspend.");
            replaced.Vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Need(replaced.Vm.Resume(replaced.Vm.PendingTicket) == ScenarioRuntimeStatus.Faulted && replaced.Vm.Error is InvalidOperationException,
                "Changing the typed Process left old inputs usable.");
            var dead = new Fixture(); dead.Alive = false;
            Throws<ObjectDisposedException>(() => LovePlusProcessPersonEyesCommands.ForProcess(dead.Vm), "Actual host retirement validator was bypassed.");
        }

        private static void VerifyTickStatus()
        {
            var f = new Fixture(); f.Renewal = 3; var reads = f.Reads;
            LovePlusProcessPersonEyesCommands.Tick(f.Vm);
            Need(f.Eyes.Value == 0 && f.Reads == reads, "Idle VM polled eye timers.");
            f.Commands.Register(Prepare, _ =>
            {
                Need(f.Vm.Status == ScenarioRuntimeStatus.Running, "Actual VM command must be Running.");
                LovePlusProcessPersonEyesCommands.Tick(f.Vm);
                Need(f.Eyes.Value == 3, "Running Process tick was not admitted.");
                return ScenarioCommandResult.Completed();
            });
            Need(f.Vm.Start(Program(Call(Prepare), Call(Wait), Call(961))) == ScenarioRuntimeStatus.Suspended, "Tick fixture must suspend.");
            f.Renewal = 4; LovePlusProcessPersonEyesCommands.Tick(f.Vm);
            Need(f.Eyes.Value == 4, "Suspended VM lost its live Process tick.");
            f.Input.TickEnabled = false; f.Renewal = 1; reads = f.Reads;
            LovePlusProcessPersonEyesCommands.Tick(f.Vm);
            Need(f.Eyes.Value == 4 && reads == f.Reads, "Context+9d false still polled resources or clock.");
            f.Input.TickEnabled = true;
            Need(f.Vm.Resume(f.Vm.PendingTicket) == ScenarioRuntimeStatus.Completed && f.Vm.ReturnValue == 4, "Suspended getter result was wrong.");
            reads = f.Reads; LovePlusProcessPersonEyesCommands.Tick(f.Vm);
            Need(reads == f.Reads && f.Eyes.Value == 4, "Completed VM continued ticking its eye owner.");
            foreach (var debug in new[] { false, true })
            {
                var failed = new Fixture(); failed.Vm.Debugger.PauseOnError = debug;
                failed.Vm.Start(Program(Call(Fail)));
                Need(failed.Vm.Status == (debug ? ScenarioRuntimeStatus.DebugPaused : ScenarioRuntimeStatus.Faulted), "Failure/debug fixture status.");
                reads = failed.Reads; LovePlusProcessPersonEyesCommands.Tick(failed.Vm);
                Need(reads == failed.Reads, "Faulted or DebugPaused VM sampled an eye input.");
            }
        }

        private static void VerifyDriver()
        {
            var go = new GameObject("ProcessPersonEyesCommandSmokeTest");
            try
            {
                var driver = go.AddComponent<ScenarioRuntimeDriver>();
                var f = new Fixture(); f.Renewal = 4;
                driver.Initialize(f.Vm);
                Need(driver.StartScenario(Program(Call(Wait), Call(961))) == ScenarioRuntimeStatus.Suspended, "Driver fixture did not suspend.");
                var update = typeof(ScenarioRuntimeDriver).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
                Need(update != null, "Actual driver Update method.");
                driver.SetPaused(true); var reads = f.Reads;
                update.Invoke(driver, null);
                Need(driver.IsPaused && f.Eyes.Value == 2 && f.Reads == reads, "Paused driver advanced the Process owner.");
                driver.SetPaused(false); update.Invoke(driver, null);
                Need(!driver.IsPaused && f.Eyes.Value == 4 && f.Vm.Status == ScenarioRuntimeStatus.Suspended,
                    "Unpaused driver failed to tick a suspended non-timer Process.");
                Need(driver.ResumePending() == ScenarioRuntimeStatus.Completed && f.Vm.ReturnValue == 4, "Driver resume lost961 result.");
                var replacement = new Fixture();
                driver.Initialize(replacement.Vm);
                Throws<InvalidOperationException>(() => LovePlusProcessPersonEyesCommands.ForProcess(f.Vm), "Driver replacement did not retire its old binding.");
                //The batch Editor invocation may destroy a component that has
                //never entered PlayMode/Awake; Unity need not deliver OnDestroy
                //in that case. Deliver the actual callback explicitly to test
                //its production retirement body, then destroy the test object.
                //This is not an assertion about automatic PlayMode delivery.
                var onDestroy = typeof(ScenarioRuntimeDriver).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic);
                Need(onDestroy != null, "Actual driver OnDestroy method.");
                onDestroy.Invoke(driver, null);
                Throws<InvalidOperationException>(() => LovePlusProcessPersonEyesCommands.ForProcess(replacement.Vm),
                    "Actual driver OnDestroy callback did not retire its VM (explicit EditMode delivery).");
                UnityEngine.Object.DestroyImmediate(go); go = null;
            }
            finally { if (go != null) UnityEngine.Object.DestroyImmediate(go); }
        }

        private static string State(LovePlusProcessPersonEyes eyes) => eyes.Value + "/" + eyes.Baseline + "/" + eyes.Offset + "/" + eyes.Mode +
            "/" + eyes.Background + "/" + eyes.CapturedClock.Ticks + "/" + eyes.LastScheduledNanoseconds + "/" + eyes.IntervalNanoseconds +
            "/" + string.Join(",", eyes.CaptureRandomState());

        private static ScenarioOperation Call(int id, params uint[] arguments) => new ScenarioOperation
        {
            op = "call_native", function_id = id, function = id == 961 ? "getPersonEyes" : "controlled-host-test",
            argument_count = arguments.Length,
            arguments = arguments.Select((value, index) => new ScenarioArgument { push_index = index, value = Constant(value) }).ToArray()
        };
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = new JValue(value) };
        private static ScenarioObjectIr Program(params ScenarioOperation[] operations)
        {
            for (var index = 0; index < operations.Length; index++) operations[index].source_offsets = new[] { index + 10 };
            var result = operations.Length == 0 ? Constant(0) : new ScenarioExpression
                { kind = "operation_result", operation = operations[operations.Length - 1].op, source_offset = operations.Length + 9 };
            return new ScenarioObjectIr
            {
                index = 0, entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = Constant(0) },
                    terminator = new ScenarioTerminator { op = "return", value = result } } }
            };
        }
        private static void Throws<T>(Action action, string message) where T : Exception
        {
            try { action(); } catch (T) { checks++; return; }
            throw new InvalidOperationException(message);
        }
        private static void Need(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
