using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverAccessoryConversationSmokeTest
    {
        public static void RunFromCommandLine()
            => Debug.Log("LOVEPLUS_ACCESSORY_CONVERSATION_OK: " + Verify(Directory.GetCurrentDirectory()));

        public static int Verify(string root)
        {
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,
                "unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_accessory_conversation_native.json")));
            var menu = new LovePlusLoverAccessoryConversation();
            var count = 0;
            foreach (var row in document["rows"])
            {
                var visible = new LovePlusCoordinateAppearance { GeneratedItems = row["items"].ToObject<int[]>() };
                menu.Begin(visible);
                Require(menu.Categories.SequenceEqual(row["categories"].ToObject<int[]>()), "Original category order/dedup differs: " + row);
                foreach (var query in row["queries"])
                {
                    Require(menu.GetCategory((int)query[0]) == (int)query[1] && menu.GetSelector((int)query[0]) == (int)query[2],
                        "Original one-based accessory query differs: " + query);
                    count++;
                }
                menu.End();
                Require(menu.Categories.Count == 0 && menu.GetSelector(1) == -1, "Released accessory owner retained selections");
            }
            var fixture = document["rows"].First(row => row["categories"].Count() > 1);
            var appearance = new LovePlusCoordinateAppearance { GeneratedItems = fixture["items"].ToObject<int[]>() };
            var live = new LovePlusProgressionState();
            live.LoverMode.CompleteConfession(0, live.Relationship(0), live.Calendar.OriginalDate);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            menu.Configure(commands, live.LoverMode, _ => appearance, _ => { });
            Require(Execute(runtime, Call(933, 0)) == fixture["categories"].Count(), "Native933 lost its visible owner");
            Require(Execute(runtime, Call(937, 1, 1)) == 2, "Native937 must preserve argc.");
            Require(live.LoverMode.Appearance.accessory_requested_26e[0] == menu.GetSelector(1), "Native937 accepted preference missing");
            Execute(runtime, Call(937, 0, 2));
            Require(live.LoverMode.Appearance.accessory_banned_282[0] == menu.GetSelector(2), "Native937 rejected preference missing");
            Execute(runtime, Call(938));
            Require(Execute(runtime, Call(935, 1)) == 0, "Absent native935 owner must return0");
            menu.Configure(commands, live.LoverMode, _ => appearance, _ => { }, 1);
            Execute(runtime, Call(933, 0));
            var previous = live.LoverMode.Appearance.accessory_requested_26e[0];
            Execute(runtime, Call(937, 1, 2));
            Require(live.LoverMode.Appearance.accessory_requested_26e[0] == previous, "Replay changed a saved accessory preference");
            var shown = 0;
            menu.Configure(commands, live.LoverMode, _ => appearance, _ => shown++);
            var expected = menu.Categories.ToArray();
            Require(Execute(runtime, Call(933, uint.MaxValue)) == expected.Length && menu.Categories.SequenceEqual(expected),
                "Native933 without a matching Fashion must retain the existing list.");
            var choice = Call(934, 91);
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native",
                source_offset = choice.source_offsets[0] };
            var script = new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { choice },
                    state_out = new ScenarioBlockState { accumulator = result,
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            };
            Require(runtime.Start(script) == ScenarioRuntimeStatus.Suspended && shown == 1 &&
                runtime.RegisteredAsyncCommands.Contains(934u), "Native934 did not register before waiting for its menu.");
            var ticket = runtime.PendingTicket;
            Require(menu.CompleteMenu(ticket, 2) && runtime.Resume(ticket, 2) == ScenarioRuntimeStatus.Completed &&
                runtime.ReturnValue == 1 && runtime.CaptureDebugSnapshot().arguments.Single(a => a.slot == 0).value == 2 &&
                !menu.CompleteMenu(ticket, 1), "Native934 must publish only argument0 and retire the old ticket.");
            Require(Execute(runtime, Call(937, 1, 0)) == 2 &&
                live.LoverMode.Appearance.accessory_requested_26e[0] == -1, "Native937 normalized the script's zero choice.");
            var ready = false;
            menu.Configure(commands, live.LoverMode, _ => null, null,
                createRegisteredWait: () => { ready = runtime.RegisteredAsyncCommands.Contains(934u); return null; });
            Require(Execute(runtime, Call(934, 91)) == 1 && ready &&
                runtime.RegisteredAsyncCommands.Count == 0, "Native934 without a menu did not cross the registered slice.");
            return count + 5;
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
