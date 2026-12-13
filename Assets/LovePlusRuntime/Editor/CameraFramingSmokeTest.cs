using System;
using System.IO;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class CameraFramingSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..")));
            UnityEngine.Debug.Log("LOVEPLUS_CAMERA_FRAMING_OK: original pose descriptors and camera frames.");
        }

        public static void RunAll(string root)
        {
            VerifyPlacement(root);
            var data=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_framing_native.json")));
            foreach(var row in data["rows"])
            {
                if((int)row["pose"]>=8)continue;
                var owner=LovePlusPhotographyFraming.For((int)row["girl"],(int)row["pose"]);
                Check(owner.Target,row["target"]);Check(owner.BackgroundOffset,row["model_offset"]);
                if(owner.Yaw!=(int)row["yaw"]||owner.Distance!=(float)row["distance"])throw new Exception("181ee4 descriptor differs.");
                var position=data["initial_position"].ToObject<float[]>();var target=data["initial_target"].ToObject<float[]>();
                foreach(var frame in row["frames"])
                {
                    owner.Advance(position,target,out var actualPosition,out var actualTarget);
                    Check(position,frame["base_position"]);Check(target,frame["base_target"]);
                    Check(actualPosition,frame["position"]);Check(actualTarget,frame["target"]);
                }
            }
        }
        private static void VerifyPlacement(string root)
        {
            var data=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_placement_native.json")));
            foreach(var row in data["rows"])
            {
                var owner=LovePlusPhotographyFraming.For((int)row["girl"],(int)row["pose"]);
                for(var slot=0;slot<4;slot++)
                    Check(((int)row["background_mask"]&(1<<slot))!=0?owner.BackgroundOffset:new[]{11f,22f,33f},row["background_positions"][slot]);
                for(var slot=0;slot<2;slot++)
                {
                    var expected=new[]{7f,8f,9f,10f,((int)row["actor_mask"]&(1<<slot))!=0?owner.ActorYawRadians:11f,12f};
                    Check(expected,row["actor_transforms"][slot]);
                }
            }
        }
        private static void Check(float[] actual,JToken expected)
        {
            for(var i=0;i<actual.Length;i++)if(Math.Abs(actual[i]-(float)expected[i])>.0001f)
                throw new Exception("Original162414 differs: "+actual[i]+" / "+expected[i]);
        }
    }
}
