using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodCookingOwnerSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_food_cooking_owner_native.json"));
            foreach (var row in doc["rows"])
            {
                var state = new ScenarioGameState();
                var stats = row["stats"].Values<uint>().ToArray();
                for (var i = 0; i < 5; i++) state.WriteU8Flag(0x04000137u + (uint)i, stats[i]);
                CheckVm(state, 918, (uint)row["arg"], (int)row["arity"], (uint)row["girl"],
                    (bool)row["debug"], null, (uint)row["result"], row);
            }
            foreach (var row in doc["inventory"])
            {
                var inventory = (bool)row["present"] ? LovePlusLoverItemInventory.CreateNew() : null;
                if (inventory != null)
                {
                    inventory.status = Enumerable.Repeat((byte)row["status"], 513).ToArray();
                    inventory.specialAccessoryOwned[12] = (bool)row["owned"];
                }
                Require(LovePlusLoverFoodManagerData.HasUpgradedDish((uint)row["food"], inventory) == ((uint)row["result"] != 0),
                    "Original920 foodset/material/ownership differs: " + row);
                if ((uint)row["food"] % 64 == 0)
                    for (var arity = 0; arity <= 2; arity++)
                        CheckVm(new ScenarioGameState(), 920, (uint)row["food"], arity, 0, false, inventory,
                            arity == 1 ? (uint)row["result"] : (uint)arity, row);
            }
            Debug.Log("LoverFoodCookingOwnerSmokeTest passed:2280 original918 and19712 original920 owner/dispatch cases.");
        }
        private static void CheckVm(ScenarioGameState state, uint native, uint value, int arity, uint girl,
            bool debug, LovePlusLoverItemInventory inventory, uint expected, JToken row)
        {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodSession.Register(commands);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var session = new LovePlusLoverFoodSession(new DateTime(2026, 10, 25), 0, () => 0);
                session.BindCookingOwners(() => girl, inventory, debug);
                LovePlusLoverFoodSession.Attach(runtime, session);
                var args = new[] { value, 0u }.Take(arity).Reverse().ToArray();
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
                Require(status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == expected,
                    "Original dispatcher/owner/arity differs: " + row + " " + runtime.Error);
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
