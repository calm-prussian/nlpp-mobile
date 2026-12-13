using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class VisibleFashionQueriesSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/visible_swimwear_native.json")));
            var native = proof["bodies"].Values<int>().ToArray();
            for (var body = short.MinValue; ; body++)
            {
                Need(LovePlusVisibleFashionQueries.IsSwimwear(body) == native.Contains(body), "Original413900 differs: " + body);
                if (body == short.MaxValue) break;
            }
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var selected = new LovePlusCoordinateAppearance();
            var reads = 0; uint lastGirl = 99;
            LovePlusVisibleFashionQueries.Configure(commands, girl => { reads++; lastGirl = girl; return selected; });
            var count = 0;
            foreach (var body in native.Concat(new[] { -1, 0, 78, 81, 161, 246, 32767, 65535, 65536 + 79 }))
            foreach (var girl in new uint[] { 0, 1, 2, 3, uint.MaxValue })
            foreach (var arity in new[] { 0, 1, 3 })
            {
                selected.Cloth[0] = body;
                var before = reads;
                var args = arity == 0 ? Array.Empty<uint>() : arity == 1 ? new[] { girl } : new uint[] { 19, 23, girl };
                var expected = arity != 0 && girl < 3 && native.Contains(unchecked((short)body));
                Need(Execute(state, commands, args) == (expected ? 1u : 0u), "Actual824 VM differs.");
                Need(reads - before == (arity != 0 && girl < 3 ? 1 : 0), "Invalid selector read the live owner.");
                if (arity != 0 && girl < 3) Need(lastGirl == girl, "824 queried a different girl.");
                Need(selected.Cloth[0] == body, "824 changed its visible descriptor.");
                count++;
            }
            LovePlusVisibleFashionQueries.Configure(commands, _ => null);
            Need(Execute(state, commands, new uint[] { 1 }) == 0, "Absent Fashion owner became dressed.");
            Debug.Log("VISIBLE_FASHION_QUERIES_OK domain=65536 vm=" + count);
        }

        private static uint Execute(ScenarioGameState state, NativeCommandRegistry commands, uint[] args)
        {
            var value = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            var runtime = new ScenarioRuntime(state, commands);
            runtime.RejectGenericPortableCommands = true;
            runtime.Start(new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { new ScenarioOperation
                { op = "call_native", function_id = 824, argument_count = args.Length, source_offsets = new[] { 0, 1 },
                    arguments = args.Select((v, i) => new ScenarioArgument { push_index = i, value = new ScenarioExpression { kind = "constant", value = v } }).ToArray() } },
                state_out = new ScenarioBlockState { accumulator = value, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                terminator = new ScenarioTerminator { op = "return", value = value } } } });
            Need(runtime.Status == ScenarioRuntimeStatus.Completed, "824 failed: " + runtime.Error);
            return runtime.ReturnValue;
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
