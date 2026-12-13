using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendQuestStartChainSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "..",
                "docs/learning/friend-quest-start-chain-audit-v1.json")));
            var count = 0;
            foreach (var row in proof["unity_cases"])
            {
                var quest = (uint)row["quest"];
                var day = (int)row["original_day"];
                var state = new ScenarioGameState();
                // Controlled component state matching the original record fixture;
                // these are save-storage keys, not rules or natural play inputs.
                state.WriteNativeValue(0xa5f20000u + quest, (uint)row["bits"]);
                state.WriteNativeValue(0xa5f26000u + quest, 1);
                state.WriteNativeValue(LovePlusFriendQuestState.ActionCountKey(quest), 9);
                state.WriteNativeValue(0xa5f22000u + quest, 17);
                state.WriteNativeValue(0xa5f23000u + quest, 1);
                state.WriteU8Flag(0x0200000c, 91);
                state.WriteU8Flag(0x03000014, 173);
                LovePlusFriendQuestState.StageArrangementDay(state, (int)quest, day);
                ExecuteStart(state, quest);
                Verify(state, row);

                // Rehydrate the actual serialized state, then submit the same
                // native command on a later day. Original active guard must keep
                // its old deadline, count and unrelated byte counters intact.
                var saved = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var restored = new ScenarioGameState();
                restored.RestoreSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(saved));
                LovePlusFriendQuestState.StageArrangementDay(restored, (int)quest, day + 1);
                ExecuteStart(restored, quest);
                Verify(restored, row);
                count++;
            }
            if (count != 1440) throw new InvalidOperationException("Incomplete ARM Friend quest-start cases: " + count);
            Debug.Log("LOVEPLUS_FRIEND_QUEST_START_CHAIN_OK cases=" + count + " restored=" + count);
        }

        private static void Verify(ScenarioGameState state, JToken row)
        {
            var quest = (uint)row["quest"];
            if (state.ReadNativeValue(0xa5f20000u + quest) != (uint)row["native_bits"] ||
                LovePlusFriendQuestState.ReadActionCount(state, (int)quest) != (int)row["native_count"] ||
                state.ReadNativeValue(0xa5f22000u + quest) != (uint)row["native_deadline"] % 20000u ||
                state.ReadNativeValue(0xa5f23000u + quest) != 1 ||
                state.ReadU8Flag(0x0200000c) != 91 || state.ReadU8Flag(0x03000014) != 173)
            {
                throw new InvalidOperationException("Quest-start ARM mismatch: " + row.ToString(Formatting.None));
            }
        }

        private static void ExecuteStart(ScenarioGameState state, uint quest)
        {
            var zero = new ScenarioExpression { kind = "constant", value = new JValue(0L) };
            var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
            var status = runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main",
                    operations = new[] { new ScenarioOperation
                    {
                        op = "call_native", function_id = 576, argument_count = 1,
                        source_offsets = new[] { 4 },
                        arguments = new[] { new ScenarioArgument
                        {
                            push_index = 0,
                            value = new ScenarioExpression { kind = "constant", value = new JValue((long)quest) }
                        } }
                    } },
                    state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "end_stream" }
                } }
            });
            if (status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Quest-start VM failed: " + runtime.Error);
        }
    }
}
