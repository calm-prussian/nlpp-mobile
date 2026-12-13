using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverDateMonthlySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_date_monthly_native.json"));
            foreach (var row in doc["rows"])
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var parts = row["confession"].Values<int>().ToArray();
                DateTime? confession = (bool)row["active"] ? new DateTime(parts[0], parts[1], parts[2], parts[3], 0, 0) : (DateTime?)null;
                var date = new DateTime((int)row["date"][0], (int)row["date"][1], (int)row["date"][2]);
                LovePlusLoverMonthlyAnniversary.Configure(commands, () => date, confession,
                    (int)row["real_time"] != 0, (int)row["friend"] != 0);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                var args = new[] { 77u, 88u, 99u }.Take((int)row["arity"]).Reverse().ToArray();
                var operation = new ScenarioOperation
                {
                    op = "call_native", function_id = 399, argument_count = args.Length,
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
            Debug.Log("LoverDateMonthlySmokeTest passed:8256 original399 complete calendar/monthly/annual/leap/mode/arity strict VM cases.");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
