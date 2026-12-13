using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodRemainingSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_remaining_native.json"));
            foreach (var row in doc["rows"])
            {
                Require((uint)row["result"] == (uint)row["arity"], "Original573 arity result");
                var publications = row["publications"].ToArray();
                if ((int)row["arity"] != 1 || (int)row["presence"] != 3)
                { Require(publications.Length == 0, "Original absent-owner publication"); continue; }
                var selector = (uint)row["selector"]; var count = (int)row["count"]; var consumed = (int)row["consumed"];
                uint actual;
                if (selector == uint.MaxValue) actual = LovePlusLoverFoodManagerState.EvaluateRemainingPieces(count, consumed, true);
                else if (count > 0 && selector == 0) actual = LovePlusLoverFoodManagerState.EvaluateRemainingPieces(count, consumed, false);
                else if (selector == (count > 0 ? 1u : 0u)) actual = LovePlusLoverFoodManagerState.EvaluateRemainingPieces(2, 1, false);
                else actual = 0;
                Require(publications.Length == 1 && (uint)publications[0][0] == LovePlusLoverFoodManagerState.RemainingPiecesHash && (uint)publications[0][1] == actual, "Original remaining pieces " + row);
            }
            var owner = new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(), 0,
                value => value.CompleteInitialLoad(value.PendingTicket), value => value.CompleteFoodsetPresentation(value.PendingTicket), () => { });
            var commands = LovePlusNativeCommands.CreateDefault(null); owner.Configure(commands);
            owner.BeginInitialize(); owner.BeginFoodset(1);
            var dish = owner.Dishes.First(value => value.IsVisible);
            var before = Run(commands, Call(573, 0, 0), Call(563, 2, LovePlusLoverFoodManagerState.RemainingPiecesHash));
            Require(before.Status == ScenarioRuntimeStatus.Completed && before.ReturnValue == dish.Nodes.Count, "Real573 ->563 sequence");
            var after = Run(commands, Call(572, 0, 1, 0), Call(573, 2, 0), Call(563, 4, LovePlusLoverFoodManagerState.RemainingPiecesHash));
            Require(after.Status == ScenarioRuntimeStatus.Completed && after.ReturnValue == Math.Max(0, dish.Nodes.Count - 1), "Actual consumption not visible to573");
            owner.TemporaryRequested += () => owner.CompleteTemporaryPresentation(owner.PendingTicket);
            owner.BeginTemporaryFood(true, 0, 0);
            var temporary = Run(commands, Call(573, 0, uint.MaxValue), Call(563, 2, LovePlusLoverFoodManagerState.RemainingPiecesHash));
            Require(temporary.Status == ScenarioRuntimeStatus.Completed && temporary.ReturnValue == owner.TemporaryFood.Nodes.Count, "Actual temporary owner query");
            var ordinary = Run(commands, Call(573, 0, 0xffff), Call(563, 2, LovePlusLoverFoodManagerState.RemainingPiecesHash));
            Require(ordinary.Status == ScenarioRuntimeStatus.Completed && ordinary.ReturnValue == 0, "573 incorrectly narrowed selector");
            Debug.Log("LoverFoodRemainingSmokeTest PASS405 original dispatch/owner/portion cases and actual573/563 consumption VM.");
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
