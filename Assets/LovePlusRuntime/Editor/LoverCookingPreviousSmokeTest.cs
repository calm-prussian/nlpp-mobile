using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverCookingPreviousSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_cooking_previous_native.json"));
            foreach (var row in doc["rows"])
            {
                var state = new ScenarioGameState(); state.WriteU8Flag(0x0400021c, (uint)row["previous"]);
                CheckVm(state, new[] { (uint)row["food"], 0u, 0u }.Take((int)row["arity"]).ToArray(), (byte)row["replay"], (uint)row["result"], row.ToString());
                Require(state.ReadU8Flag(0x0400021c) == (uint)row["previous"], "Query modified previous cooking");
            }
            CheckProcessOwners();
            Debug.Log("LoverCookingPreviousSmokeTest PASS480 original801 boundaries and Process ownership.");
        }

        private static void CheckProcessOwners()
        {
            const uint previousRecipe = 0x0400021c;
            var game = new ScenarioGameState();
            game.WriteU8Flag(previousRecipe, 3);
            var bank = new ScenarioGameState();
            bank.WriteU8Flag(previousRecipe, 42);

            void Check(uint[] args, uint result, string label, bool process, bool? owner, bool replaceProcess = false)
            {
                CheckVm(game, args, 1, result, label, runtime =>
                {
                    runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                    LovePlusSharedFlagCommands.Bind(runtime, new LovePlusSharedFlagCommands.Inputs
                    {
                        ProcessPresent = process, U8OwnerPresent = owner, U8State = bank, Replay = 1
                    });
                    if (replaceProcess) runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                });
                Require(game.ReadU8Flag(previousRecipe) == 3 && bank.ReadU8Flag(previousRecipe) == 42,
                    "The previous-cooking query must leave both banks intact.");
            }

            Check(new[] { 42u, 3u }, 1, "read the Process U8 bank and the last pushed argument", true, true);
            Check(new[] { 298u }, 2, "compare the entire argument instead of narrowing it", true, true);
            Check(new[] { 3u }, 0, "a present Process with no U8 bank", true, false);
            Check(Array.Empty<uint>(), 0, "zero arguments before accessing a missing Process", false, false);
            Check(new[] { 42u }, uint.MaxValue, "reject an invalid Process invocation", false, false);
            Check(new[] { 42u }, uint.MaxValue, "reject an unobserved U8 bank", true, null);
            Check(new[] { 42u }, uint.MaxValue, "reject a stale U8 bank binding", true, true, true);
        }

        private static void CheckVm(ScenarioGameState state, uint[] topFirst, byte replay, uint expected, string row,
            Action<ScenarioRuntime> configure = null)
        {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var session = new LovePlusLoverFoodSession(new DateTime(2026, 10, 16), 9785, () => 302, scriptReplay: replay);
                session.BindCookingOwners(() => 1, null);
                LovePlusLoverFoodSession.Attach(runtime, session);
                configure?.Invoke(runtime);
                var args = topFirst.Reverse().ToArray();
                var operation = new ScenarioOperation
                {
                    op = "call_native", function_id = 801, argument_count = args.Length,
                    source_offsets = new[] { 0, 1 },
                    arguments = args.Select((value, index) => new ScenarioArgument
                    { push_index = index, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
                };
                var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
                var status = runtime.Start(new ScenarioObjectIr
                {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock
                    {
                        label = "main", operations = new[] { operation },
                        state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                        terminator = new ScenarioTerminator { op = "return", value = result }
                    } }
                });
                Require(expected == uint.MaxValue ? status == ScenarioRuntimeStatus.Faulted : status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == expected,
                    "Original dispatcher/owner/arity differs: " + row + " status=" + status + " actual=" + runtime.ReturnValue + " " + runtime.Error);
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
