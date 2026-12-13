using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodParentSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_parent_native.json"));
            foreach (var row in doc["rows"])
            {
                var changed = (int)row["arity"] == 2 && (int)row["presence"] == 3 && (uint)row["selector"] == 0;
                var negative = unchecked((int)(uint)row["bone"]) < 0;
                Require((uint)row["result"] == (uint)row["arity"], "753 arity");
                Require((uint)row["stored"] == (changed ? (uint)row["bone"] : 17u), "Original signed bone field");
                Require((uint)row["mode"][0] == (changed && negative && (bool)row["model"] ? 0x6ad3a8u : 0xaaaaaaaau), "Original detach mode");
            }
            foreach (var row in doc["matrices"])
            {
                for (var i = 0; i < 12; i++) Require((float)row["source"][i] == (float)row["model"][i], "Original affine matrix copy");
                Require((float)row["model"][12] == 0 && (float)row["model"][13] == 0 && (float)row["model"][14] == 0 && (float)row["model"][15] == 1, "Original affine homogeneous row");
                Require((uint)row["mode"][0] == 0x6ad3a4, "Original live copied matrix mode");
            }
            var owner = new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(), 0,
                value => value.CompleteInitialLoad(value.PendingTicket), value => value.CompleteFoodsetPresentation(value.PendingTicket), () => { });
            var commands = LovePlusNativeCommands.CreateDefault(null); owner.Configure(commands);
            owner.BeginInitialize(); owner.BeginFoodset(1);
            var dish = owner.Dishes.First(value => value.IsVisible); var before = dish.Position.ToArray();
            Require(dish.ParentBone == -1, "Original2659b4 parent constructor");
            var attach = Run(commands, Call(753, 0, 31, 0), Call(742, 2, 0));
            Require(attach.Status == ScenarioRuntimeStatus.Completed && dish.ParentBone == 31, "Actual t970 parent31");
            owner.SetDishTransform(0, false, 0, 0, 0);
            var detach = Run(commands, Call(753, 0, uint.MaxValue, 0), Call(743, 2, 0));
            Require(detach.Status == ScenarioRuntimeStatus.Completed && dish.ParentBone == -1 && dish.Position.SequenceEqual(before), "Actual detach/restore order");
            Run(commands, Call(753, 0, 43, 0)); Require(dish.ParentBone == 43, "Actual alternate bone43");
            Run(commands, Call(753, 0, 0x80000000, 0)); Require(dish.ParentBone == int.MinValue, "Parent retains signed full width");
            Run(commands, Call(753, 0, 31)); Require(dish.ParentBone == int.MinValue, "Wrong arity no change");
            owner.BeginFoodset(1); Require(owner.Dishes.All(v => v.ParentBone == -1), "Replacement resets parent owner");
            Debug.Log("LoverFoodParentSmokeTest PASS576 actual signed parent dispatch +5 affine copies +t970 parent/save/detach/restore VM.");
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
