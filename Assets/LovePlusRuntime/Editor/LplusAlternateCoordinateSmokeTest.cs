using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusAlternateCoordinateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Debug.Log("LOVEPLUS_LPLUS_ALTERNATE_COORDINATE_OK:"+RunChecks());
        }

        public static int RunChecks(string root=null,string proofPath=null)
        {
            root=root??Directory.GetCurrentDirectory();
            LovePlusNativeFriendPrelude.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeFriendPrelude.json")));
            LovePlusLoverDateAccessories.PrepareResourceData(File.ReadAllText(Path.Combine(root,"unity-assets/bootstrap/LovePlusDemo/NativeCoordinateMetadata.json")));
            var document=JObject.Parse(File.ReadAllText(proofPath??Path.Combine(root,"tools/data/lplus_alternate_coordinate_native.json")));
            var count=0;
            foreach(var row in document["selection"])
            {
                var label="category13 select "+count+" girl="+row["girl"]+" date="+row["date"]+" hour="+row["hour"];
                var owner=LovePlusLoverAppearanceState.CreateNew();var data=row["inputs"];
                owner.flags_20c=(uint)data["flags"];
                var unlock=(ulong)data["unlock"];
                owner.clothing_unlock_2bc=new[]{(uint)unlock,(uint)(unlock>>32)};
                owner.clothing_seen_298=data["seen"].ToObject<uint[]>();
                var history=History(row["history"]);var draws=(JArray)row["draws"];var at=0;
                var selected=LovePlusLplusAlternateCoordinate.Select((uint)row["girl"],Clock(row),owner,history,
                    id=>Owns(data,id),bound=>Draw(draws,ref at,bound,label),()=> (uint)data["eventMask"],(bool)data["specialAvailable"]);
                Need(selected.Selector==(int)row["selected"] && selected.Variant==(byte)row["chosen"][1],label+" selected variant differs");
                CheckHistory(history,row["historyAfter"],label);
                Need(at==draws.Count,label+" skipped RNG");count++;
            }
            foreach(var row in document["coordinates"])
            {
                var label="category13 coordinate "+count+" girl="+row["girl"]+" date="+row["date"];
                var owner=row["appearance"].ToObject<LovePlusLoverAppearanceState>();owner.casual_descriptor_0c=Descriptor(row["saved"]);
                var relationship=row["relationship"].ToObject<LovePlusLoverFashionRelationship>();
                var history=History(row["history"]);history.Casual=Descriptor(row["previousCasual"]);history.Temporary=Descriptor(row["previousTemporary"]);
                var ownerBefore=JObject.FromObject(owner);var relationBefore=JObject.FromObject(relationship);
                var data=row["inputs"];var draws=(JArray)row["draws"];var at=0;var state=new ScenarioGameState();
                state.WriteU8Flag(0x0400083c,(byte)((bool?)row["specialRestore"]==true?1:0));
                var prepared=LovePlusLplusAlternateCoordinate.Prepare(new LovePlusLplusAlternateCoordinate.Inputs {
                    Girl=(uint)row["girl"],Clock=Clock(row),Personality=(int)row["personality"],Feeling=(int)row["feeling"],
                    Charm=(int)row["charm"],Equipment=(byte?)row["equipment"]??1,ActivityMode=(byte)row["mode"],Owner=owner,Relationship=relationship,History=history,State=state,
                    SuntanOverride=(sbyte?)row["suntanOverride"]??-1,OverrideStrength=(byte?)row["overrideStrength"]??0,
                    OwnsItem=id=>Owns(data,id),OwnsSpecialItem=id=>false,NextRandom=bound=>Draw(draws,ref at,bound,label),
                    ReadEventMask=()=> (uint)data["eventMask"],SpecialContentAvailable=(bool)data["specialAvailable"],SpecialEvent=(bool)row["specialEvent"]
                });
                Need(at==draws.Count,label+" skipped RNG "+at+"/"+draws.Count);
                Check(prepared.Fashion,row["fashion"],label+" raw Fashion");
                Check(prepared.Casual,row["casualAfter"],label+" saved casual");
                Need(prepared.BodyStyle==(int)row["expected"]["body_type"],label+" Fashion body style actual="+prepared.BodyStyle+" expected="+row["expected"]["body_type"]);
                CheckHistory(prepared.History,row["historyAfter"],label);
                Need(JToken.DeepEquals(ownerBefore,JObject.FromObject(owner)) && JToken.DeepEquals(relationBefore,JObject.FromObject(relationship)),label+" mutated source owners");
                Need(JToken.DeepEquals(relationBefore,JObject.FromObject(prepared.Relationship)),label+" relationship changed");
                var after=JObject.FromObject(prepared.Owner);
                foreach(var field in ((JObject)row["after"]).Properties())
                    Need(JToken.DeepEquals(after[field.Name],field.Value),label+" owner "+field.Name+" actual="+after[field.Name]+" expected="+field.Value);
                Need((prepared.Temporary==null)==(row["expected"]["temporary"].Type==JTokenType.Null),label+" invented temporary descriptor");
                count++;
            }
            var calls=0;var missing=LovePlusLoverAppearanceState.CreateNew();var oldHistory=new LovePlusCoordinateHistory();
            try {LovePlusLplusAlternateCoordinate.Select(0,new DateTime(2026,7,15),missing,oldHistory,_=>false,_=>{calls++;return 0;},()=>0,null);throw new InvalidOperationException("Unknown availability was accepted.");}
            catch(NotSupportedException) {Need(calls==0&&oldHistory.RecentSelectors[0]==-1,"Unknown producer changed RNG/history");count++;}
            try {LovePlusLplusAlternateCoordinate.Select(0,new DateTime(2026,7,15),missing,oldHistory,_=>false,_=>{calls++;return 0;},()=>throw new NotSupportedException("Unknown SpecialItem owner"),false);throw new InvalidOperationException("Unknown mask was accepted.");}
            catch(NotSupportedException) {Need(calls==0&&oldHistory.RecentSelectors[0]==-1,"Unknown event owner changed RNG/history");count++;}
            try {LovePlusLplusAlternateCoordinate.Prepare(new LovePlusLplusAlternateCoordinate.Inputs {
                Girl=0,Clock=new DateTime(2026,7,15),Owner=missing,Relationship=new LovePlusLoverFashionRelationship(),History=oldHistory,
                OwnsItem=_=>false,OwnsSpecialItem=_=>false,NextRandom=_=>{calls++;return 0;},ReadEventMask=()=>0,
                SpecialContentAvailable=false,SpecialEvent=true,State=null
            });throw new InvalidOperationException("Unknown special-event U8 owner was accepted.");}
            catch(NotSupportedException) {Need(calls==0&&oldHistory.RecentSelectors[0]==-1,"Unknown U8 owner changed RNG/history");count++;}
            return count;
        }

        private static DateTime Clock(JToken row)=>DateTime.Parse((string)row["date"]).AddHours((int)row["hour"]);
        private static bool Owns(JToken data,int id)=>data["inventory"].Type==JTokenType.Null || data["inventory"].Values<int>().Contains(id);
        private static uint Draw(JArray draws,ref int at,uint bound,string label)
        {
            Need(at<draws.Count && (uint)draws[at][0]==bound,label+" RNG "+at+" bound="+bound+" expected="+draws.ElementAtOrDefault(at));
            return (uint)draws[at++][1];
        }
        private static LovePlusCoordinateHistory History(JToken rows)
        {
            var result=new LovePlusCoordinateHistory();
            for(var i=0;i<3;i++){result.RecentSelectors[i]=(int)rows[i][0];result.RecentVariants[i]=(uint)rows[i][1];}return result;
        }
        private static void CheckHistory(LovePlusCoordinateHistory history,JToken expected,string label)
        {
            for(var i=0;i<3;i++)Need(history.RecentSelectors[i]==(int)expected[i][0]&&history.RecentVariants[i]==(uint)expected[i][1],label+" recent history "+i);
        }
        private static LovePlusCoordinateAppearance Descriptor(JToken source)
        {
            if(source==null||source.Type==JTokenType.Null)return null;
            var result=new LovePlusCoordinateAppearance();
            for(var i=0;i<4;i++){result.Cloth[i]=(int)source["cloth"][i][0];result.Variants[i]=(uint)source["cloth"][i][1];}
            result.Items=source["items"].ToObject<int[]>();result.GeneratedItems=source["generated_items"].ToObject<int[]>();
            result.Hair=(int)source["hair"];result.HairVariant=unchecked((ushort)((int?)source["hair_variant"]??0));result.Color=source["color"].ToObject<uint[]>();
            if(source["suntan"]!=null){result.SuntanMode=(int)source["suntan"][0];result.SuntanStrength=(uint)source["suntan"][1];}
            result.ColorKind=(byte?)source["color_kind"]??0;return result;
        }
        private static void Check(LovePlusCoordinateAppearance actual,JToken source,string label)
        {
            var expected=Descriptor(source);Need(actual!=null&&expected!=null,label+" missing descriptor");
            Need(actual.Cloth.SequenceEqual(expected.Cloth)&&actual.Variants.SequenceEqual(expected.Variants),label+" clothing actual="+string.Join(",",actual.Cloth)+" expected="+string.Join(",",expected.Cloth));
            Need(actual.Items.SequenceEqual(expected.Items),label+" items actual="+string.Join(",",actual.Items)+" expected="+string.Join(",",expected.Items));
            Need(actual.GeneratedItems.SequenceEqual(expected.GeneratedItems),label+" generated items actual="+string.Join(",",actual.GeneratedItems)+" expected="+string.Join(",",expected.GeneratedItems));
            Need(actual.Hair==expected.Hair&&actual.Color.SequenceEqual(expected.Color),label+" hair/color actual="+actual.Hair+" expected="+expected.Hair);
            if(source["suntan"]!=null)Need(actual.SuntanMode==expected.SuntanMode&&actual.SuntanStrength==expected.SuntanStrength&&actual.ColorKind==expected.ColorKind&&actual.HairVariant==expected.HairVariant,label+" descriptor scalars");
        }
        private static void Need(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    }
}
