using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodElementSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_element_native.json"));
            for (var food = 0; food < doc["sets"].Count(); food++)
            {
                for (var index = 0; index < 8; index++)
                    Require(LovePlusLoverFoodElementQueries.Query(611, 2, (uint)food, (uint)index, true) ==
                        (uint)doc["sets"][food][index], "Original foodset element differs.");
                Require(LovePlusLoverFoodElementQueries.Query(1179, 1, (uint)food, 0, false) ==
                    (uint)doc["portions"][food], "Original food portion differs.");
            }
            var natives = new[] { 612, 613, 614, 740 };
            for (var element = 0; element < doc["elements"].Count(); element++)
                for (var column = 0; column < natives.Length; column++)
                    Require(LovePlusLoverFoodElementQueries.Query(natives[column], 1, (uint)element, 0, true) ==
                        (uint)doc["elements"][element][column], "Original element field differs.");
            for (var food = 0; food < doc["memberships"].Count(); food++)
                for (var menu = 0; menu < doc["memberships"][food].Count(); menu++)
                    Require(LovePlusLoverFoodChoice.BelongsToMenu((uint)food, (uint)menu) ==
                        ((uint)doc["memberships"][food][menu] != 0), "Original2636d0 membership differs.");
            for (var element = 0; element < doc["preferences"].Count(); element++)
                for (var girl = 0; girl < 3; girl++)
                    Require(LovePlusLoverFoodElementQueries.Query(1083, 2, (uint)girl, (uint)element, false) ==
                        (uint)doc["preferences"][element][girl], "Original263610 preference differs.");
            for (var food = 0; food < doc["recipes"].Count(); food++)
                Require(LovePlusLoverFoodElementQueries.Query(1084, 1, (uint)food, 0, false) ==
                    (uint)doc["recipes"][food], "Original262ab8 recipe differs.");
            foreach (var row in doc["rows"])
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodElementQueries.Configure(commands, () => (int)row["presence"] == 3);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                var args = new[] { (uint)row["food"], row["second"] == null ? 0u : (uint)row["second"], 0u }.Take((int)row["arity"]).Reverse().ToArray();
                var operation = new ScenarioOperation
                {
                    op = "call_native", function_id = (int)row["native"], argument_count = args.Length,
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
            }
            Debug.Log("LoverFoodElementSmokeTest passed: 704 foodsets/eight slots/portions,304 element rows,21824 original memberships,2688 original dispatcher/owner/arity strict VM cases.");
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
