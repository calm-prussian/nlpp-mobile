using System;
using System.IO;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class PhotographyLowReturnSmokeTest
    {
        public static void RunFromCommandLine() => RunAll(Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath,"..")));
        public static void RunAll(string root)
        {
            var count=0;
            foreach(var row in JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_low_return_native.json")))["rows"])
            {
                var pose=(int)row["pose"];var mask=(int)row["completion"];
                var state=new LovePlusPhotographyIdle.State
                {
                    NextAction=609+(pose==6?0:1000),BodyState=29,ActionTimer=(float)row["timer"]
                };
                LovePlusPhotographyActionWait.Advance(state,(int)row["girl"],1,pose,2,true,false,(int)row["busy"]!=0,
                    new LovePlusPhotographyActionWait.ModelStatus((mask&1)!=0,(mask&2)!=0,(mask&4)!=0));
                if(state.BodyState!=(int)row["body"]||state.NextAction!=(int)row["next"])
                    throw new InvalidOperationException("Original609 body/continuation differs: "+row+" actual "+state.BodyState+"/"+state.NextAction);
                count++;
            }
            UnityEngine.Debug.Log("Photography low-camera return "+count+" original cases PASS");
        }
    }
}
