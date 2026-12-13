using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class FinalRomSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Verify();
            Debug.Log("LOVEPLUS_FINAL_ROM_PASS: full opcode87 arities and save isolation; original release returns1.");
        }

        public static void RunRetailReturnBatchFromCommandLine()
        {
            Verify();
            var state = new ScenarioGameState();
            state.WriteNativeValue(508, 0x12345678);
            state.WriteNativeValue(514, 0x87654321);
            state.WriteNativeValue(610, 0xfedcba98);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var arguments = new[] { 0u, 0x80000000u, 17u, uint.MaxValue, 42u, 5u };
            foreach (var native in new[] { 508, 514, 610 })
            {
                for (var arity = 0; arity <= arguments.Length; arity++)
                {
                    var result = Execute(runtime, Call(native, arguments.Take(arity).ToArray()));
                    if (result != (uint)arity)
                        throw new InvalidOperationException($"Native {native} returned {result} for arity {arity}.");
                    if (runtime.PendingTicket != null || runtime.RegisteredAsyncCommands.Count != 0)
                        throw new InvalidOperationException($"Native {native} registered a wait.");
                }

                if (commands.GetImplementationStatus((uint)native) != NativeCommandImplementationStatus.Verified)
                    throw new InvalidOperationException($"Native {native} is still marked as portable.");
            }
            if (before != JsonConvert.SerializeObject(state.CaptureSnapshot()))
                throw new InvalidOperationException("A retail no-op changed persistent state.");
            Debug.Log("LOVEPLUS_RETAIL_RETURN_BATCH_PASS: 26 VM cases, synchronous returns and save isolation.");
        }

        public static void Verify()
        {
            var state = new ScenarioGameState();
            state.WriteNativeValue(2, 0x12345678);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            if (commands.GetImplementationStatus(2) != NativeCommandImplementationStatus.Verified)
                throw new InvalidOperationException("Release query still uses a portable fallback.");
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 0 }, new uint[] { 1 },
                new uint[] { uint.MaxValue }, new uint[] { 1, 2, 77 } })
                if (Execute(runtime, Call(2, args)) != 1)
                    throw new InvalidOperationException("isSDK_FINALROM differs from original release program.");
            if (before != JsonConvert.SerializeObject(state.CaptureSnapshot()))
                throw new InvalidOperationException("Release query changed persistent state.");
        }

        public static void RunRetailNoopBatchFromCommandLine()
        {
            // Independent original opcode87 evidence: LovePlusRetailNoopNative.
            // 1149/1150 are deliberately excluded: Process+88 changes behavior.
            var natives = new uint[] { 123, 150, 393, 417, 418, 419, 420, 424,
                677, 680, 681, 688, 690, 692, 758, 759, 760, 761, 877, 878,
                1020, 1047, 1073, 1074 };
            var state = new ScenarioGameState();
            state.WriteGlobal(60, 0xabcdef01);
            foreach (var native in natives) state.WriteNativeValue(native, 0x12345678);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var arguments = new[] { 0u, 0x80000000u, 17u, uint.MaxValue, 42u, 5u };
            foreach (var native in natives)
            {
                if (commands.GetImplementationStatus(native) != NativeCommandImplementationStatus.Verified)
                    throw new InvalidOperationException($"Native {native} is still marked as portable.");
                for (var arity = 0; arity <= arguments.Length; arity++)
                {
                    var result = Execute(runtime, Call((int)native, arguments.Take(arity).ToArray()));
                    if (result != (native == 393 ? 0u : (uint)arity))
                        throw new InvalidOperationException($"Native {native} differs from original for arity {arity}.");
                    if (runtime.PendingTicket != null || runtime.RegisteredAsyncCommands.Count != 0)
                        throw new InvalidOperationException($"Native {native} registered a wait.");
                    if (before != JsonConvert.SerializeObject(state.CaptureSnapshot()))
                        throw new InvalidOperationException($"Native {native} changed globals, native values or RNG.");
                }
            }
            Debug.Log("LOVEPLUS_RETAIL_NOOP_BATCH_PASS: 168 VM cases; verified returns, no waits or persistent writes.");
        }
    }
}
