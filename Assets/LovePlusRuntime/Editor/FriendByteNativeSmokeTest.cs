using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendByteNativeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "..", "build/friend-byte-native-cases.json")));
            var differences = 0;
            var count = 0;
            string first = null;
            foreach (var row in proof["cases"])
            {
                var state = new ScenarioGameState();
                state.WriteU8Flag((uint)row["flag"], (uint)row["initial"]);
                var zero = new ScenarioExpression { kind = "constant", value = 0 };
                var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 4 };
                var obj = new ScenarioObjectIr
                {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock
                    {
                        label = "main",
                        operations = new[]
                        {
                            Call((int)row["function"], row["unity_arguments"].Values<uint>().ToArray(), 0),
                            Call(79, new[] { (uint)row["flag"] }, 4)
                        },
                        state_out = new ScenarioBlockState { accumulator = result, condition_flag = zero },
                        terminator = new ScenarioTerminator { op = "return", value = result }
                    } }
                };
                var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
                var status = runtime.Start(obj);
                if (status != ScenarioRuntimeStatus.Completed || runtime.ReturnValue != (uint)row["expected"])
                {
                    differences++;
                    if (first == null) first = row.ToString(Newtonsoft.Json.Formatting.None) +
                        " actual=" + runtime.ReturnValue + " status=" + status + " error=" + runtime.Error;
                }
                count++;
            }
            if (count == 0 || differences != 0)
                throw new InvalidOperationException("Byte native ARM differences=" + differences +
                    " cases=" + count + " first=" + first);
            Debug.Log("LOVEPLUS_FRIEND_BYTE_NATIVE_OK cases=" + count);
        }

        private static ScenarioOperation Call(int function, uint[] values, int offset)
        {
            return new ScenarioOperation
            {
                op = "call_native", function_id = function, argument_count = values.Length,
                source_offsets = new[] { offset, offset + 1 },
                arguments = values.Select((value, index) => new ScenarioArgument
                {
                    push_index = index, value = new ScenarioExpression { kind = "constant", value = value }
                }).ToArray()
            };
        }
    }
}
