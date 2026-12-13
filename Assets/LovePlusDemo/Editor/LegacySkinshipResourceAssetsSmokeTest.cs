using System;
using LovePlus.Scenario;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;
namespace LovePlus.Demo.Editor
{
    public static class LegacySkinshipResourceAssetsSmokeTest
    {
        public static void RunFromCommandLine()=>Debug.Log("LEGACY_SKINSHIP_ASSETS_PASS checks="+Verify());
        public static int Verify()
        {
            var checks=0;
            for(var girl=0;girl<3;girl++)
            {
                using var owner=new LovePlusLegacySkinshipResources(new LovePlusLegacySkinshipResourceAssets());
                var commands=LovePlusNativeCommands.CreateDefault(null);
                var runtime=new ScenarioRuntime(new ScenarioGameState(),commands);
                owner.Bind(runtime,commands,value=>(uint)(value+1));
                Execute(runtime,Call(33,(uint)girl));
                Require(owner.Ready&&owner.Girl==girl&&owner.JudgeCount==438&&owner.MotionCount==324&&owner.CommandCount>0&&owner.ReactionCount==(girl==1?1269:1271),"Actual native33 logical resource load failed.");
                Require(Execute(runtime,Call(228,uint.MaxValue))==1,"228 must use actual bank readiness, not argument heroine/model visibility.");
                Execute(runtime,Call(33,(uint)((girl+1)%3)));
                Require(owner.Ready&&owner.Girl==(girl+1)%3,"Repeated native33 did not reload actual girl bank.");
                Execute(runtime,Call(34));Require(!owner.Ready&&owner.Girl==-1,"Original native34 retained loaded data.");
                Require(Execute(runtime,Call(228,(uint)girl))==0,"Released data is still ready.");checks+=5;
            }
            return checks;
        }
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
