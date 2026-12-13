using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodChoiceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc=JObject.Parse(File.ReadAllText("tools/data/lover_food_choice_native.json"));
            foreach(var row in doc["rows"])
            {
                var state=new ScenarioGameState();state.ReseedRandom((uint)row["seed"]);
                var eaten=(int)row["eaten"];
                for(var food=0;food<631;food++)
                    if(eaten==2 || eaten==1 && food%3==0)
                        state.WriteBitFlag((uint)food+(food>=1 && food<=600 ? 0x0400013cu:0x040003ebu),1);
                var result=LovePlusLoverFoodChoice.Select(state,(uint)row["menu"],(int)row["month"],(int)row["hunger"]);
                Require(result==(int)row["result"] && state.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()),"Original263020 choice/RNG differs: "+row);
            }
            foreach(var row in doc["dispatch"])
            {
                var state=new ScenarioGameState();state.ReseedRandom(123456789);
                var commands=LovePlusNativeCommands.CreateDefault(null);LovePlusLoverFoodSession.Register(commands);
                var runtime=new ScenarioRuntime(state,commands) {RejectGenericPortableCommands=true};
                LovePlusLoverFoodSession.Attach(runtime,new LovePlusLoverFoodSession(new DateTime(2026,10,15),0,()=>5,
                    ()=> (int)row["hunger"]<0 ? (int?)null:(int)row["hunger"],(byte)row["replay"]));
                var args=new[]{(uint)row["menu"],123u}.Take((int)row["arity"]).Reverse().ToArray();
                var operation=new ScenarioOperation{op="call_native",function_id=(int)row["native"],argument_count=args.Length,source_offsets=new[]{0,1},arguments=args.Select((v,i)=>new ScenarioArgument{push_index=i,value=new ScenarioExpression{kind="constant",value=v}}).ToArray()};
                var expression=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=0};
                var status=runtime.Start(new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock{label="main",operations=new[]{operation},state_out=new ScenarioBlockState{accumulator=expression,condition_flag=new ScenarioExpression{kind="constant",value=0}},terminator=new ScenarioTerminator{op="return",value=expression}}}});
                Require(status==ScenarioRuntimeStatus.Completed && runtime.ReturnValue==(uint)row["result"] &&
                    state.CaptureRandomState().SequenceEqual(row["random"].Values<uint>()),"Original603/604 dispatcher or strict VM differs: "+row+" "+runtime.Error);
            }
            foreach(var row in doc["empty_commands"])
            {
                var commands=LovePlusNativeCommands.CreateDefault(null);LovePlusLoverFoodSession.Register(commands);
                var runtime=new ScenarioRuntime(new ScenarioGameState(),commands) {RejectGenericPortableCommands=true};
                var args=new[]{316u,237u,1u}.Take((int)row["arity"]).ToArray();
                var op=new ScenarioOperation{op="call_native",function_id=(int)row["native"],argument_count=args.Length,source_offsets=new[]{0,1},arguments=args.Select((v,i)=>new ScenarioArgument{push_index=i,value=new ScenarioExpression{kind="constant",value=v}}).ToArray()};
                var exp=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=0};
                var status=runtime.Start(new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},blocks=new[]{new ScenarioBasicBlock{label="main",operations=new[]{op},state_out=new ScenarioBlockState{accumulator=exp,condition_flag=new ScenarioExpression{kind="constant",value=0}},terminator=new ScenarioTerminator{op="return",value=exp}}}});
                Require(status==ScenarioRuntimeStatus.Completed && runtime.ReturnValue==(uint)row["result"],"Original empty605/606/607 VM arity result differs.");
            }
            Debug.Log("LoverFoodChoiceSmokeTest passed: "+doc["rows"].Count()+" complete263020 season/hunger/eaten/RNG cases and "+doc["dispatch"].Count()+" full603/604 dispatcher/strict VM cases;72 actual original opcode605–607 empty-dispatch frames.");
        }
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
