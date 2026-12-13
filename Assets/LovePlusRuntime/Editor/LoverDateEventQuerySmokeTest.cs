using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverDateEventQuerySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_date_event_query_native.json"));
            foreach (var row in doc["rows"])
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var manager = new LovePlusLoverFoodManagerState(null, 0, _ => {}, _ => {}, () => {});
                if ((int)row["native"] == 566) manager.Configure(commands);
                else LovePlusLoverDateArchiveCapture.ConfigureSnapshotQueries(commands, (bool)row["present"],
                    (byte)row["stored"], Enumerable.Repeat((byte)row["stored"], 10).ToArray());
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                var args = Enumerable.Repeat((uint)row["arg"], (int)row["arity"]).ToArray();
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
                if ((int)row["native"] == 566) Require(manager.MenuSelector == (uint)row["menu"], "Original menu selection field differs.");
            }
            Debug.Log("LoverDateEventQuerySmokeTest passed:984 original992/994 snapshot queries and566 manager write cases.");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
