using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusSceneObjectsSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_LPLUS_SCENE_OBJECTS_OK: " + Verify(Directory.GetCurrentDirectory()));
        public static int Verify(string root)
        {
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lplus_scene_objects_native.json")));
            foreach(var row in doc["resources"])
                if(LovePlusLplusSceneObjects.Resource((uint)row[0])!=(uint)row[1])throw new InvalidOperationException("Original1f4030 object differs: "+row);
            foreach (var row in doc["script_resources"])
                if (LovePlusLplusSceneObjects.ScriptResource((uint)row[0]) != (uint)row[1])
                    throw new InvalidOperationException("Original1f6bfc script object differs: " + row);
            for(var girl=0;girl<3;girl++)
                if(!LovePlusLplusSceneObjects.PositionCentimeters(girl).SequenceEqual(doc["positions"][girl].ToObject<float[]>()))
                    throw new InvalidOperationException("Original754d74 object position differs.");
            return doc["resources"].Count() + doc["script_resources"].Count() + 3;
        }
    }
}
