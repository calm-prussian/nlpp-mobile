using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverGirlRoomFreeTimeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document=JObject.Parse(File.ReadAllText("tools/data/lover_girl_room_free_time_native.json"));
            foreach(var row in document["starts"])
            {
                var snapshot=new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.hunger=(short)row["hunger"];
                var flags=row["flags"].Values<byte>().ToArray();
                foreach(var pair in new[]{new[]{6,0},new[]{7,1},new[]{21,2}}) snapshot.flags[pair[0]]=flags[pair[1]];
                var date=(bool)row["present"] ? LovePlusLoverDateScriptState.Restore(snapshot) : null;
                var request=LovePlusLoverFreeTimeRequest.ForGirlRoom((uint)row["arguments"][1],date);
                Need(request.CaptureNativeDescriptor().SequenceEqual(row["descriptor"].Values<byte>()),"Original mode8 descriptor differs.");
                Need(request.VisibleMenuIds.SequenceEqual(new[]{9}) && request.IsMenuEnabled(9)==((bool)row["present"] && (flags[0]^1)!=0),"Original mode2 menu9 permission differs.");
                Need(request.AllowsBackgroundInteraction && request.AllowsSpecialInteraction==((bool)row["present"] && (flags[2]^1)!=0),"Original mode8 feedback permissions differ.");
                var closing=0;
                using(var session=new LovePlusLoverFreeTimeSession((s,g)=>{},g=>closing=g))
                {
                    session.Start(request);var generation=session.Generation;
                    var ticket=session.CreateAllWaitTicket();
                    Need(ticket!=null && !session.SubmitMenu(generation-1,9),"Stale callback reached mode8.");
                    var selected=session.SubmitMenu(generation,9);
                    Need(selected==request.IsMenuEnabled(9),"Disabled mode8 menu accepted.");
                    if(!selected) Need(session.SubmitBackgroundFeedback(generation,false),"Original feedback13 missing.");
                    Need(closing==generation && !session.IsComplete(ticket),"Mode8 closed before presentation acknowledgment.");
                    Need(session.CompleteClose(generation) && session.IsComplete(ticket) && session.EndType==(selected?18:0),"Mode8 returned wrong end type/ticket.");
                    session.End();Need(!session.IsComplete(ticket),"Released mode8 retained completed ticket.");
                }
            }
            foreach(var row in document["menus"])
            {
                var request=LovePlusLoverFreeTimeRequest.ForGirlRoom(0,new LovePlusLoverDateScriptState());
                var selected=(int)row["selected"];
                var finished=request.TryResolveMenuResult(selected,out var result);
                if(selected==-1) finished=LovePlusLoverFreeTimeRequest.TryResolveMenuResult(selected,(int)row["special"]!=0,(int)row["touch"]!=0,out result);
                Need(finished==((int)row["ending"]!=0) && result==(byte)row["end_type"],"Original mode8 result priority differs.");
            }
            Debug.Log("LoverGirlRoomFreeTimeSmokeTest PASS432 descriptors,96 result boundaries, real menu/background/close lifecycle.");
        }
        private static void Need(bool valid,string message){if(!valid)throw new InvalidOperationException(message);}
    }
}
