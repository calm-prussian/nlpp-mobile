using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverDateUmbrellaQuerySmokeTest
    {
        public static void RunFromCommandLine()
        {
            LovePlusScriptUmbrella.PrepareResourceData(File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativeUmbrella.json"));
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_date_umbrella_query_native.json"));
            foreach (var row in document["rows"])
            {
                var allowed = LovePlusScriptUmbrella.IsAllowed((uint)row["weather"], (uint)row["mode"],
                    (byte)row["pending"], (int)row["lplus"] != 0, null, null, 0);
                var expected = (bool)row["process"] && row["arguments"].Count() != 0 && allowed ? 0u : 1u;
                Need(expected == (uint)row["result"], "Original226 absent presentation owner boundary differs: " + row);
            }
            foreach (var row in document["rendered"])
            {
                var state = new ScenarioGameState();
                state.WriteNativeValue(LovePlusScriptUmbrella.TypeStateKey, 99);
                var process = new LovePlusLoverScriptProcessState(); process.SetUmbrellaMode((uint)row["mode"]);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state,commands)
                    { ScriptWeather = (uint)row["weather"], LoverScriptProcess = process };
                var girl = (uint)row["girl"];
                var mask = (uint)row["mask"];
                Execute(runtime, 952, new[] { mask, girl });
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.pending_4ed = (byte)row["pending"]; snapshot.current_background = (int)row["resolved"];
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                LovePlusCoordinateAppearance appearance = null;
                if (row["visible"].Type != JTokenType.Null)
                {
                    appearance = new LovePlusCoordinateAppearance();
                    appearance.Cloth[0] = (int)row["visible"]["cloth"][0][0];
                }
                LovePlusLoverDateUmbrellaQuery.Configure(commands,runtime,date,_ => appearance,() => (int)row["lplus"] != 0, () => process.UmbrellaMode);
                Need(Execute(runtime,226,new[] { girl }) == ((uint)row["result"] != 0 ? 0u : 1u),
                    "Original226 rendered Fashion/background qualification differs: " + row);
            }
            foreach(var row in document["weather_rows"])
            {
                if (!(bool)row["process"]) continue;
                var state = new ScenarioGameState(); state.NativeWeather.weather = (uint)row["weather"] == 0 ? 2u : 0u;
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state,commands) { ScriptWeather = (uint)row["weather"] };
                LovePlusLoverDateUmbrellaQuery.Configure(commands,runtime,new LovePlusLoverDateScriptState(),null,()=>false);
                Need(Execute(runtime,1018,row["arguments"].Values<uint>().ToArray()) == (uint)row["result"],
                    "1018 incorrectly used global weather or arity: " + row);
            }
            Debug.Log("LoverDateUmbrellaQuerySmokeTest PASS4320 full opcode boundaries and144 original visible Fashion/background query cases.");
        }
        private static uint Execute(ScenarioRuntime runtime, uint native, uint[] args)
        {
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
