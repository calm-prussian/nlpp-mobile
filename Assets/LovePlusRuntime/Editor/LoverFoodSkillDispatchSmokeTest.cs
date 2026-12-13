using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodSkillDispatchSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_skill_dispatch_native.json"));
            foreach (var row in doc["rows"])
            {
                var state = new ScenarioGameState();
                for (var i = 0; i < 5; i++) state.WriteU8Flag(0x04000137u + (uint)i, (uint)row["initial"]);
                CheckVm(state, (uint)row["native"], (uint)row["selector"], unchecked((uint)(int)row["increment"]),
                    (int)row["arity"], (byte)row["replay"], (uint)row["result"], row);
                Require(Enumerable.Range(0, 5).Select(i => state.ReadU8Flag(0x04000137u + (uint)i)).SequenceEqual(row["skills"].Values<uint>()),
                    "Original skill writes differ: " + row);
            }
            foreach (var row in doc["records"])
            {
                var state = new ScenarioGameState();
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                CheckVm(state, 879, 1, 2, (int)row["arity"], (byte)row["replay"], (uint)row["result"], row);
                Require((before != JsonConvert.SerializeObject(state.CaptureSnapshot())) == ((int)row["calls"] != 0),
                    "Original meal recording replay/arity gate differs: " + row);
            }
            Debug.Log("LoverFoodSkillDispatchSmokeTest passed:4752 originalskill dispatch/replay and12 original879 recording boundaries.");
        }
        private static void CheckVm(ScenarioGameState state, uint native, uint first, uint second,
            int arity, byte replay, uint expected, JToken row)
        {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodSession.Register(commands);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                LovePlusLoverFoodSession.Attach(runtime, new LovePlusLoverFoodSession(new DateTime(2026, 10, 16), 9785, () => 302,
                    scriptReplay: replay));
                var args = new[] { first, second, 0u }.Take(arity).Reverse().ToArray();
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
                Require(status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == expected,
                    "Original dispatcher/owner/arity differs: " + row + " " + runtime.Error);
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
