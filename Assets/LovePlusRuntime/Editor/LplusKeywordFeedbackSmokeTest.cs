using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusKeywordFeedbackSmokeTest
    {
        public static void RunFromCommandLine()=>Debug.Log(RunChecks());
        public static string RunChecks()
        {
            var document=JObject.Parse(File.ReadAllText("tools/data/lplus_keyword_feedback_native.json"));var checks=0;
            var now=DateTime.Parse((string)document["clock"],CultureInfo.InvariantCulture);
            foreach(var row in document["rows"])
            {
                var before=row["before"];var expected=row["after"];
                var appearance=LovePlusLoverAppearanceState.CreateNew();
                appearance.style_263=(sbyte)row["style"];appearance.preference_264=(sbyte)before["preference"];
                appearance.style_score_265=(byte)before["scores"][0];appearance.style_score_266=(byte)before["scores"][1];appearance.style_score_267=(byte)before["scores"][2];
                appearance.hair_210=1;appearance.hair_212=3;appearance.hair_preferences_215=before["hair"].ToObject<sbyte[]>();
                var relation=LovePlusLoverFashionRelationship.CreateNew();relation.flags_84=before["flags"].ToObject<sbyte[]>();
                var lover=LovePlusLoverModeState.FromSnapshot(new LovePlusLoverModeSnapshot
                {
                    availability=1,native_mode=2,girl_id=(int)row["girl"],relationship_started_date="2026-11-15",last_update_date="2026-11-15",
                    shared=new LovePlusLoverTransitionSource {character_type=1},counters=new byte[LovePlusLoverModeState.CounterCount],
                    feeling=(int)row["feeling"],feeling_previous=77,friendship=0,elapsed_counter=0,appearance=appearance,fashion_relationship=relation
                });
                var shared=LovePlusLplusSharedState.FromNativePayload(Hex((string)before["shared"]));
                var active=LovePlusPlayerActiveState.Restore(new LovePlusPlayerActiveSnapshot {current=25,base_maximum=30,relationship_bonus=5,daily_bonus=1});
                long start=(long)before["context"]["start"],last=(long)before["context"]["last"];
                byte count=(byte)before["context"]["count"],kind=(byte)before["context"]["kind"],change=0,dirty=0;
                var draws=new List<int>();
                using var tools=new LovePlusLplusTimeTools(shared,()=>now,()=>1);
                var feedback=new LovePlusLplusKeywordFeedback(new LovePlusLplusKeywordFeedback.Inputs
                {
                    Shared=shared,TimeTools=tools,Lover=lover,ActivePresent=(bool)row["player"],Active=(bool)row["player"] ? active : null,Clock=()=>now,
                    NextRandom=bound=>{draws.Add(bound);return (int)row["draw"];},
                    SetInteractionStarted=value=>start=value.HasValue ? LovePlusLplusSharedState.NativeMilliseconds(value.Value) : 0,
                    SetLastInteraction=value=>last=LovePlusLplusSharedState.NativeMilliseconds(value),
                    AddResponseCount=value=>count=unchecked((byte)(count+value)),ClearResponseCount=()=>count=0,
                    SetFeedbackKind=value=>kind=value,RequestContextChange=()=>{change=1;dirty=1;}
                });
                feedback.Apply((short)row["type"],(short)row["value"]);
                var actual=new JObject
                {
                    ["shared"]=BitConverter.ToString(shared.ToNativePayload()).Replace("-","").ToLowerInvariant(),
                    ["active"]=active.Current,["feeling"]=new JArray(lover.Feeling,lover.PreviousFeeling),
                    ["flags"]=new JArray(lover.FashionRelationship.flags_84.Select(value=>(int)value)),["preference"]=lover.Appearance.preference_264.Value,
                    ["scores"]=new JArray(lover.Appearance.style_score_265,lover.Appearance.style_score_266,lover.Appearance.style_score_267),
                    ["hair"]=new JArray(lover.Appearance.hair_preferences_215.Select(value=>(int)value)),
                    ["context"]=new JObject { ["start"]=start,["last"]=last,["count"]=count,["kind"]=kind,["change"]=new JArray(change,dirty) },
                    ["rng"]=new JArray(draws)
                };
                checks++;
                if(!JToken.DeepEquals(actual,expected))throw new InvalidOperationException("Original1f9ea8 feedback differs type="+row["type"]+" value="+row["value"]+" girl="+row["girl"]+" expected="+expected+" actual="+actual);
            }
            var unknown = new LovePlusLplusKeywordFeedback(new LovePlusLplusKeywordFeedback.Inputs
            { Shared=LovePlusLplusSharedState.NativeConstructor(),Clock=()=>now });
            bool rejected=false;
            try { unknown.Apply(1,1); } catch(NotSupportedException) { rejected=true; }
            if(!rejected)throw new InvalidOperationException("Unknown Player presence was treated as original NULL.");
            checks++;
            return "LOVEPLUS_LPLUS_KEYWORD_FEEDBACK_OK checks="+checks;
        }
        private static byte[] Hex(string value)=>Enumerable.Range(0,value.Length/2).Select(i=>Convert.ToByte(value.Substring(i*2,2),16)).ToArray();
    }
}
