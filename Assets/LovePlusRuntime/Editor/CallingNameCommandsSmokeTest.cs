using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual shared adapter/core/VM contracts. Candidate eligibility
    /// has separate original suites; window creation is a declared ticket seam.</summary>
    public static class CallingNameCommandsSmokeTest
    {
        private static int checks;
        private static readonly uint[] Ids = { 205, 331, 332, 333, 334, 335, 336, 337, 928, 959, 960, 973, 974 };
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/calling-name-protocol-native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Calling-name original protocol identity differs.");
            VerifyAbsentAndUnobserved();
            Verify205(proof);
            VerifyLazyChildren();
            VerifyWaitAndDestroy();
            VerifyNestedOwnership();
            VerifyOwnerRebinding();
            VerifyRetirementBoundary();
            VerifyExistingHandlers();
            return "LOVEPLUS_CALLING_NAME_COMMANDS_PASS checks=" + checks +
                " original205/absent-unknown/lazy-two-child/argc/arg0-only/real-VM/nested-root/old-owner/late-view/root-clear/retired-native-fault/preserved-wrappers; UI=ticket-seam device=0";
        }

        private sealed class Fixture
        {
            public readonly ScenarioGameState State = new();
            public readonly LovePlusProgressionState Progression = new();
            public readonly LovePlusPlayerProfile Profile = new("姓", "名", "せい", "めい", 1, 1);
            public readonly NativeCommandRegistry Commands = new();
            public readonly LovePlusLoverScriptProcessState Process = new();
            public readonly object Key = new();
            public readonly ScenarioRuntime Runtime;
            public readonly List<uint> Closed = new();
            public readonly List<ScenarioAsyncTicket> Tickets = new();
            public int HerAllocations, PlayerAllocations, Refreshes;
            public LovePlusLoverHerNameSession LastHer;
            public LovePlusLoverPlayerNameSession LastPlayer;
            public LovePlusCallingNameCommands.Inputs Input;
            public Fixture(bool? present = true)
            {
                LovePlusLoverPlayerNameSession.InitializeNativeConstructor(State);
                LovePlusCallingNameCommands.ConfigureDefault(Commands);
                Runtime = new ScenarioRuntime(State, Commands) { LoverScriptProcess = Process };
                Input = new LovePlusCallingNameCommands.Inputs
                {
                    ProcessPresent = present, ProcessOwner = Key, ReadCafeToken = () => 0,
                    CreateHer = CreateHer, CreatePlayer = CreatePlayer,
                    RefreshHerNames = () => Refreshes++,
                    ShowHer = session => Show(959, session?.Candidates.Count),
                    ShowPlayer = session => Show(973, session?.Candidates.Count), CloseSelection = Closed.Add
                };
                LovePlusCallingNameCommands.Bind(Runtime, Input);
            }
            public LovePlusLoverHerNameSession CreateHer()
            {
                HerAllocations++;
                return LastHer = new LovePlusLoverHerNameSession(State, Progression.LoverMode, null, inputs:
                    new LovePlusLoverHerNameSession.Inputs
                    { RelationshipPresent = false, PlayerPresent = false, BitPresent = false, U8Present = false, MapPresent = false });
            }
            public LovePlusLoverPlayerNameSession CreatePlayer()
            {
                PlayerAllocations++;
                return LastPlayer = new LovePlusLoverPlayerNameSession(State, Progression.LoverMode, Profile, null, inputs:
                    new LovePlusLoverPlayerNameSession.Inputs
                    {
                        ReadFriendshipLevel = _ => 0, ResetDailyRelationship = _ => { }, ReadNicknameQualification = _ => false,
                        Random = State.NextRandom, FindCallingReadings = (_, __) => Array.Empty<int>()
                    });
            }
            private ScenarioCommandResult Show(uint native, int? count)
            {
                if (!count.HasValue) throw new NotSupportedException("Observed missing naming child has no restored SelectWindow.");
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, (uint)count.Value, "name-protocol-" + native,
                    ScenarioResumeValueBinding.ArgumentSlot0, choiceListKind: ScenarioChoiceListKind.NativeMenu);
                Tickets.Add(ticket);
                //The shared adapter must replace this deliberately unrelated
                //portable return with the original opcode's argument count.
                return ScenarioCommandResult.Suspended(ticket, 0xdeadbeef);
            }
        }

        private static void VerifyAbsentAndUnobserved()
        {
            foreach (var explicitAbsence in new[] { false, true })
            foreach (var native in Ids)
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 0 }, new uint[] { 17, uint.MaxValue } })
            {
                var commands = new NativeCommandRegistry(); LovePlusCallingNameCommands.ConfigureDefault(commands);
                var state = new ScenarioGameState(); state.WriteGlobal(0, 0xcafe2222);
                var vm = new ScenarioRuntime(state, commands);
                if (explicitAbsence)
                    LovePlusCallingNameCommands.Bind(vm, new LovePlusCallingNameCommands.Inputs { ProcessPresent = false });
                var expected = native == 333 ? 1u : native == 205 || native == 336 ? 0u : (uint)args.Length;
                Need(vm.Start(Object(new[] { Call(native, 0, args) }), arguments: new uint[] { 0xcafe2222 }) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == expected,
                    "Missing Process native contract differs for " + native + ": " + vm.Error);
                Need(state.ReadGlobal(0) == 0xcafe2222 && vm.CaptureDebugSnapshot().arguments.Single(s => s.slot == 0).value == 0xcafe2222,
                    "An absent naming Process manufactured a cancel result.");
            }
            var unobserved = new ScenarioRuntime(new ScenarioGameState(), DefaultCommands())
            { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            Need(Run(unobserved, Call(205, 0)) == ScenarioRuntimeStatus.Faulted && unobserved.Error is NotSupportedException,
                "A present unobserved Process205 was silently treated as absent.");
            var unknown = new Fixture(null);
            Need(Run(unknown.Runtime, Call(333, 0)) == ScenarioRuntimeStatus.Faulted && unknown.Runtime.Error is NotSupportedException,
                "Unknown Process presence became a missing-child default.");
        }

        private static void Verify205(JObject proof)
        {
            var fixture = new Fixture();
            foreach (var row in proof["cafe205"]["rows"])
            {
                var token = ulong.Parse((string)row["token"], System.Globalization.NumberStyles.HexNumber);
                fixture.Input.ProcessPresent = (bool)row["process"];
                fixture.Input.ReadCafeToken = () => token;
                LovePlusCallingNameCommands.Bind(fixture.Runtime, fixture.Input);
                Need(Run(fixture.Runtime, Call(205, 0, row["args"].Values<uint>().ToArray())) == ScenarioRuntimeStatus.Completed &&
                    fixture.Runtime.ReturnValue == (uint)row["result"], "Original cached205 classification differs.");
            }
            Need(fixture.HerAllocations == 0 && fixture.PlayerAllocations == 0, "205 allocated a naming child.");
            fixture.Input.ProcessPresent = true; fixture.Input.ReadCafeToken = () => null;
            LovePlusCallingNameCommands.Bind(fixture.Runtime, fixture.Input);
            Need(Run(fixture.Runtime, Call(205, 0)) == ScenarioRuntimeStatus.Faulted && fixture.Runtime.Error is NotSupportedException,
                "An unknown cached205 token was replaced with zero.");
        }

        private static void VerifyLazyChildren()
        {
            var f = new Fixture();
            foreach (var native in new uint[] { 332, 333, 335, 336, 337, 928, 974 })
            {
                var expected = native == 333 ? 1u : native == 336 ? 0u : 2u;
                Need(Run(f.Runtime, Call(native, 0, 17, 19)) == ScenarioRuntimeStatus.Completed && f.Runtime.ReturnValue == expected,
                    "Absent naming child contract differs for " + native + ": " + f.Runtime.Error);
            }
            Need(Run(f.Runtime, Call(960, 0)) == ScenarioRuntimeStatus.Completed && f.Refreshes == 1 &&
                f.HerAllocations == 0 && f.PlayerAllocations == 0, "960 allocated a child instead of refreshing parent names.");
            Need(Run(f.Runtime, Call(331, 0), Call(334, 2, 0)) == ScenarioRuntimeStatus.Completed &&
                f.HerAllocations == 0 && f.PlayerAllocations == 0, "Invalid create arity allocated a child.");
            f.Commands.Register(65000, c =>
            {
                Need(f.LastHer?.IsCreated == true && f.LastPlayer == null && f.HerAllocations == 1,
                    "331 did not create exactly its own actual child.");
                return ScenarioCommandResult.Completed();
            });
            Need(Run(f.Runtime, Call(331, 0, 0), Call(65000, 2)) == ScenarioRuntimeStatus.Completed && !f.LastHer.IsCreated,
                "Actual root END did not delete the created HerName child.");
            f.Commands.Register(65000, c =>
            {
                Need(f.LastPlayer?.IsCreated == true && f.PlayerAllocations == 1 && !f.LastHer.IsCreated,
                    "334 failed to keep the independent HerName child absent.");
                return ScenarioCommandResult.Completed();
            }, replace: true);
            Need(Run(f.Runtime, Call(334, 0, 2, 0), Call(65000, 2)) == ScenarioRuntimeStatus.Completed && !f.LastPlayer.IsCreated,
                "Actual root END did not delete the created PlayerName child.");
            Need(Run(f.Runtime, Call(959, 0)) == ScenarioRuntimeStatus.Faulted && f.Runtime.Error is NotSupportedException &&
                f.HerAllocations == 1 && f.Tickets.Count == 0, "Missing child selection invented a menu or cancellation.");
            var voiceOnly = new Fixture();
            voiceOnly.Input.PlayerSession = voiceOnly.CreatePlayer();
            LovePlusCallingNameCommands.Bind(voiceOnly.Runtime, voiceOnly.Input);
            Need(Run(voiceOnly.Runtime, Call(336, 0, 2)) == ScenarioRuntimeStatus.Completed && voiceOnly.Runtime.ReturnValue == 0 &&
                !voiceOnly.LastPlayer.IsCreated, "A voice-only session wrapper became an allocated+178 child.");
        }

        private static void VerifyWaitAndDestroy()
        {
            var f = new Fixture(); var seen = new List<uint[]>();
            f.Commands.Register(65000, c =>
            {
                seen.Add(new[] { c.RequireLastArgument(), c.Runtime.CaptureDebugSnapshot().arguments.Single(s => s.slot == 0).value });
                return ScenarioCommandResult.Completed();
            });
            var operations = new[] { Call(331, 0, 0), Call(334, 2, 2, 0), Call(959, 4, 17, 19),
                Observe(6, 4), Call(928, 8, 17), Call(973, 10, 17), Observe(12, 10), Call(974, 14, 17, 19) };
            Need(Run(f.Runtime, operations) == ScenarioRuntimeStatus.Suspended && f.Runtime.PendingTicket.ResumeValueBinding == ScenarioResumeValueBinding.ArgumentSlot0,
                "Actual HerName command failed to suspend with original argument0 binding: " + f.Runtime.Error);
            var herTicket = f.Runtime.PendingTicket;
            Need(f.Runtime.Resume(herTicket, 1) == ScenarioRuntimeStatus.Suspended && seen.Count == 1 &&
                seen[0].SequenceEqual(new uint[] { 2, 1 }) && !f.LastHer.IsCreated && f.LastPlayer.IsCreated,
                "959 overwrote its argc result or928 deleted the independent PlayerName child.");
            var playerTicket = f.Runtime.PendingTicket;
            var rejected = false;
            try { f.Runtime.Resume(herTicket, 1); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && ReferenceEquals(f.Runtime.PendingTicket, playerTicket), "A late old naming ticket resumed the new menu.");
            Need(f.Runtime.Resume(playerTicket, 2) == ScenarioRuntimeStatus.Completed && seen.Count == 2 &&
                seen[1].SequenceEqual(new uint[] { 1, 2 }) && !f.LastPlayer.IsCreated &&
                f.Closed.SequenceEqual(new uint[] { 959, 973 }) && f.Runtime.ReturnValue == 2,
                "973/974 argc, independent destroy or scoped view closure differs.");
        }

        private static void VerifyNestedOwnership()
        {
            var f = new Fixture();
            f.Commands.Register(65000, c =>
            {
                Need(LovePlusCallingNameCommands.HerForProcess(c.Runtime)?.IsCreated == true &&
                    LovePlusCallingNameCommands.PlayerForProcess(c.Runtime)?.IsCreated == true,
                    "Nested CALL/RETURN or resume deleted its actual shared naming children.");
                return ScenarioCommandResult.Completed();
            });
            var child = Object(new[] { Call(65000, 0) });
            child.route = new ScenarioDispatchRoute { dispatch_route_high = 0x14003600, dispatch_route_low = 0x64010000 };
            child.entry_points[0].selector = 1;
            var vm = new ScenarioRuntime(f.State, f.Commands, scriptResolver: new ScenarioScriptCatalog().Add(child))
            { LoverScriptProcess = f.Process };
            LovePlusCallingNameCommands.Bind(vm, f.Input);
            var nested = new ScenarioOperation { op = "dispatch_token64", target_route_high = 0x14003600,
                target_route_low = 0x64010000, entry_selector = 1, token_hex = "0x1400360064010001", source_offsets = new[] { 4 } };
            Need(Run(vm, Call(331, 0, 0), Call(334, 2, 2, 0), nested, Call(959, 6), Call(65000, 8)) == ScenarioRuntimeStatus.Suspended,
                "Nested naming fixture did not reach its actual selection wait: " + vm.Error);
            Need(vm.Resume(vm.PendingTicket, 1) == ScenarioRuntimeStatus.Completed && !f.LastHer.IsCreated && !f.LastPlayer.IsCreated,
                "Naming children survived final root cleanup or failed to survive nested/resume.");
        }

        private static void VerifyOwnerRebinding()
        {
            var f = new Fixture();
            Need(Run(f.Runtime, Call(331, 0, 0)) == ScenarioRuntimeStatus.Completed && !f.LastHer.IsCreated,
                "First root did not close its real child.");
            var second = new ScenarioRuntime(f.State, f.Commands) { LoverScriptProcess = f.Process };
            LovePlusCallingNameCommands.Bind(second, f.Input);
            Need(Run(second, Call(331, 0, 0), Call(959, 2)) == ScenarioRuntimeStatus.Suspended && f.HerAllocations == 2 && f.LastHer.IsCreated,
                "A shared Process reused the preceding root's dead text wrapper.");
            var ticket = second.PendingTicket;
            var liveRejected = false;
            try { LovePlusCallingNameCommands.Bind(new ScenarioRuntime(f.State, f.Commands) { LoverScriptProcess = f.Process }, f.Input); }
            catch (InvalidOperationException) { liveRejected = true; }
            Need(liveRejected && f.LastHer.IsCreated, "A replacement VM stole a live naming root and its text scope.");
            LovePlusCallingNameCommands.Retire(f.Runtime); LovePlusCallingNameCommands.EndRoot(f.Runtime);
            Need(f.LastHer.IsCreated && ReferenceEquals(second.PendingTicket, ticket), "Late old VM retirement deleted the newer root's child.");
            Need(Run(f.Runtime, Call(333, 0)) == ScenarioRuntimeStatus.Faulted && f.Runtime.Error is InvalidOperationException && f.LastHer.IsCreated,
                "A former VM borrowed the newer binding or cleared its child on failure.");
            Need(second.Resume(ticket, 1) == ScenarioRuntimeStatus.Completed && !f.LastHer.IsCreated,
                "The admitted second root failed to clean its own naming child.");
            LovePlusCallingNameCommands.RetireOwner(f.Key);
            var rejected = false;
            try { LovePlusCallingNameCommands.Bind(new ScenarioRuntime(f.State, f.Commands), f.Input); }
            catch (InvalidOperationException) { rejected = true; }
            Need(rejected, "An actual retired Process lifetime was resurrected.");
        }

        private static void VerifyRetirementBoundary()
        {
            var f = new Fixture();
            var entry = LovePlusLoverDateEntryContext.FromArchive(0, 201, new DateTime(2026, 1, 1, 11, 0, 0), 11, 0);
            var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(), entry);
            stage.BindProcess(f.Commands, f.Process); f.Runtime.LoverDateStageContext = stage;
            LovePlusCallingNameCommands.Bind(f.Runtime, f.Input);
            stage.Dispose();
            f.Commands.Register(65000, _ => ScenarioCommandResult.Completed(17));
            Need(Run(f.Runtime, Call(65000, 0)) == ScenarioRuntimeStatus.Completed && f.Runtime.ReturnValue == 17,
                "Naming root bookkeeping threw before an unrelated native ran.");
            Need(Run(f.Runtime, Call(333, 0)) == ScenarioRuntimeStatus.Faulted && f.Runtime.Error is InvalidOperationException,
                "Retired naming access escaped Start or lost its VM fault boundary.");
            f.Runtime.LoverDateStageContext = null; LovePlusProcessKvsCommands.RetireProcess(f.Process);
            LovePlusCallingNameCommands.Bind(f.Runtime, f.Input);
            Need(Run(f.Runtime, Call(333, 0)) == ScenarioRuntimeStatus.Faulted && f.Runtime.Error is InvalidOperationException,
                "A retired typed Process without stage resurrected a naming child.");
        }

        private static void VerifyExistingHandlers()
        {
            var f = new Fixture(); var calls = 0;
            f.Commands.Register(205, _ => { calls++; return ScenarioCommandResult.Completed(17); }, replace: true);
            f.Input.ReadCafeToken = () => throw new InvalidOperationException("The existing205 handler must retain its own producer.");
            LovePlusCallingNameCommands.Bind(f.Runtime, f.Input);
            Need(Run(f.Runtime, Call(205, 0)) == ScenarioRuntimeStatus.Completed && calls == 1 && f.Runtime.ReturnValue == 17,
                "Binding naming inputs replaced an existing guarded/archived205 handler.");
            f.Input.ShowHer = _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 1,
                resumeValueBinding: ScenarioResumeValueBinding.ArgumentSlot0AndOperationResult,
                choiceListKind: ScenarioChoiceListKind.NativeMenu));
            Need(Run(f.Runtime, Call(331, 0, 0), Call(959, 2)) == ScenarioRuntimeStatus.Faulted && f.Runtime.Error is InvalidOperationException,
                "A naming selection was allowed to overwrite its native operation result.");
        }

        private static NativeCommandRegistry DefaultCommands()
        { var commands = new NativeCommandRegistry(); LovePlusCallingNameCommands.ConfigureDefault(commands); return commands; }
        private static ScenarioRuntimeStatus Run(ScenarioRuntime vm, params ScenarioOperation[] operations) => vm.Start(Object(operations));
        private static ScenarioObjectIr Object(ScenarioOperation[] operations)
        {
            var value = operations.Length == 0 ? Constant(0) : Result(operations.Last().source_offsets[0]);
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = value, condition_flag = Constant(0) },
                    terminator = new ScenarioTerminator { op = "return", value = value } } }
            };
        }
        private static ScenarioOperation Call(uint native, int offset, params uint[] arguments) => new()
        {
            op = "call_native", function_id = (int)native, argument_count = arguments.Length, source_offsets = new[] { offset },
            arguments = arguments.Select((value, index) => new ScenarioArgument { push_index = index, value = Constant(value) }).ToArray()
        };
        private static ScenarioOperation Observe(int offset, int source) => new()
        {
            op = "call_native", function_id = 65000, argument_count = 1, source_offsets = new[] { offset },
            arguments = new[] { new ScenarioArgument { push_index = 0, value = Result(source) } }
        };
        private static ScenarioExpression Constant(uint value) => new() { kind = "constant", value = value };
        private static ScenarioExpression Result(int source) => new() { kind = "operation_result", operation = "call_native", source_offset = source };
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
