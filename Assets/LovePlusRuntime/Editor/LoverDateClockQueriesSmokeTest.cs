using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
 public static class LoverDateClockQueriesSmokeTest
 {
  public static void RunFromCommandLine()
  {
   var document=JObject.Parse(File.ReadAllText("tools/data/lover_date_clock_queries_native.json"));
   foreach(var row in document["exam_dates"])
    Need(LovePlusLoverCalendar.ExamDate((int)row[1],(int)row[0])==new DateTime((int)row[1],(int)row[2],(int)row[3]),"Original 290year examination date differs.");
   var profile=new LovePlusPlayerProfile("主人","公","しゅじん","こう",1,1);
   var calendar=new LovePlusLoverCalendar(profile,new DateTime(2026,4,9),0);
   foreach(var row in document["exam"])
   {
    var clock=DateTime.Parse((string)row["date"]);var commands=LovePlusNativeCommands.CreateDefault(null);
    LovePlusLoverDateClockQueries.Configure(commands,profile,new DateTime(2026,4,9),()=>clock,(bool)row["calendar"]?calendar:null,(byte)row["rtm"]);
    Need(Execute(new ScenarioGameState(),commands,1069,row["arguments"].Values<uint>().ToArray())==(uint)row["result"],"Original examination upcoming window differs: "+row);
   }
   foreach(var row in document["biorhythm"])
   {
    var p=(bool)row["profile"]?new LovePlusPlayerProfile("主人","公","しゅじん","こう",(int)row["birthday"][0],(int)row["birthday"][1]):null;
    var clock=DateTime.Parse((string)row["date"]);var commands=LovePlusNativeCommands.CreateDefault(null);
    LovePlusLoverDateClockQueries.Configure(commands,p,new DateTime((int)row["confession_year"],4,9),()=>clock,calendar);
    var result=Execute(new ScenarioGameState(),commands,(uint)row["native"],row["arguments"].Values<uint>().ToArray());
    Need(result==(uint)row["result"],"Original hourly biorhythm differs actual="+result+": "+row);
   }
   Debug.Log("LoverDateClockQueriesSmokeTest PASS2160 original exam and5760 biorhythm actualVM boundaries.");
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
