using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusFeatureConditionsSmokeTest
    {
        public static void RunFromCommandLine()=>Debug.Log(RunChecks());
        public static string RunChecks()
        {
            var proof=JObject.Parse(File.ReadAllText("tools/data/lplus_feature_conditions_native.json"));
            var now=DateTime.Parse((string)proof["clock"],CultureInfo.InvariantCulture);var checks=0;
            foreach(var row in proof["rows"])
            {
                var state=new ScenarioGameState();var stats=new LovePlusLoverStatisticsState(state);stats.InitializeNewSave();
                var girl=row["girl"]==null ? 0 : (int)row["girl"];
                var lover=Lover(girl,row["days"]==null ? (ushort)0 : (ushort)row["days"]);
                byte[] descriptor=null;
                var input=new LovePlusLplusFeatureConditions.Inputs
                { State=state,Lover=lover,Clock=()=>now,CookingDebugOverride=false,StatisticsPresent=true,
                  RelationshipPresent=(string)row["kind"]!="absent",SelectedDateMap=()=>-1,DateType=()=>5,
                  NativeFreeTimeDescriptor=()=>descriptor };
                switch((string)row["kind"])
                {
                    case "global-map":input.SelectedDateMap=()=>(short)row["map"];break;
                    case "global-type":input.DateType=()=>(uint)row["type"];break;
                    case "bits":
                        for(var i=0;i<4;i++)state.WriteBitFlag(0x040005fe+(uint)i,((uint)row["mask"]>>i)&1);break;
                    case "cooking-debug":input.CookingDebugOverride=true;break;
                    case "date-result":
                        stats.RecordDateStarted(now.AddHours(-(int)row["hours"]));stats.RecordDateResult((uint)row["evaluation"],false);break;
                    case "free-time":
                        descriptor=new byte[0x27];descriptor[4]=(byte)row["mode"];
                        for(var i=0;i<17;i++)descriptor[5+i]=unchecked((byte)(sbyte)(i%3-1));
                        Copy(descriptor,0x18,0);Copy(descriptor,0x1c,12);Copy(descriptor,0x20,26);
                        descriptor[0x24]=253;descriptor[0x25]=255;break;
                    case "cooking":
                        for(var i=0;i<5;i++)state.WriteU8Flag(0x04000137+(uint)i,(uint)row["values"][i]);break;
                    case "meals":
                        var n=0;foreach(var date in row["dates"])
                        {state.WriteU8Flag(0x0400019b+(uint)n*2,(uint)date[0]);state.WriteU8Flag(0x0400019c+(uint)n*2,(uint)date[1]);n++;}break;
                    case "last-meal":state.WriteU8Flag(0x0400022f,(uint)row["month"]);state.WriteU8Flag(0x04000230,(uint)row["day"]);break;
                }
                Check(new LovePlusLplusFeatureConditions(input),row,ref checks);
            }
            foreach(var row in proof["backgrounds"])
            {
                var input=new LovePlusLplusFeatureConditions.Inputs { State=new ScenarioGameState(),Clock=()=>now,RawBackground=()=>(short)row["raw"] };
                Check(new LovePlusLplusFeatureConditions(input),row,ref checks);
            }
            foreach(var row in proof["gifts"])
            {
                var inventory=LovePlusLoverItemInventory.CreateNew();
                foreach(var item in row["items"])
                {var id=(int)item["id"];inventory.status[id]=(byte)item["status"];inventory.RecordGiven((uint)id,DateTime.Parse((string)item["date"],CultureInfo.InvariantCulture),false);}
                var input=new LovePlusLplusFeatureConditions.Inputs {State=new ScenarioGameState(),Clock=()=>now,
                    ItemMasterPresent=(bool)row["present"],Category6Present=(bool)row["child"],Inventory=inventory};
                if(!new LovePlusLplusFeatureConditions(input).TryEvaluate(232,(uint)row["argument"],0,(short)row["operand"],out var actual) || actual!=(bool)row["result"])
                    throw new InvalidOperationException("Original backend gift condition differs: "+row);
                checks++;
            }
            foreach(var row in proof["closure"])
            {
                var input=new LovePlusLplusFeatureConditions.Inputs {State=new ScenarioGameState(),Clock=()=>now};
                switch((string)row["kind"])
                {
                    case "weather":input.Weather=()=>(uint)row["weather"];break;
                    case "relationship-type":
                        input.RelationshipPresent=(bool)row["present"];
                        if(input.RelationshipPresent==true)
                        {
                            var progression=new LovePlusProgressionState();
                            for(uint g=0;g<3;g++)if((int)row["types"][(int)g]>=0)progression.Relationship(g).SetCharacterType((int)row["types"][(int)g]);
                            var snapshot=Lover((int)row["girl"],0).CaptureSnapshot();snapshot.native_mode=(int)row["mode"];snapshot.shared.character_type=(int)row["lover"];
                            var actual=LovePlusLoverModeState.FromSnapshot(snapshot);
                            typeof(LovePlusProgressionState).GetProperty("LoverMode").SetValue(progression,actual);
                            input.Progression=progression;input.Lover=actual;
                        }
                        break;
                    case "calendar30":
                        var at=DateTime.Parse((string)row["clock"],CultureInfo.InvariantCulture);input.Clock=()=>at;
                        input.Calendar=new LovePlusLoverCalendar(new LovePlusPlayerProfile("Player","Player","Player","Player",2,29),new DateTime(2012,9,5,(int)row["anniversaryHour"],0,0),(int)row["girl"]);
                        break;
                    case "actual-null-backend": case "hardware-month":
                        var state=new ScenarioGameState();var p=new LovePlusProgressionState();
                        var predicate=(LovePlusFriendConditionPredicate)Activator.CreateInstance(typeof(LovePlusFriendConditionPredicate),BindingFlags.Instance|BindingFlags.NonPublic,
                            null,new object[]{(ushort)0,(short)row["selector"],(short)row["operand"],(uint)row["argument"],0u},null);
                        var context=new LovePlusLplusKeywordConditionContext(state,p,new LovePlusPlayerProfile("Player","Player","Player","Player",2,29),null,now,255,LovePlusLplusSharedState.NativeConstructor(),
                            new LovePlusLplusKeywordConditionContext.Inputs {HardwareClock=()=>DateTime.Parse((string)row["hardware"],CultureInfo.InvariantCulture)});
                        if(context.Evaluate(predicate)!=(bool)row["result"])throw new InvalidOperationException("Actual backend10/4 or47 hardware branch differs: "+row);
                        checks++;continue;
                }
                Check(new LovePlusLplusFeatureConditions(input),row,ref checks);
            }
            foreach(var selector in new short[]{49,55,62,153,161,164,232})
            {
                var input=new LovePlusLplusFeatureConditions.Inputs {State=new ScenarioGameState(),Clock=()=>now,
                    StatisticsPresent=true,ItemMasterPresent=true,Category6Present=true};
                var features=new LovePlusLplusFeatureConditions(input);var rejected=false;
                try { features.TryEvaluate(selector,0,0,0,out _); } catch(NotSupportedException) { rejected=true; }
                if(!rejected)throw new InvalidOperationException("Unknown feature source was treated as native NULL/false: "+selector);
                checks++;
            }
            return "LOVEPLUS_LPLUS_FEATURE_CONDITIONS_OK checks="+checks;
        }
        private static void Check(LovePlusLplusFeatureConditions features,JToken row,ref int checks)
        {
            if(!features.TryEvaluate((short)row["selector"],(uint)row["argument"],(uint)row["auxiliary"],(short)row["operand"],out var actual) || actual!=(bool)row["result"])
                throw new InvalidOperationException("Original3f1d9c/405b50/40625c/4061ec feature condition differs: "+row+" actual="+actual);
            checks++;
        }
        private static void Copy(byte[] bytes,int offset,uint value)=>Array.Copy(BitConverter.GetBytes(value),0,bytes,offset,4);
        private static LovePlusLoverModeState Lover(int girl,ushort days)=>LovePlusLoverModeState.FromSnapshot(new LovePlusLoverModeSnapshot
        {
            availability=1,native_mode=2,girl_id=girl,relationship_started_date="2026-11-15",last_update_date="2026-11-15",
            shared=new LovePlusLoverTransitionSource {character_type=1},counters=new byte[LovePlusLoverModeState.CounterCount],
            feeling=128,feeling_previous=128,friendship=0,elapsed_counter=days,appearance=LovePlusLoverAppearanceState.CreateNew(),fashion_relationship=LovePlusLoverFashionRelationship.CreateNew()
        });
    }
}
