#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelStartSmokeTest
    {
        public static int Verify(string root)
        {
            var data=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_travel_native.json")));
            var count=0;
            foreach(var row in (JArray)data["departures"])
            {
                var result=LovePlusLoverTravelStart.EvaluateDeparture(DateTime.Parse((string)row["start"]),
                    (byte)row["status"],DateTime.Parse((string)row["now"]));
                Require(result.CanDepart==(bool)row["can_depart"]&&result.Status==(byte)row["output_status"]&&
                    result.FeelingDelta==((JArray)row["feeling_deltas"]).Select(x=>(int)x).Sum(),"Original travel departure differs.");count++;
            }
            foreach(var row in (JArray)data["replacements"])
            {
                var records=(JArray)row["records"];
                Require(LovePlusLoverTravelStart.SelectRecord(records.Select(x=>(byte)x["status"]).ToArray(),
                    records.Select(x=>(byte)x["flags"]).ToArray(),records.Select(x=>(long)x["stamp"]).ToArray())==(int)row["selected"],
                    "Original travel record replacement differs.");count++;
            }
            foreach(var start in new[]{new DateTime(2026,12,31),new DateTime(2012,2,29),new DateTime(2026,10,25)})
            {
                var days=LovePlusLoverTravelStart.CreateDiaryPlan(start);
                Require(days[0].Date==start&&days[1].Date==start.AddDays(1),"Travel diary crossed a month/year incorrectly.");
                Require(Enumerable.Range(0,4).Select(i=>days[0].Slot(i).category).SequenceEqual(new byte[]{38,39,40,40})&&
                    Enumerable.Range(0,4).Select(i=>days[1].Slot(i).category).SequenceEqual(new byte[]{40,39,39,38}),"Travel diary categories differ.");
                Require(days.All(day=>day.EventCount==0&&Enumerable.Range(0,4).All(i=>day.Slot(i).grade==5&&day.Slot(i).event_index==ushort.MaxValue)),"Travel diary inherited history.");count++;
            }
            return count;
        }
        public static void RunFromCommandLine()=>Debug.Log("LOVER_TRAVEL_START_SMOKE_PASS checks="+Verify(Directory.GetCurrentDirectory()));
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
#endif
