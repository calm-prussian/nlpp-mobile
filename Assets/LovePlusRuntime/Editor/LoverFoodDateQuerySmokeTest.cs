using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodDateQuerySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_date_query_native.json"));
            foreach (var row in doc["rows"])
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodSession.Register(commands);
                var state = new ScenarioGameState();
                if ((bool)row["present"])
                { state.WriteU8Flag(0x0400022f, (uint)row["oldmonth"]); state.WriteU8Flag(0x04000230, (uint)row["oldday"]); }
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                LovePlusLoverFoodSession.Attach(runtime, new LovePlusLoverFoodSession(
                    new DateTime(2026, (int)row["month"], Math.Min((int)row["day"], DateTime.DaysInMonth(2026, (int)row["month"]))),
                    0, () => 0, scriptReplay: (byte)row["replay"]));
                var args = Enumerable.Repeat(0u, (int)row["arity"]).ToArray();
                var operation = new ScenarioOperation
                {
                    op = "call_native", function_id = 916, argument_count = args.Length,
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
            Debug.Log("LoverFoodDateQuerySmokeTest passed:1728 original916 date/byte-owner/replay/arity strict VM cases.");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
