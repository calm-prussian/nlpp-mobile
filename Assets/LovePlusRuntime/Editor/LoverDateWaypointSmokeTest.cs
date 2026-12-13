using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverDateWaypointSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_date_waypoint_native.json"));
            var count = 0;
            foreach (var row in document["rows"])
            {
                if (!(bool)row["present"]) continue;
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.waypoint = (short)row["current"];
                snapshot.extra_spots_remaining = (short)row["maximum"];
                snapshot.waypoint_direction = 7;
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                var state = new ScenarioGameState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                date.Configure(commands, (byte)row["replay"] == 1, rawScriptReplay:(byte)row["replay"]);
                var result = Execute(state,commands,(uint)row["native"],row["arguments"].Values<uint>().ToArray());
                Need(result == (uint)row["result"] && date.Waypoint == (short)row["waypoint"] &&
                    date.WaypointDirection == (uint)row["direction"],"Original Date waypoint state/VM return differs: " + row);
                var copy = LovePlusLoverDateScriptState.Restore(date.CaptureSnapshot());
                Need(copy.Waypoint == date.Waypoint && copy.WaypointDirection == date.WaypointDirection,"Date snapshot lost live waypoint fields.");
                count++;
            }
            foreach(var row in document["axes"])
            {
                if (!(bool)row["present"]) continue;
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0,progression.Relationship(0),progression.Calendar.OriginalDate);
                var callbacks = progression.FriendMode.MailCallbacks;
                callbacks.Add10((int)row["current"]-callbacks.Value10);
                callbacks.Add1C(93-callbacks.Value1C);
                var state = new ScenarioGameState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                new LovePlusLoverDateRelationshipContext(progression.LoverMode,new LovePlusLoverDateScriptState(),0,
                    progression.Relationship,callbacks).Configure(commands,(byte)row["replay"]!=0);
                Need(Execute(state,commands,100,row["arguments"].Values<uint>().ToArray()) == (uint)row["result"] &&
                    callbacks.Value10 == (int)row["value10"] && callbacks.Value1C == (int)row["value1c"],"Date native100 real callback/replay contract differs: "+row);
                count++;
            }
            foreach(var row in document["leaving"])
            {
                if(!(bool)row["present"]) continue;
                var snapshot=new LovePlusLoverDateScriptState().CaptureSnapshot();snapshot.girl_room_leaving_counter=(byte)row["current"];
                var date=LovePlusLoverDateScriptState.Restore(snapshot);var commands=LovePlusNativeCommands.CreateDefault(null);
                date.Configure(commands,(byte)row["replay"]==1,rawScriptReplay:(byte)row["replay"]);
                Need(Execute(new ScenarioGameState(),commands,(uint)row["native"],row["arguments"].Values<uint>().ToArray())==(uint)row["result"] && date.GirlRoomLeavingCounter==(byte)row["counter"],"Original860/861 counter differs.");
                count++;
            }
            Debug.Log("LoverDateWaypointSmokeTest PASS " + count + " actual VM Date/callback cases; source5760 waypoint +432 callback ARM matrix.");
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
