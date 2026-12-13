using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class CameraToneSmokeTest
    {
        public static void RunFromCommandLine(){RunAll(Path.GetFullPath(Path.Combine(Application.dataPath,"..")));Debug.Log("LOVEPLUS_CAMERA_TONE_PASS:256 complete original BGRA buffers, contrast+4 tones.");}
        public static void RunAll(string root)
        {
            var data=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/camera_tone_native.json")));
            foreach(var row in data["rows"])
            {
                var input=Swap(Convert.FromBase64String((string)row["source"]));
                var adjusted=Swap((byte[])typeof(LovePlusCameraTone).GetMethod("Adjust",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)
                    .Invoke(null,new object[]{input,(int)row["width"],(int)row["height"],(int)row["item"]}));
                if(!adjusted.SequenceEqual(Convert.FromBase64String((string)row["adjusted"])))
                    throw new Exception("Original exposure intermediate differs: "+Convert.ToBase64String(adjusted)+" "+row);
                var actual=Swap(LovePlusCameraTone.Apply(input,(int)row["width"],(int)row["height"],(int)row["item"]));
                var expected=Convert.FromBase64String((string)row["result"]);
                if(!actual.SequenceEqual(expected))
                {
                    var at=Enumerable.Range(0,actual.Length).First(i=>actual[i]!=expected[i]);
                    throw new Exception("Original tone differs at "+at+": "+actual[at]+"/"+expected[at]+" "+row);
                }
            }
        }
        private static byte[] Swap(byte[] value)
        {for(var i=0;i<value.Length;i+=4){var c=value[i];value[i]=value[i+2];value[i+2]=c;}return value;}
    }
}
