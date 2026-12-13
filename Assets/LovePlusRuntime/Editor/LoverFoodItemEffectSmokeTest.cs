using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodItemEffectSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_item_effect_native.json"));
            var flags = doc["flags"].Values<uint>().ToArray();
            foreach (var row in doc["rows"])
            {
                var state = new ScenarioGameState();
                foreach (var flag in flags) state.WriteU8Flag(flag, (uint)row["initial"]);
                CheckVm(state, 886, new[] { (uint)row["item"], 0u }.Take((int)row["arity"]).ToArray(), (byte)row["replay"], (uint)row["result"], row);
                Require(flags.Select(state.ReadU8Flag).SequenceEqual(row["values"].Values<uint>()), "Original food item effect " + row);
            }
            Debug.Log("LoverFoodItemEffectSmokeTest PASS972 original item/replay/arity/skill/bonus cases.");
        }
        private static void CheckVm(ScenarioGameState state, uint native, uint[] topFirst, byte replay, uint expected, JToken row, uint girl = 1, int month = 10)
        {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodSession.Register(commands);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var session = new LovePlusLoverFoodSession(new DateTime(2026, month, 16), 9785, () => 302, scriptReplay: replay);
                session.BindCookingOwners(() => girl, null);
                LovePlusLoverFoodSession.Attach(runtime, session);
                var args = topFirst.Reverse().ToArray();
                var operation = new ScenarioOperation
                {
                    op = "call_native", function_id = native, argument_count = args.Length,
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
