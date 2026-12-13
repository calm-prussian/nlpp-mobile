using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverDateEventPersonalitySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_date_event_personality_native.json"));
            foreach (var row in doc["rows"])
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverDateArchiveCapture.ConfigureEventPersonalityQuery(commands, (bool)row["present"],
                    (byte)row["event"], (uint)row["stored"]);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                var args = new[] { (uint)row["girl"], (uint)row["requested"], 0u }.Take((int)row["arity"]).Reverse().ToArray();
                var operation = new ScenarioOperation
                {
                    op = "call_native", function_id = 993, argument_count = args.Length,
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
            Debug.Log("LoverDateEventPersonalitySmokeTest passed:2880 original993 cached-event/personality/index/arity strict VM cases.");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
