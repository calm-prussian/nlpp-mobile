#if UNITY_EDITOR
using System;
using System.IO;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelDreamLoadingSmokeTest
    {
        public static int Verify(string root)
        {
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_travel_dream_loading_native.json")));
            var count=0;
            foreach(var row in doc["rows"])
            {
                var mode=(int)row["mode"];var main=(uint)row["main"];
                var state=new LovePlusTravelDreamLoadingState { Step=(int)row["step"],MainResource=mode==3?main:0 };
                var calls=new JArray();
                state.Advance((byte)row["scene"],main,()=>mode==1,id=> { calls.Add(new JArray("ready",id));return mode!=2; },(mode&1)!=0,
                    ()=>calls.Add(new JArray("close")),id=>calls.Add(new JArray("request-main",id)),
                    id=>calls.Add(new JArray("release",id)),id=>calls.Add(new JArray("request-aux",id)),
                    ()=>calls.Add(new JArray("0x5a21d0")),()=>calls.Add(new JArray("0x5a2060")),()=>calls.Add(new JArray("0x5a4c6c")));
                if(state.Step!=(int)row["next_step"] || state.State!=(byte)row["next_state"] || state.MainResource!=(uint)row["next_main"] || !JToken.DeepEquals(calls,row["calls"]))
                    throw new InvalidOperationException("Original TripDream resource phase differs: "+row+" actual="+calls);
                count++;
            }
            return count;
        }
        public static void RunFromCommandLine()=>UnityEngine.Debug.Log("TripDream loading native cases="+Verify(Directory.GetCurrentDirectory()));
    }
}
#endif
