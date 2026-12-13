using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverFoodPreferenceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/lover_food_preference_native.json"));
            var runtime = new ScenarioRuntime(new ScenarioGameState(),LovePlusNativeCommands.CreateDefault(null))
            { RejectGenericPortableCommands = true };
            var count = 0;
            foreach (var row in fixture["cases"])
            {
                var native = (uint)row["native"];var category = (uint)row["category"];var selector = (uint)row["selector"];
                var expected = (uint)row["result"];
                if (LovePlusLoverFoodMenuCatalog.Query(native,category,selector) != expected ||
                    Execute(runtime,(int)native,new[]{selector,category}) != expected)
                    throw new InvalidOperationException("Original food menu query differs " + row);
                count++;
            }
            foreach (var row in fixture["arities"])
                if (Execute(runtime,(int)row["native"],row["arguments"].Values<uint>().Reverse().ToArray()) != (uint)row["result"])
                    throw new InvalidOperationException("Original food query arity differs " + row);
            Debug.Log("LoverFoodPreferenceSmokeTest passed: " + count + " original dispatcher queries and strict VM calls; 9 arity guards.");
        }
        private static uint Execute(ScenarioRuntime runtime,int native,uint[] arguments)
        {
            var operation = new ScenarioOperation
            {
                op="call_native",function_id=native,argument_count=arguments.Length,source_offsets=new[]{0,1},
                arguments=arguments.Select((value,index)=>new ScenarioArgument
                {push_index=index,value=new ScenarioExpression{kind="constant",value=value}}).ToArray()
            };
            var result = new ScenarioExpression {kind="operation_result",operation="call_native",source_offset=0};
            var status=runtime.Start(new ScenarioObjectIr
            {
                entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},
                blocks=new[]{new ScenarioBasicBlock
                {
                    label="main",operations=new[]{operation},
                    state_out=new ScenarioBlockState{accumulator=result,condition_flag=new ScenarioExpression{kind="constant",value=0}},
                    terminator=new ScenarioTerminator{op="return",value=result}
                }}
            });
            if(status!=ScenarioRuntimeStatus.Completed)throw new InvalidOperationException("Food menu query VM failed.",runtime.Error);
            return runtime.ReturnValue;
        }
    }
}
