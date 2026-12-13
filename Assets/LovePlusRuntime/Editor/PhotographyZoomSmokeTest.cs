using System;
using System.IO;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class PhotographyZoomSmokeTest
    {
        public static void RunFromCommandLine()=>RunAll(Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath,"..")));
        public static void RunAll(string root)
        {
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/photography_zoom_native.json")));
            var count=0;
            foreach(var row in doc["rows"])
            {
                var zoom=new LovePlusPhotographyZoom((int)row["grade"],(int)row["notice_reduction"]);
                var index=0;
                foreach(var frame in row["frames"])
                {
                    zoom.Advance((float)doc["axes"][index++],(int)row["orientation"],(float)doc["seconds"]);
                    if(zoom.Scale!=(float)frame[0]||zoom.Changed!=((int)frame[1]!=0)||zoom.DetectionLevel!=(int)frame[2]||
                       zoom.ChangeSeconds!=(float)frame[3]||Math.Abs(zoom.Magnification-(float)frame[4])>.00001f||zoom.NoticeTransition!=(int)frame[5])
                        throw new InvalidOperationException("Original optical zoom differs: "+row["grade"]+"/"+row["notice_reduction"]+"/"+index+" expected "+frame);
                    count++;
                }
            }
            UnityEngine.Debug.Log("Photography optical zoom "+count+" original input/notice frames PASS");
        }
    }
}
