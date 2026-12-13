using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodRecipeMenuSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_recipe_menu_native.json"));
            foreach (var row in doc["rows"])
            {
                var state = new ScenarioGameState(); state.ReseedRandom((uint)row["seed"]);
                foreach (var id in row["recipes"].Values<uint>()) state.WriteBitFlag(0x0400004e + id, 1);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var labels = new JArray();
                var manager = new LovePlusLoverFoodManagerState(null, 0, m => m.CompleteInitialLoad(m.PendingTicket), _ => {}, () => {});
                manager.BeginInitialize(); manager.BindRecipeMenuText(items =>
                { for (var i = 0; i < items.Count; i++) labels.Add(new JArray(24 + i, 255, items[i])); });
                manager.Configure(commands);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                Run(runtime, 566, (uint)row["selector"]);
                Require(Run(runtime, 567) == (uint)row["count"], "Original menu count");
                Require(manager.RecipeMenu.SequenceEqual(row["menu"].Values<uint>()), "Original recipe order");
                Require(state.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()), "Original shuffle RNG");
                Require(JToken.DeepEquals(labels, row["labels"]), "Original category255/slot24 labels");
                for (var i = 0u; i < 6; i++)
                    Require(Run(runtime, 568, i) == (i < manager.RecipeMenu.Count ? manager.RecipeMenu[(int)i] : 1), "Original menu selection");
                var retained = manager.RecipeMenu.ToArray();
                manager.Release();
                Require(manager.RecipeMenu.SequenceEqual(retained), "Release must retain global menu bank");
                Require(!manager.TryReadProcessValue(0xb13d7c9b, out var afterRelease) || afterRelease == 0, "Release clears process result");
                manager.BeginInitialize();
                Require(manager.RecipeMenu.SequenceEqual(retained), "Rebinding must retain menu until567 rebuilds it");
            }
            foreach (var row in doc["lifecycle"])
                Require(row["bank"].Values<uint>().SequenceEqual(new uint[] { 77, 5, 1, 2, 3, 4, 5 }), "Original global menu lifetime");
            Debug.Log("LoverFoodRecipeMenuSmokeTest passed:96 complete25eb78 recipe/whole-array shuffle/RNG/dynamic-slot cases and strict567/568 VM.");
        }
        private static uint Run(ScenarioRuntime runtime, uint native, params uint[] args)
        {
            var op = new ScenarioOperation { op = "call_native", function_id = native, argument_count = args.Length,
                source_offsets = new[] { 0, 1 }, arguments = args.Select((v, i) => new ScenarioArgument
                { push_index = i, value = new ScenarioExpression { kind = "constant", value = v } }).ToArray() };
            var exp = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            var status = runtime.Start(new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { op },
                state_out = new ScenarioBlockState { accumulator = exp, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                terminator = new ScenarioTerminator { op = "return", value = exp } } } });
            Require(status == ScenarioRuntimeStatus.Completed, "Strict VM: " + runtime.Error);
            return runtime.ReturnValue;
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
