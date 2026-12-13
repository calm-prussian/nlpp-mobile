using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodSavedTransformSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_transform_stack_native.json"));
            foreach (var row in doc["rows"])
            {
                var changed = (int)row["arity"] == 1 && (int)row["presence"] == 3 && (uint)row["selector"] == 0;
                var save = (int)row["native"] == 742;
                Require((uint)row["result"] == (uint)row["arity"], "742/743 arity");
                Require(JToken.DeepEquals(row["current"], doc[changed && !save ? "saved" : "current"]), "Original live TRS copy");
                Require(JToken.DeepEquals(row["saved"], doc[changed && save ? "current" : "saved"]), "Original saved TRS copy");
                if (changed && !save && (bool)row["model"])
                    Require(JToken.DeepEquals(row["model_trs"], doc["saved"]), "Original model TRS copy");
                else Require(row["model_trs"].All(value => (uint)value == 0xaaaaaaaa), "Untouched model TRS");
            }
            var owner = new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(), 0,
                value => value.CompleteInitialLoad(value.PendingTicket), value => value.CompleteFoodsetPresentation(value.PendingTicket), () => { });
            var commands = LovePlusNativeCommands.CreateDefault(null); owner.Configure(commands);
            owner.BeginInitialize(); owner.BeginFoodset(1);
            var dish = owner.Dishes.First(value => value.IsVisible);
            var positions = dish.Position.ToArray(); var rotations = dish.Rotation.ToArray(); var scales = dish.Scale.ToArray();
            var savedRun = Run(commands, Call(742, 0, 0));
            Require(savedRun.Status == ScenarioRuntimeStatus.Completed && savedRun.ReturnValue == 1, "Actual742 VM");
            owner.SetDishTransform(0, false, 12, 34, 56); owner.SetDishTransform(0, true, 90, 180, 270);
            var restored = Run(commands, Call(743, 0, 0));
            Require(restored.Status == ScenarioRuntimeStatus.Completed && restored.ReturnValue == 1 && dish.Position.SequenceEqual(positions) &&
                dish.Rotation.SequenceEqual(rotations) && dish.Scale.SequenceEqual(scales), "Actual743 full TRS restore");
            owner.SetDishTransform(0, false, 5, 6, 7); Run(commands, Call(742, 0, 0));
            owner.SetDishTransform(0, false, 8, 9, 10); Run(commands, Call(742, 0, 0));
            owner.SetDishTransform(0, false, 0, 0, 0); Run(commands, Call(743, 0, 0));
            Require(dish.Position.SequenceEqual(new float[] { 8, 9, 10 }), "Save must overwrite the one slot");
            Run(commands, Call(743, 0, 0)); Require(dish.Position.SequenceEqual(new float[] { 8, 9, 10 }), "Restore must not consume saved TRS");
            owner.BeginFoodset(1); dish = owner.Dishes.First(value => value.IsVisible); Run(commands, Call(743, 0, 0));
            Require(dish.Position.All(v => v == 0) && dish.Rotation.All(v => v == 0) && dish.Scale.All(v => v == 1), "New saved owner must be identity");
            Debug.Log("LoverFoodSavedTransformSmokeTest PASS144 original TRS/model copies and real742/743 VM single-slot lifecycle.");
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
