using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodRecipeQuerySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_recipe_query_native.json"));
            for (var index = 0u; index < doc["metadata"].Count(); index++)
                Require(LovePlusLoverFoodRecord.RecipeQuery(new ScenarioGameState(), 915, 1, index, 0) == (uint)doc["metadata"][(int)index], "Original food metadata byte");
            foreach (var row in doc["rows"].Concat(doc["choices"]))
            {
                var state = new ScenarioGameState();
                var native = row["native"] == null ? 919u : (uint)row["native"];
                if (native == 919)
                {
                    state.ReseedRandom((uint)row["seed"]);
                    foreach (var id in row["recipes"].Values<uint>()) state.WriteBitFlag(0x0400004e + id, 1);
                }
                else
                {
                    var flag = unchecked(0x0400020a + (uint)row["arg"]);
                    state.WriteU8Flag(flag, (uint)row["value"]);
                }
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodRecord.ConfigureRecipeQueries(commands);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var first = native == 919 ? (uint)row["genre"] : (uint)row["arg"];
                var second = native == 919 ? (uint)row["normal"] : 0;
                var args = new[] { first, second, 0u }.Take((int)row["arity"]).Reverse().ToArray();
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
                Require(status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == (uint)row["result"],
                    "Original dispatcher/owner/arity differs: " + row + " " + runtime.Error);
                if (native == 919) Require(state.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()), "Original recipe RNG differs: " + row);
            }
            Debug.Log("LoverFoodRecipeQuerySmokeTest passed:1160 original915/917/919 dispatcher/flags/recipes/RNG strict VM cases.");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
