using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class RetailGenericNoopSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var cases = Verify();
            Debug.Log("LOVEPLUS_RETAIL_GENERIC_NOOP_PASS cases=" + cases + "; original arity, no waits or state writes.");
        }

        public static int Verify()
        {
            var natives = new uint[] { 287, 310, 312, 326, 327, 426, 427, 434, 435, 436, 676, 481 };
            var state = new ScenarioGameState();
            state.WriteGlobal(60, 0x13579bdf);
            foreach (var native in natives) state.WriteNativeValue(native, 0xabcdef01);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var arguments = new uint[] { 0, 0x80000000, 17, uint.MaxValue, 42, 5 };
            var count = 0;
            foreach (var native in natives)
            {
                if (commands.GetImplementationStatus(native) != NativeCommandImplementationStatus.Verified)
                    throw new InvalidOperationException("A retail no-op still uses the portable registration: " + native);
                for (var arity = 0; arity <= arguments.Length; arity++)
                {
                    if (Execute(vm, Call((int)native, arguments.Take(arity).ToArray())) != (uint)arity)
                        throw new InvalidOperationException("Original retail arity differs: " + native + "/" + arity);
                    if (vm.PendingTicket != null || vm.RegisteredAsyncCommands.Count != 0)
                        throw new InvalidOperationException("A synchronous retail no-op registered a wait: " + native);
                    if (before != JsonConvert.SerializeObject(state.CaptureSnapshot()))
                        throw new InvalidOperationException("A retail no-op changed globals, RNG or native values: " + native);
                    count++;
                }
            }
            return count;
        }
    }
}
