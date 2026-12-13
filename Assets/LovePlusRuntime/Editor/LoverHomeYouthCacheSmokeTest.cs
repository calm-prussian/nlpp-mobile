using System;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverHomeYouthCacheSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var resolver=LovePlusLoverSleepEventResolver.LoadFromResources();
            for(var girl=0;girl<3;girl++)
            {
                var progression=new LovePlusProgressionState();progression.Relationship((uint)girl).SetCharacterType(0);
                progression.LoverMode.CompleteConfession(girl,progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012,8,17,LovePlusOriginalCalendarDateSeed.Id));
                var state=new ScenarioGameState();var now=new DateTime(2012,8,18,22,0,0);
                var input=new LovePlusLoverDreamProgressionInput(progression,now,bitFlagsAvailable:true,scenarioState:state){NativeClockTime=now};
                var context=new LovePlusLoverDreamConditionContext(state,input);
                var candidates=resolver.CollectRefine("refine_condition_youthful",context.Evaluate);
                Require(candidates.Count>0,"Expected an original Youth candidate.");
                //Duplicate the original candidate to exercise the RNG branch independently
                //of whether a particular girl's first unseen pool contains one result.
                var pool=new[]{candidates[0],candidates[0]};var draws=0;
                var cache=new LovePlusLoverHomeYouthCache();
                Func<int,int> random=n=>{draws++;return 0;};
                var first=cache.Refresh(now,girl,pool,random,true);
                Require(draws==1 && first.NativeClock == LovePlusCapsuleHistory.EncodeClock(now),"Entry should select once and copy its actual descriptor clock.");
                for(var minute=1;minute<100;minute++)
                {
                    var refreshed = cache.Refresh(now.AddMinutes(minute), girl, pool, random, false);
                    Require(first.Token == refreshed.Token && refreshed.NativeClock == LovePlusCapsuleHistory.EncodeClock(now.AddMinutes(minute)),
                        "Minute repaint must retain eligible token and refresh its independent Event clock.");
                }
                Require(first.NativeClock == LovePlusCapsuleHistory.EncodeClock(now), "Refresh mutated an earlier immutable descriptor.");
                Require(draws==1,"Minute repaint rerolled Youth.");
                var before=LovePlusLoverHomeSecondaryRules.Choice(LovePlusLoverTelephoneRules.TimeBandForHour(20),false,true,false);
                var after=LovePlusLoverHomeSecondaryRules.Choice(LovePlusLoverTelephoneRules.TimeBandForHour(21),false,true,false);
                Require(before==6&&after==5,"21:00 must change Youth to Sleep without a new draw.");
                cache.Refresh(now,girl,Array.Empty<LovePlusLoverSleepEventResolver.Candidate>(),random,false);
                Require(cache.Refresh(now,girl,pool,random,false)!=null&&draws==2,"New eligibility needs one selection.");
                var source = cache.Refresh(now, girl, pool, random, false);
                var staged=cache.Copy();staged.Refresh(now.AddMinutes(1),girl,pool,random,true);
                var restored = cache.Refresh(now, girl, pool, random, false);
                Require(source.Token == restored.Token && source.NativeClock == restored.NativeClock && draws==3,
                    "Discarded staged refresh changed committed token or clock.");
            }
            Debug.Log("LoverHomeYouthCacheSmokeTest PASS three girls, repeated minute refresh,21:00 priority and staged cache.");
        }
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
