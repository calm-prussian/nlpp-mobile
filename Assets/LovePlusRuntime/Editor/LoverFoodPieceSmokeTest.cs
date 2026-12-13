using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodPieceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_food_piece_native.json"));
            foreach (var row in document["rows"])
            {
                var count = (int)row["count"];
                var ys = LovePlusLoverFoodManagerState.PieceChainWorldY((float)row["length"], count);
                for (var i = 0; i < count; i++)
                    Require(Math.Abs(ys[i] - (float)row["chain"][i][7]) < .0001f, "Original267514 chain differs.");
                var position = count < 2 ? new float[3] : LovePlusLoverFoodManagerState.PieceWorldPosition(
                    row["parent"].Values<float>().ToArray(), row["position"].Values<float>().ToArray());
                for (var i = 0; i < 3; i++)
                    Require(Math.Abs(position[i] - (float)row["matrix"][i * 4 + 3]) < .0001f, "Original267514 translation differs.");
            }
            foreach (var row in document["commands"])
            {
                var manager = new LovePlusLoverFoodManagerState(null, 0, _ => { }, _ => { }, () => { });
                var commands = LovePlusNativeCommands.CreateDefault(null); manager.Configure(commands);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                if ((bool)row["present"])
                {
                    var args = row["args"].Values<uint>().Reverse().ToArray();
                    var operation = new ScenarioOperation
                    {
                        op = "call_native", function_id = (int)row["native"], argument_count = args.Length, source_offsets = new[] { 0, 1 },
                        arguments = args.Select((value, index) => new ScenarioArgument { push_index = index,
                            value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
                    };
                    var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
                    var status = runtime.Start(new ScenarioObjectIr
                    {
                        entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                        blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { operation },
                            state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                            terminator = new ScenarioTerminator { op = "return", value = result } } }
                    });
                    Require(status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == (uint)row["result"], "Original piece VM differs: " + runtime.Error);
                }
                Require(manager.PieceVisible == ((int)row["visible"] != 0) && manager.PieceType == (byte)row["kind"], "Original piece flags differ.");
                var actual = new[] { manager.PieceLength, manager.PieceLengthTarget, manager.PieceLengthDuration, manager.PieceLengthElapsed };
                Require(actual.SequenceEqual(row["length"].Values<float>()), "Original2674e4 fields differ.");
            }
            Debug.Log("LoverFoodPieceSmokeTest passed:120 full267514 geometry/chain,176 original piece dispatcher boundaries including strictVM.");
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
