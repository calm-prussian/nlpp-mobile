using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverInvitationSuggestionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,"../tools/data/lover_invitation_suggestion_native.json")));
            foreach (var row in document["rows"])
            {
                var input=row["inputs"];var state=new ScenarioGameState();
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                var p=new LovePlusProgressionState();var girl=(int?)input["girl"]??0;
                p.Relationship((uint)girl).SetCharacterType(girl==1?1:0);
                p.LoverMode.CompleteConfession(girl,p.Relationship((uint)girl),p.Calendar.OriginalDate);
                p.LoverMode.ApplyClockFeeling((int?)input["feeling"]??240);
                if ((bool?)input["all_open"]==true)
                    for(uint i=0;i<112;i++)state.WriteNativeValue(0xa5f60100+i,1u|(50u<<8));
                if(input["history"]!=null)
                    for(var i=0;i<input["history"].Count();i++)
                        state.WriteNativeValue(LovePlusLoverStatisticsState.DateLocationKnownMaskKey+1u+(uint)i*4u,
                            unchecked((ushort)(short)input["history"][i]));
                var now=new DateTime(2024,(int?)input["month"]??4,15,(int?)input["hour"]??18,0,0);
                var draws=new List<uint>();
                var actual=LovePlusLoverInvitationSuggestion.Select(state,p.LoverMode,now,now.AddDays(7),60,
                    (int?)input["excluded"]??-1,(int?)input["category"]??0,false,
                    (date,query)=>query==((int?)input["query"]??0),false,
                    upper=>{draws.Add(upper);return ((uint?)input["roll"]??0)%upper;});
                if(actual!=(int)row["result"]||!draws.SequenceEqual(row["draws"].Values<uint>()))
                    throw new InvalidOperationException("Original suggestion differs: "+row+" actual="+actual+" draws="+string.Join(",",draws));
            }
            Debug.Log("LOVEPLUS_LOVER_INVITATION_SUGGESTION_OK: "+document["rows"].Count()+" full5d2bb4 preference/history/Mood cases.");
        }
    }
}
