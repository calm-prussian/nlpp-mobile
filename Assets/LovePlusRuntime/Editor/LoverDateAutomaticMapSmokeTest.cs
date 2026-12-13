using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateAutomaticMapSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc=JObject.Parse(File.ReadAllText("tools/data/lover_date_rainy_map_native.json"));
            var calendar=new LovePlusLoverCalendar(new LovePlusPlayerProfile("主人","公","しゅじん","こう",4,14),new DateTime(2012,4,9),0);
            var count=0;
            foreach(var row in doc["automatic_cases"])
            {
                var input=row["input"];
                if(!(bool)input["date_present"]||!(bool)input["context_present"]||!(bool)input["shared_present"])continue;
                var state=new ScenarioGameState();
                for(var i=0u;i<112;i++)state.WriteNativeValue(0xa5f60100+i,(uint)((int)input["history_flags"]|((int)input["history_experience"]<<8)));
                var clock=new DateTime((int)input["year"],(int)input["month"],(int)input["day"],(int)input["scheduled_hour"],0,0);
                var exclusions=input["excluded"].Select(v=>unchecked((short)(int)v)).ToArray();
                var main=unchecked((short)(int)input["main_map"]);
                var currentCalendar=(bool)input["calendar_present"]?calendar:null;
                var candidates=LovePlusLoverDateAutomaticMap.Candidates(state,main,exclusions,(uint)input["selected_weather"],clock,currentCalendar);
                Require(candidates.SequenceEqual(row["candidates"].Values<short>()),"Original automatic candidates differ "+row+" actual="+string.Join(",",candidates));
                var draws=0;
                var selected=LovePlusLoverDateAutomaticMap.Select(state,main,exclusions,(uint)input["selected_weather"],clock,currentCalendar,
                    bound=>{draws++;Require(bound==(uint)row["rng_bounds"][0],"Original RNG bound differs");return(uint)input["raw_random"]%bound;});
                Require(selected==(int)row["result"]&&draws==(int)row["raw_draws"],"Original automatic selected map/RNG count differs "+row);
                count++;
            }
            var dispatcher=JObject.Parse(File.ReadAllText("tools/data/lover_date_automatic_map_native.json"));
            foreach(var row in dispatcher["rows"])
            {
                //Bound DateStage always has both original owners. Absent-owner
                //sentinels remain covered by the native dispatcher fixture.
                if(!(bool)row["script_present"]||!(bool)row["date_present"])continue;
                var state=new ScenarioGameState();
                for(var i=0u;i<112;i++)state.WriteNativeValue(0xa5f60100+i,1u|10u<<8);
                state.NativeWeather.date=new LovePlusNativeDateWeatherState{baseline=3,selected=0};
                var appointments=new LovePlusLoverAppointmentState();appointments.BeginDraft(0);appointments.SelectSpot(201);
                appointments.SelectDate(new DateTime(2026,7,25,12,0,0));appointments.CommitDraft(false);
                var entry=LovePlusLoverDateEntryContext.FromMainDateTask(appointments,new DateTime(2026,7,25,21,31,29));
                var date=new LovePlusLoverDateScriptState();date.SetRainyMap(201);
                var commands=LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverDateAutomaticMap.Configure(commands,state,date,entry,calendar);
                var runtime=new ScenarioRuntime(state,commands){RejectGenericPortableCommands=true};
                var before=state.CaptureRandomState();
                var actual=Execute(runtime,(int)row["native"],row["arguments"].Values<uint>().Reverse().ToArray());
                if ((int)row["native"] == 874)
                {
                    // The partial ARM dispatcher captured a zero scratch result.
                    // Full opcode87 preserves argc in the script accumulator.
                    Require(date.MainMap == (int)row["map"] && actual == (uint)row["arguments"].Count() &&
                        state.CaptureRandomState().SequenceEqual(before), "Original874 write/arity differs " + row);
                }
                else
                {
                    var candidates=row["candidates"].Values<int>().ToArray();
                    Require(candidates.Contains(unchecked((int)actual)),"873 VM did not return an original candidate");
                    var mirror=new ScenarioGameState();var saved=mirror.CaptureSnapshot();saved.random_state_words=before;mirror.RestoreSnapshot(saved);
                    var expected=candidates[(int)mirror.NextRandom((uint)candidates.Length)];
                    Require(actual==(uint)expected&&state.CaptureRandomState().SequenceEqual(mirror.CaptureRandomState())&&date.MainMap==201,"873 RNG/readonly VM differs");
                }
            }
            Debug.Log("LoverDateAutomaticMapSmokeTest passed: "+count+" original automatic region/history/weather/hour/RNG cases.");
        }
        private static uint Execute(ScenarioRuntime runtime,int native,uint[] arguments)
        {
            var op=new ScenarioOperation{op="call_native",function_id=native,argument_count=arguments.Length,source_offsets=new[]{0,1},
                arguments=arguments.Select((v,i)=>new ScenarioArgument{push_index=i,value=new ScenarioExpression{kind="constant",value=v}}).ToArray()};
            var result=new ScenarioExpression{kind="operation_result",operation="call_native",source_offset=0};
            var status=runtime.Start(new ScenarioObjectIr{entry_points=new[]{new ScenarioEntryPoint{selector=0,target="main"}},
                blocks=new[]{new ScenarioBasicBlock{label="main",operations=new[]{op},
                    state_out=new ScenarioBlockState{accumulator=result,condition_flag=new ScenarioExpression{kind="constant",value=0}},
                    terminator=new ScenarioTerminator{op="return",value=result}}}});
            if(status!=ScenarioRuntimeStatus.Completed)throw new InvalidOperationException("Automatic map VM failed",runtime.Error);
            return runtime.ReturnValue;
        }
        private static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    }
}
