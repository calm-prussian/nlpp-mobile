using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodVisibilitySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_visibility_native.json"));
            Require((int)doc["constructor_visible"] == 1, "Original part visibility constructor");
            foreach (var row in doc["rows"])
            {
                Require((uint)row["result"] == (uint)row["arity"], "741 arity result");
                var changed = (int)row["arity"] == 2 && (int)row["presence"] == 3 && (uint)row["selector"] == 0;
                var visible = !changed || (uint)row["visible"] != 0;
                foreach (var flag in row["flags"]) Require((int)flag == (visible ? 1 : 0), "Original per-part flag");
                foreach (var flag in row["model_flags"])
                    Require((uint)flag == ((bool)row["model"] && !visible ? 0xa4u : 0xa6u), "Original model bit2");
            }
            var owner = new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(), 0,
                value => value.CompleteInitialLoad(value.PendingTicket), value => value.CompleteFoodsetPresentation(value.PendingTicket), () => { });
            var commands = LovePlusNativeCommands.CreateDefault(null); owner.Configure(commands); owner.ConfigureFoodPartVisibility(commands);
            owner.BeginInitialize(); owner.BeginFoodset(1);
            var dish = owner.Dishes.First(value => value.IsVisible);
            var notifications = 0; owner.FoodPartVisibilityChanged += () => notifications++;
            Require(owner.AreFoodPartsVisible(dish), "Real constructor must show food");
            var hide = Run(commands, Call(741, 0, 0, 0));
            Require(hide.Status == ScenarioRuntimeStatus.Completed && hide.ReturnValue == 2 && !owner.AreFoodPartsVisible(dish), "t970 real741 hide");
            var show = Run(commands, Call(741, 0, 1, 0));
            Require(show.Status == ScenarioRuntimeStatus.Completed && show.ReturnValue == 2 && owner.AreFoodPartsVisible(dish), "t970 real741 show/order");
            Run(commands, Call(741, 0, 0, uint.MaxValue));
            Require(notifications == 2, "Invalid selector must not notify");
            Run(commands, Call(741, 0, 0));
            Require(notifications == 2, "Invalid arity must not notify");
            Run(commands, Call(741, 0, 0, 0)); owner.BeginFoodset(1);
            Require(owner.AreFoodPartsVisible(owner.Dishes.First(value => value.IsVisible)), "Replacement food must use original constructor visibility");
            Debug.Log("LoverFoodVisibilitySmokeTest PASS640 original visibility dispatch/owner/arity/model cases and t970 VM hide/show lifecycle.");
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
