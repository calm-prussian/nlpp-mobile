using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateHungerChangeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_date_hunger_change_native.json"));
            foreach (var row in doc["rows"])
            {
                var date = new LovePlusLoverDateScriptState();
                var snapshot = date.CaptureSnapshot();
                snapshot.hunger = (short)row["current"];
                snapshot.hunger_previous = -17;
                snapshot.replay = (int)row["replay"] == 0;
                snapshot.selected_skills = row["skills"].Values<int>().ToArray();
                date = LovePlusLoverDateScriptState.Restore(snapshot);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                date.ConfigureHungerChange(commands);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands)
                {
                    RejectGenericPortableCommands = true,
                    LoverScriptProcess = (bool)row["present"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null
                };
                var args = new[] { unchecked((uint)(int)row["delta"]), 123u }.Take((int)row["arity"]).Reverse().ToArray();
                var operation = new ScenarioOperation { op = "call_native", function_id = 591, argument_count = args.Length, source_offsets = new[] { 0, 1 }, arguments = args.Select((v,i) => new ScenarioArgument { push_index=i,value=new ScenarioExpression{kind="constant",value=v}}).ToArray() };
                var result = new ScenarioExpression { kind="operation_result",operation="call_native",source_offset=0 };
                var status = runtime.Start(new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock{label="main",operations=new[]{operation},state_out=new ScenarioBlockState{accumulator=result,condition_flag=new ScenarioExpression{kind="constant",value=0}},terminator=new ScenarioTerminator{op="return",value=result}}}});
                var after = date.CaptureSnapshot();
                Require(status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == (uint)row["result"] &&
                    after.hunger == (short)row["after"][0] && after.hunger_previous == (short)row["after"][1], "Original591 hunger/previous/replay differs: " + row + " " + runtime.Error);
            }
            foreach (var row in doc["contexts"])
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverDateStageContext.ConfigureDateTypeQuery(commands,
                    (int)row["presence"] == 2 ? (int?)row["date_type"] : null);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                var args = new uint[] { 4, 5, 6 }.Take((int)row["arity"]).Reverse().ToArray();
                var operation = new ScenarioOperation { op = "call_native", function_id = 589, argument_count = args.Length, source_offsets = new[] { 0, 1 }, arguments = args.Select((v,i) => new ScenarioArgument { push_index=i,value=new ScenarioExpression{kind="constant",value=v}}).ToArray() };
                var result = new ScenarioExpression { kind="operation_result",operation="call_native",source_offset=0 };
                var status = runtime.Start(new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock{label="main",operations=new[]{operation},state_out=new ScenarioBlockState{accumulator=result,condition_flag=new ScenarioExpression{kind="constant",value=0}},terminator=new ScenarioTerminator{op="return",value=result}}}});
                Require(status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == (uint)row["result"], "Original589 Date context/type differs.");
            }
            VerifyGlobalHungerOwner();
            Debug.Log("LoverDateHungerChangeSmokeTest passed: 3024 original591 dispatcher/skills/short-wrap/replay, 252 original589 context/type and global590/591 lifecycle.");
        }

        private static void VerifyGlobalHungerOwner()
        {
            var globals = new LovePlusScriptGlobalInputs();
            var commands = LovePlusNativeCommands.CreateDefault(null, scriptGlobals: globals);
            var state = new ScenarioGameState();
            const uint oldHungerKey = 0xA5000000u + 590u * 65537u;
            state.WriteNativeValue(oldHungerKey, 87);
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            uint Call(int id, params uint[] args) => LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(id, args));
            Require(Call(590) == 0 && Call(591, 3) == 1, "Missing Date did not return native zero/arity.");
            var hunger = -1;
            var writes = 0;
            using (globals.ObserveDateCreated(new object(), () => hunger, delta => { hunger += delta; writes++; }))
            {
                Require(Call(590, 9, 3) == uint.MaxValue && Call(591, 5, 0xffff0001) == 2 && hunger == 0 && writes == 1,
                    "Global Date lost its signed hunger or no-Process stack-tail update.");
                foreach (byte replay in new byte[] { 1, 2, 255 })
                {
                    runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay);
                    Require(Call(591, 8) == 1 && Call(590) == 0 && writes == 1, "Nonzero Process replay allowed a hunger write.");
                }
                runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(0);
                Require(Call(591) == 0 && writes == 2 && Call(591, 3) == 1 && Call(590) == 3,
                    "Global Date skipped its zero-argument setter or later live update.");
            }
            Require(Call(590) == 0 && Call(591, 4) == 1 && writes == 3 && state.ReadNativeValue(oldHungerKey) == 87,
                "Retired global Date or legacy placeholder was used or mutated.");
        }
        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
