using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelInputSmokeTest
    {
        public static int Verify(string root)
        {
            var doc=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_travel_input_native.json")));
            var checks=0;
            foreach(var row in doc["rows"])
            {
                var recorder=new LovePlusLoverTravelInputRecorder();
                for(byte i=0;i<(int)row["count"];i++)recorder.RecordByte(i);
                if((bool)row["word"])recorder.RecordWord((ushort)(uint)row["value"]);
                else recorder.RecordByte(unchecked((byte)(uint)row["value"]));
                if(!recorder.Capture().SequenceEqual(row["after"].ToObject<byte[]>()))
                    throw new InvalidOperationException("Trip input recorder differs from original byte/partial-word boundary.");
                var copy=recorder.Capture();if(copy.Length>0)copy[0]=255;
                if(!recorder.Capture().SequenceEqual(row["after"].ToObject<byte[]>()))throw new InvalidOperationException("Trip input snapshot aliases its owner.");
                recorder.Clear();recorder.RecordBoolean(true);recorder.RecordBoolean(false);
                if(!recorder.Capture().SequenceEqual(new byte[]{1,0}))throw new InvalidOperationException("Trip boolean input did not retain native byte encoding.");
                checks++;
            }
            return checks;
        }
        public static void RunFromCommandLine()=>Debug.Log("TRAVEL_INPUT_SMOKE_PASS checks="+Verify(Directory.GetCurrentDirectory()));
    }
}
