using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ProcessKvsSmokeTest
    {
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }

        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/process_kvs_native.json"));
            Require((string)document["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Unexpected original KVS proof.");
            var cases = 0;
            foreach (var row in document["rows"])
            {
                using var kvs = new LovePlusProcessKvs();
                for (var i = 0; i < (int)row["count"]; i++)
                {
                    var key = (uint)i + 1;
                    kvs.Register(key); kvs.Publish(key, uint.MaxValue - (uint)i);
                    if ((int)row["dirty"] != 0) kvs.Register(key);
                }
                var selected = (uint)row["key"];
                switch ((string)row["operation"])
                {
                    case "register": kvs.Register(selected); break;
                    case "publish": kvs.Publish(selected, 0x80000000); break;
                    case "remove": kvs.Remove(selected); break;
                    case "select": kvs.SelectWaitKey(selected); break;
                    default: throw new InvalidOperationException("Unknown original KVS operation.");
                }
                foreach (var observation in row["observations"])
                {
                    var key = (uint)observation["key"];
                    Require(kvs.TryRead(key, out var value) == (bool)observation["present"] && value == (uint)observation["value"], "Original KVS value/presence differs: " + row);
                    Require(kvs.TryReadPending(key, out var pending) == (bool)observation["present"] && pending == (bool)observation["pending"], "Original KVS dirty state differs: " + row);
                }
                Require(kvs.Count == (int)row["occupied"] && kvs.IsSelectedRequestPending == ((uint)row["complete"] == 0), "Original KVS capacity/562 completion differs: " + row);
                cases++;
            }
            VerifySharedOwnersAndCommands();
            Debug.Log("LOVEPLUS_PROCESS_KVS_OK original=" + cases + " capacity16/zero-slot/register-preserves/publish0/remove/selector plus actual shared process/food/input/menu/arity/retirement");
        }

        private static void VerifySharedOwnersAndCommands()
        {
            var state = new ScenarioGameState();
            var commands = new NativeCommandRegistry();
            LovePlusProcessKvsCommands.ConfigureDefault(commands);
            var process = new LovePlusLoverScriptProcessState();
            var first = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
            var second = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
            LovePlusProcessKvsCommands.Bind(first, new LovePlusProcessKvsCommands.Inputs());
            LovePlusProcessKvsCommands.Bind(second, new LovePlusProcessKvsCommands.Inputs());
            Require(ReferenceEquals(first.ProcessKvs, second.ProcessKvs) && ReferenceEquals(
                LovePlusProcessKvsCommands.WaitForProcess(first), LovePlusProcessKvsCommands.WaitForProcess(second)), "Stage VMs did not share their actual Process KVS/wait.");
            var kvs = first.ProcessKvs;
            using var manager = new LovePlusLoverFoodManagerState(null, 0, _ => { }, _ => { }, () => { });
            manager.BindProcessKvs(kvs);
            using var input = new LovePlusFoodInputSession(() => 0);
            input.BindProcessKvs(kvs);
            manager.BeginInitialize();
            input.Execute(533, Array.Empty<uint>());
            Require(kvs.Count == 14 && kvs.TryReadPending(LovePlusLoverFoodMenuSession.ResultHash, out var menuPending) && menuPending,
                "Food/input did not register the same original fourteen request keys.");
            Require(input.CaptureValues().Count == 6 && !manager.TryReadProcessValue(LovePlusFoodInputSession.HerResult, out _) &&
                state.SnapshotNativeValues().Count == 0, "A local producer exposed unrelated KVS keys or persisted transient state.");
            var load = manager.PendingTicket;
            var result = first.Start(Command(562, LovePlusLoverFoodManagerState.InitializedHash));
            var wait = LovePlusProcessKvsCommands.WaitForProcess(first);
            Require(result == ScenarioRuntimeStatus.Suspended && wait.ResumeValue == 1 && !wait.Advance() && kvs.Count == 15,
                "562 skipped a real resource request or changed its arity/selector registration.");
            Require(manager.CompleteInitialLoad(load) && wait.Advance() && first.Resume(first.PendingTicket, wait.ResumeValue) == ScenarioRuntimeStatus.Completed && first.ReturnValue == 1,
                "The actual resource callback did not publish and resume562.");
            input.Notify(LovePlusFoodInputSession.HerResult, uint.MaxValue);
            Require(second.Start(Command(563, LovePlusFoodInputSession.HerResult)) == ScenarioRuntimeStatus.Completed && second.ReturnValue == uint.MaxValue,
                "563 did not read the input producer's full-width value through the shared table.");
            Require(!kvs.TryRead(0xdeadbeef, out _) && second.Start(Command(563, 0xdeadbeef)) == ScenarioRuntimeStatus.Completed && second.ReturnValue == 0,
                "An unregistered KVS read manufactured a value or slot.");
            Require(second.Start(Command(563, 7, 19, 42)) == ScenarioRuntimeStatus.Completed && second.ReturnValue == 3,
                "563 lost its wrong-arity result.");
            var retainedSelector = kvs.Read(LovePlusProcessKvs.WaitSelectorHash);
            Require(second.Start(Command(562, 7, 19, 42)) == ScenarioRuntimeStatus.Completed && second.ReturnValue == 3 &&
                kvs.Read(LovePlusProcessKvs.WaitSelectorHash) == retainedSelector, "562 wrong arity changed the selector.");
            manager.Release();
            Require(kvs.TryRead(LovePlusFoodInputSession.HerResult, out var inputValue) && inputValue == uint.MaxValue &&
                !kvs.TryRead(LovePlusLoverFoodManagerState.InitializedHash, out _) && kvs.ContainsKey(LovePlusProcessKvs.WaitSelectorHash),
                "565 deleted unrelated input/selector state.");
            input.Execute(535, Array.Empty<uint>());
            Require(kvs.Count == 1, "535 did not remove exactly the six input keys.");
            LovePlusLoverCouponInventory.InitializeNewPlayer(state);
            using var menu = new LovePlusLoverFoodMenuSession(state, new LovePlusLoverWallet(), new DateTime(2026, 10, 15), null, _ => { });
            menu.BindProcessKvs(kvs);
            kvs.Register(LovePlusLoverFoodMenuSession.ResultHash); kvs.Publish(LovePlusLoverFoodMenuSession.ResultHash, 77);
            menu.Begin(-1, 0);
            Require(kvs.Read(LovePlusLoverFoodMenuSession.ResultHash) == 77 && kvs.TryReadPending(LovePlusLoverFoodMenuSession.ResultHash, out menuPending) && menuPending,
                "816 published before its completion poll.");
            Require(menu.PollCompletion() && kvs.Read(LovePlusLoverFoodMenuSession.ResultHash) == 0 &&
                kvs.TryReadPending(LovePlusLoverFoodMenuSession.ResultHash, out menuPending) && !menuPending, "816 poll failed to publish zero as a completed menu result.");
            foreach (var present in new[] { false, true })
            {
                var absent = new ScenarioRuntime(state, commands);
                LovePlusProcessKvsCommands.Bind(absent, new LovePlusProcessKvsCommands.Inputs { ProcessPresent = present, KvsOwnerPresent = false });
                Require(absent.Start(Command(563, 123)) == ScenarioRuntimeStatus.Completed && absent.ReturnValue == (present ? 0u : 1u), "563 confused missing Process and missing KVS.");
                Require(absent.Start(Command(562, 7, 19, 42)) == ScenarioRuntimeStatus.Completed && absent.ReturnValue == 3, "Absent process562 lost arity.");
            }
            var late = new ScenarioRuntime(state, commands);
            var oldStandalone = late.ProcessKvs;
            oldStandalone.Register(123); oldStandalone.Publish(123, 99);
            late.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Require(late.Start(Command(563, 123)) == ScenarioRuntimeStatus.Faulted,
                "A live standalone KVS silently forked when an actual Process was installed late.");
            LovePlusProcessKvsCommands.RetireStandalone(late);
            Require(oldStandalone.IsDisposed && late.Start(Command(563, 123)) == ScenarioRuntimeStatus.Completed && late.ReturnValue == 0,
                "An explicitly retired standalone owner prevented a fresh actual Process or leaked its result.");
            LovePlusProcessKvsCommands.RetireProcess(late.LoverScriptProcess);
            first.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Require(first.Start(Command(563, 123)) == ScenarioRuntimeStatus.Faulted, "An old runtime KVS binding accepted a replaced process.");
            LovePlusProcessKvsCommands.RetireProcess(process);
            Require(kvs.IsDisposed && second.Start(Command(563, 123)) == ScenarioRuntimeStatus.Faulted,
                "A retired Process accepted a late KVS command.");
        }

        private static ScenarioObjectIr Command(uint native, params uint[] args) => new ScenarioObjectIr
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
