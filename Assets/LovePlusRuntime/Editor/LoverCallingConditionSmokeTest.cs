using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverCallingConditionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_calling_condition_native.json")));
            var state=new ScenarioGameState();var background=-1;var count=0;
            var owner=new LovePlusLoverCallingConditionContext(state,new Unavailable(),()=>background,new DateTime(2026,10,25),LovePlusPlayerProfile.CreateDefault());
            foreach(var row in doc["cases"])
            {
                background=row["background"]==null?-1:(int)row["background"];
                if(row["value"]!=null)
                    foreach(var flag in new uint[]{0x01000018,0x0200001a,0x03000017,0x01000019,0x0200001b,0x03000018,0x04000815,0x0100001a,0x0200001c,0x03000019})
                        state.WriteU8Flag(flag,(uint)row["value"]);
                if(owner.Evaluate((short)row["selector"],(uint)row["argument"],(uint)row["auxiliary"],(short)row["operand"])!=(bool)row["result"])throw new InvalidOperationException("Calling condition differs: "+row);
                count++;
            }
            foreach(var row in doc["ranks"])
            {
                var actual=LovePlusLoverCallingConditionContext.DailyBloodRank(new DateTime((int)row["year"],(int)row["month"],(int)row["day"]),(uint)row["blood"]);
                if(actual!=(uint)row["rank"])throw new InvalidOperationException("Calling daily independent RNG rank differs: "+row+" actual="+actual);
                count++;
            }
            foreach(var row in doc["sums"])
            {
                for(uint i=0;i<5;i++)state.WriteU8Flag(0x0400020a+i,(uint)row["values"][(int)i]);
                if(owner.Evaluate(275,(uint)row["argument"],0,(short)row["operand"])!=(bool)row["result"])
                    throw new InvalidOperationException("Calling byte sum differs: "+row);
                count++;
            }
            foreach(var row in doc["abilities"])
            {
                var ability=new LovePlusPlayerAbilityState(state);
                for(var i=0;i<4;i++)ability.Set(i,(int)row["values"][i]);
                if(owner.Evaluate(89,(uint)row["argument"],0,(short)row["operand"])!=(bool)row["result"])
                    throw new InvalidOperationException("Calling average ability differs: "+row);
                count++;
            }
            foreach(var row in doc["relationship"])
            {
                var progress=new LovePlusProgressionState();var lover=progress.LoverMode;
                if((int)row["mode"]!=1)
                {
                    lover.CompleteConfession((int)row["girl"],progress.Relationship((uint)row["girl"]),progress.Calendar.OriginalDate);
                    if((int)row["mode"]==3)lover.SuspendForFriendReplay();
                    var selector=(int)row["selector"];
                    lover.FashionRelationship.flags_84[selector==74?4:selector==75?1:0]=(sbyte)row["value"];
                }
                var flags=new LovePlusLoverCallingConditionContext(state,new Unavailable(),()=>0,DateTime.Today,LovePlusPlayerProfile.CreateDefault(),lover);
                if(flags.Evaluate((short)row["selector"],(uint)row["argument"],0,(short)row["operand"])!=(bool)row["result"])
                    throw new InvalidOperationException("Calling original Lover flag differs: "+row);
                count++;
            }
            var history=new LovePlusLoverEventTotalDays(state);history.InitializeNewSave();
            for(uint i=0;i<8;i++)
                if(!history.TryRead(i,out var day)||day!=(uint)doc["initial"][(int)i])throw new InvalidOperationException("Original history constructor differs.");
            foreach(var row in doc["history"])
            {
                for(uint i=0;i<8;i++)history.Record(i,(uint)row["previous"]);
                var input=new Unavailable { Days=(uint)row["now"] };
                var condition=new LovePlusLoverCallingConditionContext(state,input,()=>0,DateTime.Today,LovePlusPlayerProfile.CreateDefault());
                if(condition.Evaluate(215,(uint)row["category"],(uint)row["days"],(short)row["operand"])!=(bool)row["result"])
                    throw new InvalidOperationException("Original condition215 differs: "+row);
                count++;
            }
            foreach(var row in doc["writes"])
            {
                for(uint i=0;i<8;i++)history.Record(i,uint.MaxValue);
                history.Record(unchecked((byte)(uint)row["index"]),(uint)row["now"]);
                for(uint i=0;i<8;i++)
                    if(!history.TryRead(i,out var day)||day!=(uint)row["values"][(int)i])throw new InvalidOperationException("Original853 history write differs: "+row);
                count++;
            }
            var restored=new LovePlusLoverEventTotalDays(ScenarioGameState.FromSnapshot(state.CaptureSnapshot()));
            for(uint i=0;i<8;i++)
                if(!restored.TryRead(i,out var day)||!history.TryRead(i,out var expected)||day!=expected)throw new InvalidOperationException("History save/restore differs.");
            if(new LovePlusLoverEventTotalDays(new ScenarioGameState()).TryRead(0,out _))throw new InvalidOperationException("Legacy history became initialized.");
            var calendar=new LovePlusLoverCalendar(LovePlusPlayerProfile.CreateDefault(),null,0);
            foreach(var row in doc["calendar"])
            {
                if(!calendar.TryEvaluateUpcoming(new DateTime((int)row["year"],4,15,12,0,0),(uint)row["argument"],(uint)row["days"],(short)row["operand"],out var actual)||actual!=(bool)row["result"])
                    throw new InvalidOperationException("Calling calendar difference: "+row+" actual="+actual);
                count++;
            }
            Debug.Log("LOVEPLUS_CALLING_CONDITIONS_OK: "+count+" original background/U8/Lover flags/ability/history/calendar/local-RNG cases.");
        }
        private sealed class Unavailable:ILovePlusLoverDreamConditionInput
        {
            public uint? Days;
            public bool TryRead(LovePlusLoverDreamField field,int index,out long value)
            { value=Days??0; return field==LovePlusLoverDreamField.CurrentRtcElapsedDays && Days.HasValue; }
            public bool TryWrite(LovePlusLoverDreamField field,int index,long value)=>false;
        }
    }
}
