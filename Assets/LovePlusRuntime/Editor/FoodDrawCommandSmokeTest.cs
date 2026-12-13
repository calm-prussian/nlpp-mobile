using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original request/KVS/ready contracts with actual VM and
    /// FoodManager. Graphics readiness is an explicit service input, no UI claim.</summary>
    public static class FoodDrawCommandSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            var original = JObject.Parse(File.ReadAllText("tools/data/foodset_opcode_native.json"));
            Need((string)original["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "FoodDraw original opcode proof has another code hash.");
            for (uint girl = 0; girl < 3; girl++)
            { RequestContracts(girl); LunchBoxReady(girl); }
            PresenceBoundaries(); Rebinding(); SpecializedWaitSelection(); ReinitializeAcrossProcess(); MixedWaitScope();
            return "LOVEPLUS_FOOD_DRAW_COMMAND_PASS checks=" + checks +
                " three-girl/570-571-argc-U16-synchronous-KVS/missing-global-child-retains-pending/" +
                "661-registration-real-readiness/missing-slot-keeps-native1-pending/rebind-retired-dispose/" +
                "565-retains-logical-child/unknown-before-write; graphicsService=explicit UI=0 device=0";
        }

        private static LovePlusLoverFoodManagerState Manager(uint girl, Action<LovePlusLoverFoodManagerState> show = null) =>
            new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(), girl, _ => { }, show ?? (_ => { }), () => { });
        private static void Ready(LovePlusLoverFoodManagerState manager)
        {
            manager.BeginInitialize();
            Need(manager.CompleteInitialLoad(manager.PendingTicket), "Actual initial resource completion was rejected.");
            manager.ReceiveTableOffsetGirl(0);
            manager.BeginFoodset(1);
            Need(manager.CompleteFoodsetPresentation(manager.PendingTicket), "Actual foodset completion was rejected.");
        }
        private static ScenarioRuntime Vm(NativeCommandRegistry commands) =>
            new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };

        private static void RequestContracts(uint girl)
        {
            var commands = LovePlusNativeCommands.CreateDefault(null); var vm = Vm(commands);
            using (var manager = Manager(girl))
            {
                manager.Configure(commands, vm); Ready(manager);
                Need(LovePlusFoodDrawCommands.TryGetBoundInputs(vm, out var input) &&
                    input.ManagerPresent == true && input.FoodChildPresent == true && ReferenceEquals(input.Manager, manager) &&
                    ReferenceEquals(input.ProcessKvs, vm.ProcessKvs), "Actual FoodManager did not seal its two owner layers and Process KVS.");
                var rng = vm.GameState.CaptureRandomState();
                for (var argc = 0; argc <= 3; argc++)
                {
                    vm.ProcessKvs.Publish(LovePlusFoodDrawCommands.EatableCountHash, 77);
                    Need(Query(vm, 570, Enumerable.Repeat(123u, argc).ToArray()) == argc &&
                        vm.ProcessKvs.Read(LovePlusFoodDrawCommands.EatableCountHash) == 3 &&
                        vm.ProcessKvs.TryReadPending(LovePlusFoodDrawCommands.EatableCountHash, out var pending) && !pending,
                        "Original570 any-arity request did not publish three visible dishes synchronously.");
                }
                vm.ProcessKvs.Publish(LovePlusFoodDrawCommands.EatableFieldHash, 77);
                Need(Query(vm, 571) == 0 && vm.ProcessKvs.Read(LovePlusFoodDrawCommands.EatableFieldHash) == 77 &&
                    vm.ProcessKvs.TryReadPending(LovePlusFoodDrawCommands.EatableFieldHash, out var oldPending) && !oldPending,
                    "Zero-argument571 changed a key that the original does not request.");
                foreach (var args in new[] { new uint[] { 0 }, new uint[] { 1, 0 }, new uint[] { 88, 0x10001, 0x10000 } })
                    Need(Query(vm, 571, args) == args.Length && vm.ProcessKvs.Read(LovePlusFoodDrawCommands.EatableFieldHash) == 3 &&
                        vm.ProcessKvs.TryReadPending(LovePlusFoodDrawCommands.EatableFieldHash, out var pending) && !pending,
                        "Original571 default field1, last two arguments or U16 packet differ.");
                Need(Query(vm, 571, 1, 65535) == 2 && vm.ProcessKvs.Read(LovePlusFoodDrawCommands.EatableFieldHash) == 0,
                    "Missing visible dish did not publish original0.");
                manager.ReleaseProcessPresentation();
                Need(LovePlusFoodDrawCommands.HasFoodManager(vm) && Query(vm, 570) == 0 &&
                    vm.ProcessKvs.Read(LovePlusFoodDrawCommands.EatableCountHash) == 0,
                    "Root model release incorrectly retired FoodDraw's logical+5c child.");
                manager.Release();
                Need(LovePlusFoodDrawCommands.HasFoodManager(vm) && Query(vm, 570) == 0 &&
                    !vm.ProcessKvs.ContainsKey(LovePlusFoodDrawCommands.EatableCountHash),
                    "565 created a query key or destroyed the retained logical FoodDraw child.");
                Need(vm.GameState.CaptureRandomState().SequenceEqual(rng), "FoodDraw requests consumed RNG.");
            }
        }

        private static void PresenceBoundaries()
        {
            foreach (var managerPresent in new[] { false, true })
            {
                var commands = LovePlusNativeCommands.CreateDefault(null); var vm = Vm(commands);
                LovePlusFoodDrawCommands.Bind(vm, new LovePlusFoodDrawCommands.Inputs
                { ManagerPresent = managerPresent, FoodChildPresent = false });
                foreach (var native in new[] { 570, 571 })
                {
                    var key = native == 570 ? LovePlusFoodDrawCommands.EatableCountHash : LovePlusFoodDrawCommands.EatableFieldHash;
                    vm.ProcessKvs.Register(key); vm.ProcessKvs.Publish(key, 77);
                    var args = native == 570 ? Array.Empty<uint>() : new uint[] { 1, 0 };
                    Need(Query(vm, native, args) == args.Length && vm.ProcessKvs.Read(key) == 77 &&
                        vm.ProcessKvs.TryReadPending(key, out var pending) && pending,
                        "Absent global/child published fake0 or changed retained request value.");
                }
                vm.ProcessKvs.Register(LovePlusLoverFoodManagerState.FoodsetHash);
                vm.ProcessKvs.Publish(LovePlusLoverFoodManagerState.FoodsetHash, 77);
                uint? setReturn = null;
                vm.NativeCommandExecuted += (c, r) => { if (c.Operation.function_id == 661) setReturn = r.ReturnValue; };
                Need(vm.Start(Program(Call(661, 0, 246808), Call(1, 1))) == ScenarioRuntimeStatus.Suspended &&
                    setReturn == 1 && vm.ProcessKvs.Read(LovePlusLoverFoodManagerState.FoodsetHash) == 77 &&
                    LovePlusFoodDrawCommands.IsLoadPending(vm) && vm.PendingTicket != null &&
                    !LovePlusFoodDrawCommands.IsRegisteredLoadWaitComplete(vm, vm.PendingTicket),
                    "Default native1 completed a661 request with no receiver.");
                var ticket = vm.PendingTicket;
                vm.ProcessKvs.Publish(LovePlusLoverFoodManagerState.FoodsetHash, 1);
                Need(LovePlusFoodDrawCommands.IsRegisteredLoadWaitComplete(vm, ticket) &&
                    vm.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed, "Actual KVS publication did not finish the scoped native1 wait.");
                Need(!LovePlusFoodDrawCommands.IsLoadPending(vm), "Published661 key remained pending.");
                vm.ProcessKvs.Remove(LovePlusLoverFoodManagerState.FoodsetHash);
                Need(LovePlusFoodDrawCommands.IsLoadPending(vm), "Original742618 missing-slot wait was treated as ready.");
                //Wrong arity still gets the original async registration; the
                //subsequent native1 must observe the missing slot, not fake ready.
                Need(vm.Start(Program(Call(661, 0), Call(1, 1))) == ScenarioRuntimeStatus.Suspended,
                    "Wrong-arity661 plus missing key incorrectly completed native1.");
                Need(!ReferenceEquals(vm.PendingTicket, ticket), "A new661 request reused an already completed wait ticket.");
                var oldWait = vm.PendingTicket;
                LovePlusFoodDrawCommands.Bind(vm, new LovePlusFoodDrawCommands.Inputs
                    { ManagerPresent = false, FoodChildPresent = false });
                Reject(() => LovePlusFoodDrawCommands.IsRegisteredLoadWaitComplete(vm, oldWait),
                    "An old661 ticket survived replacement of its sealed FoodDraw binding.");
            }
            var registry = LovePlusNativeCommands.CreateDefault(null); var unknown = Vm(registry);
            LovePlusFoodDrawCommands.Bind(unknown, new LovePlusFoodDrawCommands.Inputs());
            unknown.ProcessKvs.Register(LovePlusFoodDrawCommands.EatableCountHash);
            unknown.ProcessKvs.Publish(LovePlusFoodDrawCommands.EatableCountHash, 77);
            Need(unknown.Start(Program(Call(570, 0))) == ScenarioRuntimeStatus.Faulted && unknown.Error is NotSupportedException &&
                unknown.ProcessKvs.Read(LovePlusFoodDrawCommands.EatableCountHash) == 77 &&
                unknown.ProcessKvs.TryReadPending(LovePlusFoodDrawCommands.EatableCountHash, out var dirty) && !dirty,
                "Unknown FoodDraw owner changed KVS before rejecting the unsupported input.");
            var absent = Vm(LovePlusNativeCommands.CreateDefault(null));
            LovePlusFoodDrawCommands.Bind(absent, new LovePlusFoodDrawCommands.Inputs
                { ManagerPresent = false, FoodChildPresent = false, ProcessKvsPresent = false });
            Need(LovePlusFoodDrawCommands.IsLoadPending(absent), "Original absent+18c was reported ready.");
            var noProcess = Vm(LovePlusNativeCommands.CreateDefault(null));
            LovePlusFoodDrawCommands.Bind(noProcess, new LovePlusFoodDrawCommands.Inputs
                { ProcessPresent = false, ManagerPresent = false, FoodChildPresent = false });
            Need(Query(noProcess, 661, 246808) == 1, "661's original no-Process arity return was lost.");
            Reject(() => LovePlusFoodDrawCommands.IsLoadPending(noProcess), "Original no-Process native1 unsafe boundary was guessed ready.");
        }

        private static void LunchBoxReady(uint girl)
        {
            var shows = 0; var commands = LovePlusNativeCommands.CreateDefault(null); var vm = Vm(commands);
            using (var manager = Manager(girl, _ => shows++))
            {
                manager.Configure(commands, vm);
                manager.BeginInitialize(); manager.CompleteInitialLoad(manager.PendingTicket);
                manager.ReceiveTableOffsetGirl(girl);
                var registered = 0;
                manager.BindRegisteredLoadWait(_ =>
                {
                    Need(vm.RegisteredAsyncCommands.Contains(661u), "661 load consumer ran before original async registration.");
                    registered++;
                    LovePlusFoodDrawCommands.TryCreateRegisteredLoadWait(vm, out var ticket); return ticket;
                });
                Need(vm.Start(Program(Call(661, 0, 246808), Call(1, 1))) == ScenarioRuntimeStatus.Suspended &&
                    registered == 1 && shows == 1 && manager.IsLunchBox && manager.Foodset == 246808 &&
                    manager.Effect == 1 && manager.Dishes.Count == 3 && !manager.FoodsetPresentationReady &&
                    LovePlusFoodDrawCommands.IsLoadPending(vm), "661 did not preserve packed food, default effect, real resource wait or registration order.");
                var ticket = vm.PendingTicket; var managerTicket = manager.PendingTicket;
                var otherCommands = LovePlusNativeCommands.CreateDefault(null); var foreign = Vm(otherCommands);
                Reject(() => manager.Configure(otherCommands, foreign), "A pending FoodDraw load was moved into another VM/KVS.");
                Need(LovePlusFoodDrawCommands.TryGetBoundInputs(vm, out _) && !LovePlusFoodDrawCommands.IsRegisteredLoadWaitComplete(vm, ticket),
                    "Rejected rebind invalidated the existing owner or completed resource readiness.");
                Need(manager.CompleteFoodsetPresentation(managerTicket) && manager.FoodsetPresentationReady &&
                    !LovePlusFoodDrawCommands.IsLoadPending(vm) && LovePlusFoodDrawCommands.IsRegisteredLoadWaitComplete(vm, ticket) &&
                    vm.Resume(ticket, 1) == ScenarioRuntimeStatus.Completed && vm.RegisteredAsyncCommands.Count == 0,
                    "Actual completed food resources did not publish KVS and continue661/native1.");
                var beforeShows = shows;
                Need(Query(vm, 661, 1, 2, 3) == 3 && shows == beforeShows &&
                    !LovePlusFoodDrawCommands.IsLoadPending(vm), "Wrong-arity661 sent a resource request or changed a completed KVS word.");
            }
        }

        private static void Rebinding()
        {
            var firstCommands = LovePlusNativeCommands.CreateDefault(null); var first = Vm(firstCommands);
            using (var manager = Manager(0))
            {
                manager.Configure(firstCommands, first); Ready(manager); Query(first, 570);
                var secondCommands = LovePlusNativeCommands.CreateDefault(null); var second = Vm(secondCommands);
                manager.Configure(secondCommands, second);
                Reject(() => LovePlusFoodDrawCommands.TryGetBoundInputs(first, out _), "Old VM still owned a rebound FoodDraw generation.");
                Need(first.Start(Program(Call(571, 0))) == ScenarioRuntimeStatus.Faulted &&
                    first.Error is InvalidOperationException, "Old FoodDraw registry bypassed generation protection on zero-argument571.");
                Need(LovePlusFoodDrawCommands.TryGetBoundInputs(second, out var input) && ReferenceEquals(input.ProcessKvs, second.ProcessKvs),
                    "New FoodDraw generation did not attach the actual second Process KVS.");
                Ready(manager); Need(Query(second, 570) == 0 && second.ProcessKvs.Read(LovePlusFoodDrawCommands.EatableCountHash) == 3,
                    "New generation could not use its own actual food model/KVS.");
                manager.Dispose();
                Need(second.Start(Program(Call(570, 0))) == ScenarioRuntimeStatus.Faulted && second.Error is InvalidOperationException,
                    "Disposed FoodDraw accepted another query/publication.");
            }
        }

        private static void SpecializedWaitSelection()
        {
            foreach (var final in new[] { 20, 21, 50 })
            {
                var commands = LovePlusNativeCommands.CreateDefault(null); var vm = Vm(commands);
                LovePlusFoodDrawCommands.Bind(vm, new LovePlusFoodDrawCommands.Inputs
                    { ManagerPresent = null, FoodChildPresent = null, ProcessKvsPresent = null });
                //Only the unrelated audio/model command body is a control
                //seam. Actual VM async registration and FoodDraw selection run.
                commands.Register((uint)final, _ => ScenarioCommandResult.Completed(), replace: true);
                commands.Register(65000, c =>
                {
                    Need(c.Runtime.RegisteredAsyncCommands.SequenceEqual(new uint[] { 661, (uint)final }) &&
                        !LovePlusFoodDrawCommands.TryCreateRegisteredLoadWait(c.Runtime, out _),
                        "FoodDraw fallback read unknown KVS or preempted the final audio/model wait.");
                    return ScenarioCommandResult.Completed();
                });
                Need(vm.Start(Program(Call(661, 0), Call(final, 1), Call(65000, 2))) == ScenarioRuntimeStatus.Completed,
                    "Specialized final wait selection changed: " + vm.Error);
            }
        }

        private static void ReinitializeAcrossProcess()
        {
            using (var manager = Manager(0))
            {
                ScenarioRuntime previous = null;
                for (uint girl = 0; girl < 3; girl++)
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null); var vm = Vm(commands);
                    //Bind the new Process before native564's equivalent key
                    //registration. A previous bound Process is never migrated.
                    manager.Configure(commands, vm);
                    manager.BeginInitialize(girl); manager.CompleteInitialLoad(manager.PendingTicket);
                    manager.ReceiveTableOffsetGirl(girl);
                    Need(vm.ProcessKvs.ContainsKey(LovePlusLoverFoodManagerState.FoodsetHash),
                        "Initialize on the actual new Process did not register its Foodset key.");
                    manager.BindRegisteredLoadWait(_ =>
                    { LovePlusFoodDrawCommands.TryCreateRegisteredLoadWait(vm, out var ticket); return ticket; });
                    Need(vm.Start(Program(Call(661, 0, 0), Call(1, 1))) == ScenarioRuntimeStatus.Suspended,
                        "Reused manager did not wait for the next girl's actual resources.");
                    var wait = vm.PendingTicket;
                    Need(manager.CompleteFoodsetPresentation(manager.PendingTicket) && manager.FoodsetPresentationReady &&
                        LovePlusFoodDrawCommands.IsRegisteredLoadWaitComplete(vm, wait) &&
                        vm.Resume(wait, 1) == ScenarioRuntimeStatus.Completed,
                        "Real readiness did not complete the new Process KVS after manager reuse.");
                    if (previous != null) Reject(() => LovePlusFoodDrawCommands.TryGetBoundInputs(previous, out _),
                        "Reused manager retained its previous Process generation.");
                    previous = vm;
                }
                //Deliberately reproduce the graphics fixture's original wrong
                //order. Ready is real, but all keys were registered in old KVS.
                manager.BeginInitialize(0); manager.CompleteInitialLoad(manager.PendingTicket);
                var wrongCommands = LovePlusNativeCommands.CreateDefault(null); var wrong = Vm(wrongCommands);
                manager.Configure(wrongCommands, wrong);
                manager.BindRegisteredLoadWait(_ =>
                { LovePlusFoodDrawCommands.TryCreateRegisteredLoadWait(wrong, out var ticket); return ticket; });
                Need(!wrong.ProcessKvs.ContainsKey(LovePlusLoverFoodManagerState.FoodsetHash) &&
                    wrong.Start(Program(Call(661, 0, 0), Call(1, 1))) == ScenarioRuntimeStatus.Suspended,
                    "New Process silently inherited keys registered by another Process.");
                var wrongWait = wrong.PendingTicket;
                Need(manager.CompleteFoodsetPresentation(manager.PendingTicket) && manager.FoodsetPresentationReady &&
                    !LovePlusFoodDrawCommands.IsRegisteredLoadWaitComplete(wrong, wrongWait) &&
                    !wrong.ProcessKvs.ContainsKey(LovePlusLoverFoodManagerState.FoodsetHash),
                    "Model readiness invented a missing new-Process KVS slot.");
            }
        }

        private sealed class FadeScreen : IScenarioScreenSink
        {
            public bool Fading;
            public void Fade(bool fadeOut, uint mode, uint durationMilliseconds) => Fading = durationMilliseconds != 0;
            public void PushSubMenu(uint menuType) { }
            public uint? PopSubMenu() => null;
        }

        private static void MixedWaitScope()
        {
            foreach (var foodPending in new[] { false, true })
            {
                var screen = new FadeScreen();
                var commands = LovePlusNativeCommands.CreateDefault(null, screen: screen); var vm = Vm(commands);
                LovePlusFoodDrawCommands.Bind(vm, new LovePlusFoodDrawCommands.Inputs
                    { ManagerPresent = false, FoodChildPresent = false });
                vm.ProcessKvs.Register(LovePlusLoverFoodManagerState.FoodsetHash);
                if (!foodPending) vm.ProcessKvs.Publish(LovePlusLoverFoodManagerState.FoodsetHash, 1);
                //Zero-arity661 only registers the original async entry. The
                //actual screen command is still fading when native1 executes.
                Need(vm.Start(Program(Call(661, 0), Call(6, 1, 0, 1000), Call(1, 2))) == ScenarioRuntimeStatus.Faulted &&
                    vm.Error is NotSupportedException && screen.Fading,
                    "Food-only default wait ignored a still-fading screen in [661,6], pending=" + foodPending);
            }
            //An explicit enclosing all-wait consumer owns the full mixed list.
            //Its completed/null answer must not invoke the food-only fallback.
            var readyScreen = new FadeScreen(); ScenarioRuntime completeVm = null; var consumerCalls = 0;
            var readyCommands = LovePlusNativeCommands.CreateDefault(null, screen: readyScreen, createAllWaitTicket: () =>
            {
                Need(completeVm.RegisteredAsyncCommands.SequenceEqual(new uint[] { 661, 6 }) && readyScreen.Fading,
                    "Mixed consumer did not receive both actual async registrations.");
                consumerCalls++; readyScreen.Fading = false; return null;
            });
            completeVm = Vm(readyCommands);
            LovePlusFoodDrawCommands.Bind(completeVm, new LovePlusFoodDrawCommands.Inputs
                { ManagerPresent = false, FoodChildPresent = false });
            completeVm.ProcessKvs.Register(LovePlusLoverFoodManagerState.FoodsetHash);
            completeVm.ProcessKvs.Publish(LovePlusLoverFoodManagerState.FoodsetHash, 1);
            Need(completeVm.Start(Program(Call(661, 0), Call(6, 1, 0, 1000), Call(1, 2))) == ScenarioRuntimeStatus.Completed &&
                consumerCalls == 1 && !readyScreen.Fading,
                "Completed enclosing mixed wait was replaced by the food-only fallback.");
        }

        private static uint Query(ScenarioRuntime vm, int native, params uint[] args)
        {
            Need(vm.Start(Program(Call(native, 0, args))) == ScenarioRuntimeStatus.Completed,
                "FoodDraw VM command failed: " + native + " " + vm.Error);
            return vm.ReturnValue;
        }
        private static ScenarioOperation Call(int native, int offset, params uint[] args) => new ScenarioOperation
        {
            op = "call_native", function_id = native, argument_count = args.Length, source_offsets = new[] { offset },
            arguments = args.Select((v, i) => new ScenarioArgument { push_index = i,
                value = new ScenarioExpression { kind = "constant", value = v } }).ToArray()
        };
        private static ScenarioObjectIr Program(params ScenarioOperation[] operations)
        {
            var result = new ScenarioExpression { kind = "operation_result", source_offset = operations.Last().source_offsets[0] };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } }
            };
        }
        private static void Reject(Action action, string message)
        {
            var rejected = false;
            try { action(); } catch (Exception e) when (e is InvalidOperationException || e is NotSupportedException) { rejected = true; }
            Need(rejected, message);
        }
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
