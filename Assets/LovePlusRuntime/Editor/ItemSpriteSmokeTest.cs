using System;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class ItemSpriteSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunOriginalModelChecks();
            RunProcessKvsChecks();
            var cases = 0;
            foreach (var replay in new byte[] { 0, 1, 2 })
            foreach (var native in new uint[] { 348, 349, 351, 352 })
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 8 }, new uint[] { 8, 0 }, new uint[] { 0, 8, 2 } })
            {
                using var sprite = new LovePlusItemSpriteProcess();
                sprite.Initialize(1, 0); sprite.SetBaseResourcesReady(true); sprite.SetGeometryReady(true); sprite.Tick(0);
                var trace = new System.Collections.Generic.List<string>();
                sprite.ResourceRequested += (_, generation) => { trace.Add("display"); sprite.CompleteItemResource(generation, true); };
                var commands = new NativeCommandRegistry();
                foreach (var id in new uint[] { 351, 352 }) commands.Register(id, c =>
                {
                    trace.Add("business"); c.GameState.WriteNativeValue(0xdead0101, 1); return ScenarioCommandResult.Completed();
                });
                var state = new ScenarioGameState(); var vm = new ScenarioRuntime(state, commands);
                LovePlusItemSpriteCommands.Configure(commands, vm, sprite, (category, item) =>
                    new LovePlusItemSpriteProcess.Request(category, item, 0x140f0000u + (ushort)item,
                        "explicit-native-binding-fixture", category == 4 ? (bool?)null : category == 6), replay);
                Require(vm.Start(Command(native, args)) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == args.Length,
                    "Item sprite command lost original arity.");
                var display = native == 348 ? args.Length > 0 && args.Last() <= 70 :
                    (native == 351 || native == 352) && args.Length >= 2;
                var business = replay == 0 && args.Length >= 2 && (native == 351 || native == 352);
                Require(trace.SequenceEqual(display ? business ? new[] { "display", "business" } : new[] { "display" } :
                    business ? new[] { "business" } : Array.Empty<string>()), "Gift display/business order or replay gate changed.");
                Require(state.SnapshotNativeValues().Count == (business ? 1 : 0), "Replay wrote native KVS or business state.");
                var foreign = new ScenarioRuntime(state, commands);
                Require(foreign.Start(Command(349, Array.Empty<uint>())) == ScenarioRuntimeStatus.Faulted,
                    "A retired VM's item command accepted a foreign runtime.");
                cases++;
            }
            var menu = LovePlusNativeCommands.CreateDefault(null);
            LovePlusLoverFoodSession.ConfigureMenuQueries(menu, 10);
            var query = new ScenarioRuntime(new ScenarioGameState(), menu);
            Require(query.Start(Command(702, new uint[] { 2, 26 })) == ScenarioRuntimeStatus.Completed && query.ReturnValue == 222,
                "Actual October food query was replaced by a cached/default value.");
            Debug.Log("LOVEPLUS_ITEM_SPRITE_BINDING_OK cases=" + cases + " arity/display-before-business/replay-no-write/retired/actual-menu");
        }

        private static void RunProcessKvsChecks()
        {
            var commands = new NativeCommandRegistry();
            commands.Register(563, _ => ScenarioCommandResult.Completed(0x12345678));
            using var manager = new LovePlusLoverFoodManagerState(null, 0, _ => { }, _ => { }, () => { }, includeMenuResultKey: true);
            using var wait = new LovePlusProcessKvsWait(hash => manager.TryReadProcessPending(hash, out var pending) && pending);
            wait.Configure(commands);
            ScenarioRuntime Invoke(params uint[] args)
            {
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands); vm.Start(Command(562, args)); return vm;
            }
            Require(Invoke().Status == ScenarioRuntimeStatus.Completed, "Unselected process KVS must not wait.");
            manager.BeginInitialize();
            var load = manager.PendingTicket;
            var initial = Invoke(LovePlusLoverFoodManagerState.InitializedHash);
            Require(initial.Status == ScenarioRuntimeStatus.Suspended && !wait.Advance(), "564 readiness was manufactured.");
            Require(manager.CompleteInitialLoad(load) && wait.Advance() && initial.Resume(initial.PendingTicket, wait.ResumeValue) == ScenarioRuntimeStatus.Completed && initial.ReturnValue == 1,
                "Real load publication did not resume562 with original arity.");
            var eighth = Invoke(LovePlusLoverFoodMenuSession.ResultHash);
            var query = new ScenarioRuntime(new ScenarioGameState(), commands);
            Require(query.Start(Command(563, new uint[] { 0x9b758429 })) == ScenarioRuntimeStatus.Completed &&
                query.ReturnValue == LovePlusLoverFoodMenuSession.ResultHash,
                "563 lost the actual process-local562 selection.");
            Require(query.Start(Command(563, new uint[] { 123 })) == ScenarioRuntimeStatus.Completed && query.ReturnValue == 0x12345678,
                "The process selector reader replaced unrelated563 consumers.");
            Require(eighth.Status == ScenarioRuntimeStatus.Suspended && manager.TryReadProcessPending(LovePlusLoverFoodMenuSession.ResultHash, out var dirty) && dirty,
                "No-menu owner omitted its original eighth pending key.");
            //No-argument and multi-argument562 retain the previous selector.
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 1, 2 }, new uint[] { 1, 2, 3 } })
            {
                var retained = Invoke(args);
                Require(retained.Status == ScenarioRuntimeStatus.Suspended && !wait.Advance() && wait.ResumeValue == args.Length,
                    "562 replaced its selector on a non-single arity.");
            }
            manager.Release();
            Require(wait.Advance(), "565 deletion did not finish the actual KVS wait.");
            Require(Invoke(LovePlusLoverFoodMenuSession.ResultHash).Status == ScenarioRuntimeStatus.Completed,
                "An unregistered key remained dirty after565.");
            manager.BeginInitialize(); manager.CompleteInitialLoad(manager.PendingTicket);
            manager.BeginFoodset(630, 17);
            Require(manager.State == 4 && manager.Effect == 17 && manager.PendingTicket != null &&
                manager.TryReadProcessValue(0x5fb9cab4, out var error) && error == 0x2d,
                "Original state4 foodset630 must update effect before publishing its pending error.");
            manager.Release();
            manager.BeginInitialize(); Invoke(LovePlusLoverFoodMenuSession.ResultHash); wait.Dispose();
            Require(wait.Ticket == null && !wait.Advance() && Invoke().Status == ScenarioRuntimeStatus.Faulted,
                "Disposed KVS owner accepted a command or late completion.");
            Debug.Log("LOVEPLUS_PROCESS_KVS_WAIT_OK absent/real-load/eighth-key/arity-retention/delete/retired");
        }

        private static ScenarioObjectIr Command(uint native, uint[] args) => new ScenarioObjectIr
        {
            entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
            blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { new ScenarioOperation
            {
                op = "call_native", function_id = native, argument_count = args.Length, source_offsets = new[] { 1 },
                arguments = args.Select((value, i) => new ScenarioArgument { push_index = i,
                    value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
            } }, state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "operation_result", source_offset = 1 },
                condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "operation_result", source_offset = 1 } } } }
        };
    }
}
