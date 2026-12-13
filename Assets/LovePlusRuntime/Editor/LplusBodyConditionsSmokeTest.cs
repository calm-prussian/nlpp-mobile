using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusBodyConditionsSmokeTest
    {
        public static void RunFromCommandLine()=>Debug.Log(RunChecks());
        public static string RunChecks()
        {
            var proof=JObject.Parse(File.ReadAllText("tools/data/lplus_body_native.json"));
            //Exact original ordered FSP bytes, also checked against the actual
            //FullContent NativeCloth catalog by the native audit's --fashion.
            var document=new LovePlusFashionDocument {schema=LovePlusFashionDocument.Schema,
                characters=proof["characters"].ToObject<LovePlusFashionCharacterData[]>()};
            var checks=0;
            foreach(var row in proof["normalizations"])
            {
                var actual=LovePlusLplusBodyRules.ResolveOuterBody(document,(short)row["body"],(byte)row["variant"],(uint)row["girl"]);
                if(actual!=(short)row["resolved"])throw new InvalidOperationException("Original418024 differs: "+row+" actual="+actual);
                checks++;
            }
            var state=new ScenarioGameState();var before=state.CaptureRandomState();
            foreach(var row in proof["predicates"])
            {
                var input=new LovePlusLplusFeatureConditions.Inputs {State=state,Clock=()=>new DateTime(2026,11,16),Fashion=document,
                    CurrentBodyDescriptorPresent=()=>(bool)row["present"],
                    CurrentBodyDescriptor=()=>new LovePlusLplusBodyDescriptor((short)row["body"],(byte)row["variant"])};
                if(!new LovePlusLplusFeatureConditions(input).TryEvaluate(80,(uint)row["argument"],(uint)row["girl"],(short)row["operand"],out var actual) || actual!=(bool)row["result"])
                    throw new InvalidOperationException("Actual3f1d9c/7259b0/backend+4 predicate80 differs: "+row+" actual="+actual);
                checks++;
            }
            if(!before.SequenceEqual(state.CaptureRandomState()))throw new InvalidOperationException("Body predicate consumed gameplay RNG.");
            var kept=new HashSet<short>(proof["retentionBodies"].Select(value=>(short)value));
            for(var body=(int)short.MinValue;body<=short.MaxValue;body++)
            {
                if(LovePlusLplusBodyRules.ShouldKeepAlternateOutfit((short)body)!=kept.Contains((short)body))
                    throw new InvalidOperationException("Original1f4788 alternate retention differs: "+body);
                checks++;
            }
            foreach(var presence in new bool?[]{null,true})
            {
                var input=new LovePlusLplusFeatureConditions.Inputs {State=state,Clock=()=>new DateTime(2026,11,16),CurrentBodyDescriptorPresent=()=>presence};
                var refused=false;try {new LovePlusLplusFeatureConditions(input).TryEvaluate(80,1,0,0,out _);}catch(NotSupportedException){refused=true;}
                if(!refused)throw new InvalidOperationException("Unknown actual body presence/descriptor became false.");checks++;
            }
            return "LOVEPLUS_LPLUS_BODY_CONDITIONS_OK checks="+checks;
        }
    }
}
