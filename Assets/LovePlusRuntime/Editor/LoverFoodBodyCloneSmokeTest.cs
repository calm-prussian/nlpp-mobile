using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodBodyCloneSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_body_clone_native.json"));
            foreach (var row in doc["rows"])
            {
                var native = (int)row["native"];
                var valid = (int)row["arity"] == (native == 754 ? 3 : 1) && (int)row["presence"] == 3 && (uint)row["selector"] == 0;
                var clone = (bool)row["clone"];
                if (valid && native == 744 && (bool)row["body"]) clone = true;
                if (valid && native == 745) clone = false;
                Require((bool)row["clone_after"] == clone && (uint)row["result"] == (uint)row["arity"], "Original clone/arity");
                foreach (var item in row["events"])
                {
                    if ((string)item["kind"] == "create")
                    {
                        Require((uint)item["resources"][0] == 0x8610256 && (uint)item["resources"][1] == 0x861100b && (uint)item["resources"][2] == 0x861054e, "Clone immutable resource IDs");
                        Require((uint)item["parent"] == 0xc77000 && (int)item["visible"] == 1, "Clone original parent/default visibility");
                        Require(JToken.DeepEquals(item["trs"], doc["source_trs"]), "Clone captures current TRS through VFP69cadc");
                    }
                    if ((string)item["kind"] == "meta")
                        Require((uint)item["token"] == 1271 && (uint)item["visible"] == ((uint)item["owner"] == 0xc75000 ? (uint)row["visible"] : (uint)row["visible"] ^ 1u), "Body/clone inverse META visibility");
                }
            }
            var owner = new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(), 0,
                value => value.CompleteInitialLoad(value.PendingTicket), value => value.CompleteFoodsetPresentation(value.PendingTicket), () => { });
            var commands = LovePlusNativeCommands.CreateDefault(null); owner.Configure(commands);
            owner.BeginInitialize(); owner.BeginFoodset(405);
            var dish = owner.Dishes.First(value => value.IsVisible);
            Require(dish.Parts.Any(value => value.IsBody), "Original food405 container");
            var created = 0; var released = 0; var changes = 0;
            owner.BodyCloneCreated += value => { Require(ReferenceEquals(value, dish), "Clone identity"); created++; };
            owner.BodyCloneReleased += value => released++;
            owner.BodyMeshVisibilityChanged += (value, token, visible) => { Require(token == 1271 || token == 1272, "Original t970 body token"); changes++; };
            var runtime = Run(commands, Call(744, 0, 0), Call(754, 2, 0, 1271, 0), Call(754, 4, 1, 1272, 0));
            Require(runtime.Status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 3 && created == 1 && dish.HasBodyClone && changes == 2, "Actual t970 clone/masks VM");
            Run(commands, Call(744, 0, 0)); Require(created == 2 && released == 1, "Re-clone releases old owner");
            Run(commands, Call(745, 0, 0), Call(754, 2, 1, 1271, 0), Call(754, 4, 1, 1272, 0));
            Require(!dish.HasBodyClone && released == 2 && changes == 4, "Actual release/restore VM");
            owner.BeginFoodset(405); Require(owner.Dishes.All(value => !value.HasBodyClone), "New body starts without clone");
            Debug.Log("LoverFoodBodyCloneSmokeTest PASS768 original dispatch/clone/resource/META boundary cases and real t970 clone-mask-release VM.");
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
