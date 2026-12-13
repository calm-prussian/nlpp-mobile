using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LplusPresentationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture=JObject.Parse(File.ReadAllText("tools/data/lplus_presentation_native.json"));var count=0;
            foreach(var row in fixture["cases"])
            {
                var girl=(int)row[0];var activity=(sbyte)row[1];var selected=(int)row[2];
                var result=LovePlusLplusPresentation.SelectMotion(girl,activity,max=>selected);
                if(result.Row!=(int)row[3]||result.NativeMotion!=(int)row[4]||result.DurationSeconds!=(int)row[5]||
                    LovePlusLplusPresentation.Camera(girl,activity,0)!=(int)row[6])throw new InvalidOperationException("L+ presentation native row "+count);
                count++;
            }
            foreach(var row in fixture["advances"])
            {
                var current=LovePlusLplusPresentation.SelectMotion((int)row[0],(sbyte)row[1],_ => (int)row[2]);
                var next=LovePlusLplusPresentation.Advance(current,_ => 0);
                if(next.Row!=(int)row[3]||next.NativeMotion!=(int)row[4])throw new InvalidOperationException("L+ actual motion continuation mismatch.");
            }
            foreach(var row in fixture["faces"])
            {
                LovePlusLplusPresentation.Motion expression=null;
                for(sbyte activity=1;activity<27&&expression==null;activity++)
                {
                    var candidate=LovePlusLplusPresentation.SelectMotion(0,activity,_=>0);
                    if(candidate.ExpressionIndex==2)expression=candidate;
                }
                if(expression==null||LovePlusLplusPresentation.SelectFace(expression,(int)row[0],_ => (int)row[1])!=(uint)row[2])
                    throw new InvalidOperationException("L+ actual expression mismatch.");
            }
            if(count!=1044)throw new InvalidOperationException("Incomplete L+ presentation fixture");
            Debug.Log("LOVEPLUS_LPLUS_PRESENTATION_OK: "+count);
        }
    }
}
