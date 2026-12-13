using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodTextSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_text_native.json"));
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes"));
            var count = 0;
            foreach (var row in doc["rows"])
            {
                if (!(bool)row["present"] || unchecked((ushort)(uint)row["food"]) > 630) continue;
                var labels = new List<int>();
                var resolver = new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
                using (var scope = new LovePlusLoverDateTextScope(resolver, text))
                {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodTextCommands.Configure(commands, (slot, value) => { labels.Add(slot); if (slot == 24 || slot == 25 || slot == 34) scope.SetNativeSlot(slot, value); }, text);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                var native = (uint)row["native"];
                var args = new[] { (uint)row["slot"], (uint)row["food"], 0u }.Take((int)row["arity"]).Reverse().ToArray();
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
                Require(status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == (uint)row["result"],
                    "Original dispatcher/owner/arity differs: " + row + " " + runtime.Error);
                Require(labels.SequenceEqual(row["labels"].Select(v => (int)v[0])), "Original762 slot writes differ.");
                foreach (var label in row["labels"])
                {
                    if ((int)label[0] != 24 && (int)label[0] != 25 && (int)label[0] != 34) continue;
                    var token = text.Resolve(0x200, (int)label[0]);
                    Require(resolver.Resolve(token, false).Text == text.Resolve(native == 762 ? (ushort)0x6300 : (ushort)0x6301, unchecked((ushort)(uint)row["food"])), "Actual food token was not resolved.");
                }
                count++;
                }
            }
            Debug.Log("LoverFoodTextSmokeTest passed:" + count + " strict762/763 VM/actualTRB/dynamic text cases.");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
