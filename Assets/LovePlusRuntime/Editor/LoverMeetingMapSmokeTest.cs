using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverMeetingMapSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            var proof=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_meeting_map_native.json")));
            var count=0;
            foreach(var row in proof["cases"])
            {
                var entry=LovePlusLoverMeetingMap.Entries.SingleOrDefault(e=>e.Area==(int)row["area"]&&e.Index==(int)row["index"]);
                var actual=LovePlusLoverMeetingMap.IsSelectable(entry,(int)row["daykind"],(int)row["band"],(uint)row["weather"],
                    new DateTime(2026,7,25,(int)row["hour"],0,0),2,q=>throw new InvalidOperationException("Unexpected calendar query"));
                if(actual!=((int)row["enabled"]!=0))throw new InvalidOperationException("Original meeting map differs: "+row);
                count++;
            }
            var game=new ScenarioGameState();
            for(var i=0;i<112;i++)game.WriteNativeValue(0xa5f60100u+(uint)i,1u|(10u<<8));
            var monday=new DateTime(2026,7,27,8,0,0);
            Require(LovePlusLoverMeetingMap.Build(game,monday,0,false,_=>false).Select(x=>x.Spot).SequenceEqual(new[]{501,502}),"Weekday morning map differs");
            Require(LovePlusLoverMeetingMap.Build(game,monday.AddHours(4),0,false,_=>false).All(x=>x.Area==5),"Weekday noon escaped school");
            Require(LovePlusLoverMeetingMap.Build(game,monday.AddHours(7),0,false,_=>false).All(x=>x.Area==0),"Weekday afternoon escaped local area");
            Require(LovePlusLoverMeetingMap.Entries.All(e=>!LovePlusLoverMeetingMap.IsSelectable(e,2,2,0,monday,0,_=>false)),"Zero-level places became selectable");
            Debug.Log("LOVEPLUS_LOVER_MEETING_MAP_OK: "+count+" original mode7 daykind/time/weather/map rows.");
        }
        private static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    }
}
