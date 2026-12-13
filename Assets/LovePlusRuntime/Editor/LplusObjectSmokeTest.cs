using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEditor;

namespace LovePlus.Runtime.Editor
{
    public static class LplusObjectSmokeTest
    {
        [MenuItem("LovePlus/Tests/Standalone Lplus Object Candidates")]
        public static void Run()
        {
            var fixture=JObject.Parse(File.ReadAllText("tools/data/lplus_object_native.json"));var count=0;
            foreach(var token in fixture["cases"])
            {
                var row=(JArray)token;var girl=(int)row[0];var activity=(int)row[1];
                var clock=new DateTime(2026,10,(int)row[2],(int)row[3],17,43);
                var eligible=Enumerable.Range(0,79).Where(i=>(int)row[5]==0||i%2==0).Select(i=>(ushort)i).ToArray();
                var actual=LovePlusLplusObjectSelector.Candidates(girl,activity,clock,clock,false,(int)row[4],eligible,_=>null);
                var expected=((JArray)row[6]).Select(value=>(ushort)value).ToArray();
                if(!actual.SequenceEqual(expected))throw new InvalidOperationException("Original1f1bd8 candidate mismatch at "+count+": "+string.Join(",",actual)+" != "+string.Join(",",expected));
                count++;
            }
            var state=new ScenarioGameState();LovePlusLplusHomeSession.InitializeNewSave(state);
            var at=new DateTime(2026,10,25,12,0,0);LovePlusLplusHomeSession.RecordObjectStarted(state,at);
            if(LovePlusLplusHomeSession.LastObjectTime(state)!=at)throw new InvalidOperationException("Original object cooldown roundtrip failed.");
            var called=false;
            var selected=LovePlusLplusObjectSelector.Select(0,1,at.AddSeconds(599),at,false,4,at,
                Enumerable.Range(0,79).Select(i=>(ushort)i).ToArray(),_=>null,_=>{called=true;return 0;});
            if(called||selected!=null)throw new InvalidOperationException("Original cooldown consumed RNG.");
            UnityEngine.Debug.Log("LOVEPLUS_LPLUS_OBJECT_SMOKE_OK: "+count);
        }
    }
}
