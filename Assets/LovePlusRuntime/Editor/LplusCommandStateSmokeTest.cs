using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LplusCommandStateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Debug.Log("LOVEPLUS_LPLUS_COMMAND_STATE_PASS cases=" + Verify() + "; original timer/mode/type and lifetime.");
        }

        public static int Verify()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lplus_command_state_native.json"));
            var epoch = new DateTime(2000, 1, 1);
            var count = 0;
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState();
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var native = (int)row["native"];
                var values = row["arguments"].Values<uint>().ToArray();
                LovePlusMiniGameControllerState mini = null;
                LovePlusLplusScriptState lplus = null;
                if (native == 602)
                {
                    var allocate = true;
                    mini = new LovePlusMiniGameControllerState(() => allocate);
                    if ((bool)row["created"]) mini.Select((uint)row["initial_kind"]);
                    allocate = (bool)row["allocation"];
                    LovePlusMiniGameControllerState.Configure(commands, mini);
                }
                else if ((bool)row["owner"])
                {
                    var now = row["now"] == null ? epoch : epoch.AddMilliseconds((long)row["now"]);
                    var start = row["start"] == null ? epoch : epoch.AddMilliseconds((long)row["start"]);
                    lplus = new LovePlusLplusScriptState(() => now, () => start);
                    lplus.SelectObject(row["token"] == null ? 0 : (ulong)row["token"], row["minutes"] == null ? (byte)0 : (byte)row["minutes"]);
                    lplus.Configure(commands, vm, _ => { });
                    if (native == 482) Execute(vm, Call(482, (uint)row["initial_mode"]));
                }
                if (Execute(vm, Call(native, values)) != (uint)row["result"])
                    throw new InvalidOperationException("Original L+ command result differs: " + native + "/" + count);
                if (native == 482 && (bool)row["owner"] && Execute(vm, Call(483, 17, 19, 23)) != (uint)row["getter_result"])
                    throw new InvalidOperationException("The real482 producer did not feed483.");
                if (mini != null && (mini.Created != (bool)row["final_created"] || mini.ReadType() != (uint)row["kind"]))
                    throw new InvalidOperationException("The application controller lost602's selected type.");
                if (vm.PendingTicket != null || vm.RegisteredAsyncCommands.Count != 0 ||
                    before != JsonConvert.SerializeObject(state.CaptureSnapshot()))
                    throw new InvalidOperationException("A synchronous transient command changed saved state or waited.");
                lplus?.Dispose(); count++;
            }
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
            using (var owner = new LovePlusLplusScriptState(() => epoch, () => epoch))
            {
                owner.Configure(registry, runtime, _ => { });
                NeedFailure(runtime, 483, "Unknown native fashion mode was guessed.");
                Execute(runtime, Call(482, 255));
                if (Execute(runtime, Call(483)) != 255) throw new Exception("Mode byte lost its signedness.");
                NeedFailure(new ScenarioRuntime(new ScenarioGameState(), registry), 477, "Another VM used the L+ owner.");
                owner.Dispose();
                NeedFailure(runtime, 477, "A retired L+ owner remained active.");
            }
            VerifyMiniGameDeliveryRetirement();
            return count;
        }

        private static void VerifyMiniGameDeliveryRetirement()
        {
            var mini = LovePlusMiniGameControllerState.Application;
            var first = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            var second = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null))
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(1), RejectGenericPortableCommands = true };
            Execute(first, Call(602, uint.MaxValue));
            if (!mini.Created || mini.ReadType() != uint.MaxValue)
                throw new InvalidOperationException("602 did not establish a shared delivery.");
            if (Execute(second, Call(1045, 7, 11)) != 2 || mini.Created || mini.Kind != 0 ||
                Execute(first, Call(1045)) != 0 || first.RegisteredAsyncCommands.Count != 0 ||
                second.RegisteredAsyncCommands.Count != 0 || second.GameState.SnapshotNativeValues().Count != 0)
                throw new InvalidOperationException("1045 failed shared, synchronous retirement or repeated cleanup.");
            Execute(first, Call(602, 4));
            if (!mini.Created || mini.ReadType() != 4)
                throw new InvalidOperationException("602 could not create a new delivery after 1045.");
            Execute(second, Call(1045));
            Debug.Log("LOVEPLUS_MINI_GAME_DELIVERY_OK shared reset/repeat/recreate");
        }

        private static void NeedFailure(ScenarioRuntime runtime, int native, string message)
        {
            try { Execute(runtime, Call(native)); }
            catch (InvalidOperationException) { return; }
            catch (NotSupportedException) { return; }
            throw new Exception(message);
        }
    }
}
