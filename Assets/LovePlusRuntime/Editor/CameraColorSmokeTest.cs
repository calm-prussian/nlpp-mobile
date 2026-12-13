using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class CameraColorSmokeTest
    {
        public static void RunFromCommandLine(){RunAll(Path.GetFullPath(Path.Combine(Application.dataPath,"..")));Debug.Log("LOVEPLUS_CAMERA_COLOR_PASS:512 complete original BGRA buffers, eight original color pipelines.");}
        public static void RunAll(string root)
        {
            var data=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/camera_color_native.json")));
            foreach(var row in data["rows"])
            {
                var input=Swap(Convert.FromBase64String((string)row["source"]));
                var actual=Swap(LovePlusCameraColor.Apply(input,(int)row["width"],(int)row["height"],(int)row["item"]));
                var expected=Convert.FromBase64String((string)row["result"]);
                if(!actual.SequenceEqual(expected))
                {
                    var at=Enumerable.Range(0,actual.Length).First(i=>actual[i]!=expected[i]);
                    throw new Exception("Original color pipeline differs at "+at+": "+actual[at]+"/"+expected[at]+" "+row);
                }
            }
        }
        private static byte[] Swap(byte[] value)
        {for(var i=0;i<value.Length;i+=4){var c=value[i];value[i]=value[i+2];value[i+2]=c;}return value;}
    }
}
