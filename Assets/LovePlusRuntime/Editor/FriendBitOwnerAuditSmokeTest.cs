using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendBitOwnerAuditSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var evidence = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "..", "docs/learning/friend-bit-owner-audit-v1.json")));
            var flags = evidence["target_flags"].Values<uint>().ToArray();
            var count = 0;
            foreach (var row in evidence["handler_cases"])
            {
                var state = new ScenarioGameState();
                state.WriteBitFlag(flags[0], (uint)row["initial"]);
                var writes = new JArray();
                state.BitFlagWritten += (flag, value) => writes.Add(new JArray(flag, value));
                Execute(state, row["unity_arguments"].Values<uint>().ToArray());
                Require(JToken.DeepEquals(writes, row["writes"]) && state.ReadBitFlag(flags[0]) == (uint)row["expected"],
                    "setBitFlag differs from original native handler");
                count++;
            }
            foreach (var row in evidence["no_op_calls"])
            foreach (var initial in new[] { 0u, 1u })
            {
                var state = new ScenarioGameState();
                state.WriteBitFlag((uint)row["argument"], initial);
                var before = JsonUtility.ToJson(state.CaptureSnapshot());
                Execute(state, new[] { (uint)row["argument"] });
                Require(before == JsonUtility.ToJson(state.CaptureSnapshot()),
                    "one-argument original call must not change state: " + row["file"]);
                count++;
            }
            foreach (var row in evidence["save_roundtrips"])
            {
                var state = new ScenarioGameState();
                for (var index = 0; index < flags.Length; index++)
                    state.WriteBitFlag(flags[index], (uint)row["target_bits"][index]);
                var saved = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 1,
                    DateTimeOffset.UnixEpoch);
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(saved)));
                for (var index = 0; index < flags.Length; index++)
                    Require(restored.ScenarioState.ReadBitFlag(flags[index]) == (uint)row["target_bits"][index],
                        "save/load created or lost a reaction bit");
                count++;
            }
            Require(count == 50, "missing bit-owner projection cases");
            Debug.Log("LOVEPLUS_FRIEND_BIT_OWNER_AUDIT_OK cases=" + count);
        }

        private static void Execute(ScenarioGameState state, uint[] values)
        {
            var zero = new ScenarioExpression { kind = "constant", value = 0 };
            var obj = new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "main",
                        operations = new[]
                        {
                            new ScenarioOperation
                            {
                                op = "call_native", function_id = 76, argument_count = values.Length,
                                source_offsets = new[] { 0, 1 },
                                arguments = values.Select((value, index) => new ScenarioArgument
                                {
                                    push_index = index,
                                    value = new ScenarioExpression { kind = "constant", value = value }
                                }).ToArray()
                            }
                        },
                        state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                        terminator = new ScenarioTerminator { op = "return", value = zero }
                    }
                }
            };
            var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
            Require(runtime.Start(obj) == ScenarioRuntimeStatus.Completed, "native76 runtime fault: " + runtime.Error);
        }

        private static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException("Friend bit-owner audit: " + detail);
        }
    }
}
