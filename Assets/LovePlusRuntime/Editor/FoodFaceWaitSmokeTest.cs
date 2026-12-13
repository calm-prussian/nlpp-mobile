using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class FoodFaceWaitSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/food_face_status_native.json"));
            foreach (var row in doc["rows"])
            {
                var accepted = (bool)row["present"] && (bool)row["active"] && (bool)row["displays"] && (int)row["status"] == 2;
                Require(row["notifications"].Count() == (accepted ? 1 : 0), "Original face status2 gate");
            }
            Require((string)doc["fresh_after_6_seconds"]["state"] == "0000000000000000" && !doc["fresh_after_6_seconds"]["notifications"].Any(), "Fresh original owner must not invent a gesture");
            ulong clock = 0;
            using (var input = new LovePlusFoodInputSession(() => clock))
            {
                input.Execute(533, Array.Empty<uint>());
                var commands = LovePlusNativeCommands.CreateDefault(null); input.Configure(commands);
                //Exact t970 object72 sequence. No artificial native1 or face-success click.
                var runtime = Run(commands, Call(556, 0), Call(542, 2, 5000), Call(555, 4, 5000), Call(543, 6), Call(544, 8));
                Require(runtime.Status == ScenarioRuntimeStatus.Suspended && input.Input.Face, "Actual face wait begins");
                clock = 4999999999;
                Require(!input.Advance(false, false) && input.PendingTicket != null, "Original5s deadline cannot finish early");
                clock = 5000000000;
                Require(input.Advance(false, false), "Original timeout must finish without invented gesture");
                runtime.Resume(runtime.PendingTicket, input.ResumeValue);
                Require(runtime.Status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 0 && !input.Input.Face && !input.WaitActive, "Actual543/544 timeout recovery");
            }
            Debug.Log("FoodFaceWaitSmokeTest PASS40 original face gates, fresh301-frame no-result, actual t970542/555/543/544 five-second timeout VM.");
        }
        private static ScenarioRuntime Run(NativeCommandRegistry commands, params ScenarioOperation[] operations)
        {
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = operations.Last().source_offsets[0] };
            runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } }
            });
            return runtime;
        }
        private static ScenarioOperation Call(uint id, int offset, params uint[] args) => new ScenarioOperation
        {
            op = "call_native", function_id = id, argument_count = args.Length, source_offsets = new[] { offset, offset + 1 },
            arguments = args.Select((v, i) => new ScenarioArgument { push_index = i,
                value = new ScenarioExpression { kind = "constant", value = v } }).ToArray()
        };
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
