using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverKissEventKindSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture=JObject.Parse(File.ReadAllText("tools/data/lover_kiss_event_kind_native.json"));
            var count=0;
            foreach(var row in fixture["rows"])
            {
                var depth=(int)row["depth"];
                //The production Date Control always owns its constructed+58 child.
                //The original absent-child branch remains in the ARM matrix only.
                if(depth==2)continue;
                var state=new ScenarioGameState();
                var commands=LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverSkinshipControlOwner control=null;
                if(depth==3)
                {
                    var progression=new LovePlusProgressionState();
                    progression.LoverMode.CompleteConfession(0,progression.Relationship(0),progression.Calendar.OriginalDate);
                    control=new LovePlusLoverSkinshipControlOwner(progression.LoverMode,new LovePlusLoverDateScriptState(),_=>{});
                    control.SetKissEventKind((byte)row["initial"]);
                }
                if(depth>=1)new LovePlusLoverScriptProcessState((byte)row["replay"],control).Configure(commands);
                var result=Execute(state,commands,(uint)row["native"],row["arguments"].Values<uint>().ToArray());
                Need(result==(uint)row["result"],"Original279/280 result differs: "+row);
                if(control!=null)Need(control.KissEventKind==(byte)row["kind"],"Original+126 field differs: "+row);
                Need(commands.GetImplementationStatus((uint)row["native"])==NativeCommandImplementationStatus.Verified,
                    "Kiss event kind still uses a compatibility write.");
                control?.Dispose();count++;
            }
            foreach(var row in fixture["nops"])
            {
                var state=new ScenarioGameState();var commands=LovePlusNativeCommands.CreateDefault(null);
                Need(Execute(state,commands,(uint)row["native"],row["arguments"].Values<uint>().ToArray())==(uint)row["result"],"Original150/610 return does not preserve arity.");
                Need(commands.GetImplementationStatus((uint)row["native"])==NativeCommandImplementationStatus.Verified,"Original no-op remains unaudited.");count++;
            }
            Debug.Log("LoverKissEventKindSmokeTest PASS "+count+" original VM comparisons with real Date Control+126, absentProcess/+110, and150/610 no-op arity. ARM includes absent+58 separately.");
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
