using System;using System.IO;using System.Linq;using Newtonsoft.Json.Linq;using LovePlus.Scenario;
namespace LovePlus.Scenario.Editor
{
    public static class PhotographyDistanceSmokeTest
    {
    public static void RunFromCommandLine() => RunAll(Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath,"..")));
    public static void RunAll(string root)
    {
        int count=0;
        foreach(var row in JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_distance_native.json")))["rows"])
        {
            var d=new LovePlusPhotographyDistance((int)row["girl"],(int)row["pose"]);
            if(d.Value!=(float)row["initial"]||d.Minimum!=(float)row["limits"][0]||d.Maximum!=(float)row["limits"][1]||d.Step!=(float)row["limits"][2])throw new Exception("Ctor "+row);
            foreach(var f in row["frames"])
            {
                d.Advance((float)f["axis"],(int)row["orientation"]);
                var position=d.Position(new float[]{13,190,210},new float[]{3,120,10});
                if(d.Value!=(float)f["distance"]||position.Where((value,i)=>Math.Abs(value-(float)f["position"][i])>.0001f).Any())throw new Exception("Input "+row+" actual="+d.Value+" "+string.Join(",",position));
                count++;
            }
        }
        UnityEngine.Debug.Log("Distance "+count+" original frames PASS");
    }
}
}
