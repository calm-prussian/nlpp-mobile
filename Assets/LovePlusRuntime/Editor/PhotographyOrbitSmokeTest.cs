using System;
using System.IO;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class PhotographyOrbitSmokeTest
    {
        public static void RunFromCommandLine() => RunAll(Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath,"..")));
        public static void RunAll(string root)
        {
            var count=0;
            foreach(var row in JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_orbit_native.json")))["rows"])
            {
                var orbit=new LovePlusPhotographyOrbit((int)row["girl"],(int)row["pose"]);
                foreach(var frame in row["frames"])
                {
                    orbit.Advance((float)frame["pitch"],(float)frame["yaw"],(float)row["distance"]);
                    for(var i=0;i<3;i++)
                    {
                        Check(orbit.Position[i],(float)frame["position"][i],.0001f,"position",count);
                        Check(orbit.Target[i],(float)frame["target"][i],.0001f,"target",count);
                        Check(orbit.Up[i],(float)frame["up"][i],.000001f,"up",count);
                        Check(orbit.Angles[i],(float)frame["angles"][i],.000001f,"angles",count);
                    }
                    count++;
                }
            }
            UnityEngine.Debug.Log("PhotographyOrbit "+count+" actual162934->164488 frames PASS");
        }
        private static void Check(float actual,float expected,float tolerance,string name,int frame)
        {
            if(float.IsNaN(actual)||Math.Abs(actual-expected)>tolerance)
                throw new InvalidOperationException("Original164488 "+name+" frame"+frame+" actual="+actual+" expected="+expected);
        }
    }
}
