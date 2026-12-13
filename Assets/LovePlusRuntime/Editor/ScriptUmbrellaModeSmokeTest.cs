using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class ScriptUmbrellaModeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/script_umbrella_mode_native.json"));
            var count = 0;
            foreach (var row in data["rows"])
            {
                if (!(bool)row["present"]) continue;
                var state = new ScenarioGameState();
                state.WriteNativeValue(LovePlusScriptUmbrella.TypeStateKey, 99);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"]);
                Need(process.UmbrellaMode == 1, "Original process constructor mode differs.");
                process.SetUmbrellaMode((uint)row["initial"]);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                process.Configure(commands);
                Need(Execute(state, commands, 601, row["arguments"].Values<uint>().ToArray()) == (uint)row["result"],
                    "Original601 arity return differs: " + row);
                Need(process.UmbrellaMode == (uint)row["mode"], "Original601 owner setter differs: " + row);
                Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "601 wrote transient process state into save data.");
                var nextCommands = LovePlusNativeCommands.CreateDefault(null); process.Configure(nextCommands);
                Need(process.UmbrellaMode == (uint)row["mode"], "Stage rebind reset the shared process mode.");
                Need(new LovePlusLoverScriptProcessState().UmbrellaMode == 1, "New process inherited a prior date's mode.");
                count++;
            }
            Debug.Log("ScriptUmbrellaModeSmokeTest PASS " + count + " actual opcode601 owner/arity cases; transient state does not modify save data.");
        }
        private static uint Execute(ScenarioGameState state, NativeCommandRegistry commands, uint native, uint[] args)
        {
            var runtime = new ScenarioRuntime(state, commands);
            var result = new ScenarioExpression {kind="operation_result",operation="call_native",source_offset=0};
            runtime.Start(new ScenarioObjectIr { entry_points = new[] {new ScenarioEntryPoint {selector=0,target="main"}},
                blocks=new[] {new ScenarioBasicBlock {label="main", operations=new[] {new ScenarioOperation {
                    op="call_native",function_id=native,argument_count=args.Length,source_offsets=new[]{0,1},
                    arguments=args.Select((v,i)=>new ScenarioArgument {push_index=i,value=new ScenarioExpression {kind="constant",value=v}}).ToArray()}},
                    state_out=new ScenarioBlockState {accumulator=result,condition_flag=new ScenarioExpression {kind="constant",value=0}},
                    terminator=new ScenarioTerminator {op="return",value=result}}}});
            Need(runtime.Status==ScenarioRuntimeStatus.Completed,"Relationship query VM: "+runtime.Error);
            return runtime.ReturnValue;
        }
        private static void Need(bool value,string message) { if(!value) throw new InvalidOperationException(message); }
    }
}
