using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverDateGirlGetterSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_girl_getter_native.json"));
            foreach (var row in document["rows"])
            {
                var expected = (bool)row["process"] && (bool)row["relationship"] &&
                    (int)row["mode"] == 2 && (int)row["hidden"] == 0 ? (uint)row["girl"] : uint.MaxValue;
                Require((uint)row["result"] == expected, "Original90 owner/gate/replay/arity contract");
            }
            for (var girl = 0; girl < 3; girl++)
            foreach (var replay in new[] { false, true })
            foreach (var arity in new[] { 0, 1, 3 })
            foreach (var conflict in new[] { false, true })
            {
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                var state = new ScenarioGameState();
                if (conflict) state.WriteNativeValue(0x4749524c, (uint)((girl + 1) % 3));
                var before = state.CaptureSnapshot();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                new LovePlusLoverDateRelationshipContext(progression.LoverMode,
                    new LovePlusLoverDateScriptState(replay), 0, progression.Relationship).Configure(commands, replay);
                var actual = Execute(state, commands, new uint[arity]);
                Require(actual == (uint)girl && commands.GetImplementationStatus(90) == NativeCommandImplementationStatus.Verified,
                    "Date90 must read its real owner independently of stale generic keys.");
                Require(Newtonsoft.Json.JsonConvert.SerializeObject(before) == Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "Read-only Date90 changed persistent state.");
            }
            var inactive = new LovePlusProgressionState();
            var rejected = false;
            try { new LovePlusLoverDateRelationshipContext(inactive.LoverMode, new LovePlusLoverDateScriptState(), 0); }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "Friend state admitted to Date owner.");
            Require(Execute(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null), Array.Empty<uint>()) == uint.MaxValue,
                "Date binding leaked into unrelated absent-owner registry.");
            Debug.Log("LoverDateGirlGetterSmokeTest PASS1152 original VM gates and36 transaction-bound girl/replay/arity/stale-key cases.");
        }
        private static uint Execute(ScenarioGameState state, NativeCommandRegistry commands, uint[] args)
        {
            var runtime = new ScenarioRuntime(state, commands);
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { new ScenarioOperation
                { op = "call_native", function_id = 90, argument_count = args.Length, source_offsets = new[] { 0, 1 },
                    arguments = args.Select((v,i) => new ScenarioArgument { push_index = i, value = new ScenarioExpression {kind="constant",value=v} }).ToArray() } },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression {kind="constant",value=0} },
                    terminator = new ScenarioTerminator { op = "return", value = result } } }
            });
            Require(runtime.Status == ScenarioRuntimeStatus.Completed, "90 VM failed: " + runtime.Error);
            return runtime.ReturnValue;
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
