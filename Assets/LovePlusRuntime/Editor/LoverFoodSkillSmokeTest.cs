using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodSkillSmokeTest
    {
        private sealed class Fixture { public Row[] rows; }
        private sealed class MenuFixture { public int[][][] menus; }
        private sealed class Row { public int native, selector, initial, increment; public uint[] expected; }
        public static void RunFromCommandLine()
        {
            var fixture = JsonConvert.DeserializeObject<Fixture>(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_food_skill_native.json")));
            foreach (var row in fixture.rows)
            {
                var state = new ScenarioGameState();
                for (var i = 0u; i < 5; i++) state.WriteU8Flag(0x04000137 + i, (uint)row.initial);
                var registry = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverFoodSession.Register(registry);
                var runtime = new ScenarioRuntime(state, registry);
                LovePlusLoverFoodSession.Attach(runtime, new LovePlusLoverFoodSession(new DateTime(2026, 10, 24), 9800, () => 302));
                var zero = new ScenarioExpression { kind = "constant", value = 0 };
                var status = runtime.Start(new ScenarioObjectIr
                {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock
                    {
                        label = "main",
                        operations = new[] { new ScenarioOperation
                        {
                            op = "call_native", function_id = row.native, argument_count = 2,
                            source_offsets = new[] { 0, 1 }, arguments = new[]
                            {
                                new ScenarioArgument { push_index = 0, value = new ScenarioExpression
                                    { kind = "constant", value = unchecked((uint)row.increment) } },
                                new ScenarioArgument { push_index = 1, value = new ScenarioExpression
                                    { kind = "constant", value = (uint)row.selector } }
                            }
                        } },
                        state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                        terminator = new ScenarioTerminator { op = "return", value = zero }
                    } }
                });
                if (status != ScenarioRuntimeStatus.Completed) throw new InvalidOperationException("Food skill VM failed.", runtime.Error);
                for (var i = 0u; i < 5; i++)
                    if (state.ReadU8Flag(0x04000137 + i) != row.expected[i])
                        throw new InvalidOperationException("Native food skill differs: " + JsonConvert.SerializeObject(row));
            }
            var menus = JsonConvert.DeserializeObject<MenuFixture>(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_food_menu_native.json"))).menus;
            for (var season = 0; season < menus.Length; season++)
            for (var category = 0; category < menus[season].Length; category++)
            {
                var month = new[] { 3, 6, 9, 12, 0 }[season];
                var actual = LovePlusLoverFoodMenuCatalog.Foods((uint)category, month);
                if (actual.Count != menus[season][category].Length) throw new InvalidOperationException("Food menu count differs.");
                for (var i = 0; i < actual.Count; i++)
                    if (actual[i] != menus[season][category][i]) throw new InvalidOperationException("Food menu order differs.");
                if (LovePlusLoverFoodMenuCatalog.Food((uint)category, -1, month) != 1 ||
                    LovePlusLoverFoodMenuCatalog.Food((uint)category, actual.Count, month) != 1)
                    throw new InvalidOperationException("Native food index fallback differs.");
            }
            Debug.Log("LOVEPLUS_LOVER_FOOD_SKILL_OK nativeCases=" + fixture.rows.Length + " menuCategories=145");
        }
    }
}
