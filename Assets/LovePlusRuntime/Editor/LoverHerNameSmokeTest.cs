using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverHerNameSmokeTest
    {
        [MenuItem("LovePlus/Tests/Lover Her Name")]
        public static void RunFromCommandLine()
        {
            var doc=JObject.Parse(File.ReadAllText("tools/data/lover_her_name_native.json"));var checks=0;
            foreach(var row in doc["candidates"])
            {
                uint rng=(uint)row["seed"];var draws=new System.Collections.Generic.List<uint>();
                Func<uint,uint> random=bound=>{draws.Add(bound);rng=unchecked(rng*1664525+1013904223);return bound==0?0:rng%bound;};
                var count=(int)row["count"];var flag=(int)row["flag"];
                var actual=LovePlusLoverHerNameSession.BuildCandidates((int)row["girl"],(byte)row["current"],i=>i<2||(i<6?count>=3:flag!=0),random);
                Require(actual.Select(x=>(int)x).SequenceEqual(row["candidates"].Select(x=>(int)x)),"candidate differs "+row);
                Require(draws.SequenceEqual(row["draws"].Select(x=>(uint)x))&&rng==(uint)row["rng"],"candidate RNG differs");checks++;
            }
            foreach(var row in doc["decisions"])
            {
                var count=(int)row["count"];var flag=(int)row["flag"];
                var actual=LovePlusLoverHerNameSession.Evaluate((int)row["girl"],(uint)row["name"],(int)row["feeling"],(int)row["level"],(int)row["hearts"],i=>i<2||(i<6?count>=3:flag!=0));
                Require(actual==(int)row["result"],"acceptance differs "+row);checks++;
            }
            Debug.Log("LOVEPLUS_HER_NAME_OK: "+checks+" original candidate/RNG/acceptance cases.");
        }
        private static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    }
}
