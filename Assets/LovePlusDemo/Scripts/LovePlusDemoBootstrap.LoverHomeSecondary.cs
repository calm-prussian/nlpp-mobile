using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusEventState loverHomeSecondaryEvent;
        private int loverHomeSecondaryChoice = -1;
        private LovePlusLoverHomeYouthCache loverHomeYouthCache = new LovePlusLoverHomeYouthCache();

        private void RefreshLoverHomeSecondary(DateTime now, bool minuteRefresh = false)
        {
            var progression=persistentSession.Progression;
            var state=persistentSession.ScenarioState;
            var previousWeather=state.CaptureNativeWeather();
            var previousRandomWords=state.CaptureRandomWords();
            var lover=progression.LoverMode;
            var youthCache=loverHomeYouthCache.Copy();
            loverHomeSecondaryEvent=null;
            try
            {
                var calendar=new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,progression.ProfileConfessionDate,lover.GirlId);
                var weather=LovePlusLoverWeatherResolver.TryApply(state,now,calendar.ForcedSunny(now));
                var input=new LovePlusLoverDreamProgressionInput(progression,now,bitFlagsAvailable:true,
                    byteFlagsAvailable:true,spotCountsAvailable:true,scenarioState:state,
                    playerProfile:persistentSession.StoryMode.Profile,weatherAvailable:weather,
                    currentDay:storyModeSession.LoverCurrentDay,calendarEnabled:true)
                    {IsFriendContext=false,IgnoreFixedStudySessionCapacity=true,NativeClockTime=now};
                var context=new LovePlusLoverDreamConditionContext(state,input);
                var candidates=now<new DateTime(2000,1,1)?
                    (System.Collections.Generic.IReadOnlyList<LovePlusLoverSleepEventResolver.Candidate>)Array.Empty<LovePlusLoverSleepEventResolver.Candidate>():
                    LovePlusLoverSleepEventResolver.LoadFromResources().CollectRefine("refine_condition_youthful",context.Evaluate,state.ReadBitFlag);
                //This hash-locked query uses selectors6/18/22/26/31/48/217;
                //its final STAT uses18/22/26. Collection itself draws no RNG.
                var youth=youthCache.Refresh(now,lover.GirlId,candidates,
                    count => (int)state.NextRandom((uint)count),!minuteRefresh);
                var skip=LovePlusLoverHomeSecondaryRules.Skip(state,lover.Appointments,now,lover.GirlId,calendar);
                loverHomeSecondaryChoice=LovePlusLoverHomeSecondaryRules.Choice(
                    LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour),
                    new LovePlusLoverClockRecoveryState(state).PlayerHasSlept,youth!=null,skip!=null,
                    LovePlusLoverHomeSecondaryRules.AppointmentDeparting(lover.Appointments,now,
                        (record,calling)=>LoverHomeAppointmentPatience(lover,calendar,record,calling)),
                    LovePlusLoverHomeSecondaryRules.StudyStarted(lover.Appointments,now));
                loverHomeSecondaryEvent=loverHomeSecondaryChoice==6?youth:loverHomeSecondaryChoice==7?skip:null;
            }
            catch(Exception error)
            {
                state.RestoreNativeWeather(previousWeather);
                state.RestoreRandomWords(previousRandomWords);
                Debug.LogWarning("LOVEPLUS_HOME_SECONDARY_UNAVAILABLE: "+error.Message);
                throw;
            }
            loverHomeYouthCache=youthCache;
            loverSleepButton.gameObject.SetActive(loverHomeSecondaryChoice>=0);
            loverSleepButton.interactable=loverHomeSecondaryChoice>=0 && loverHomeNativeActionsAvailable;
            loverSleepButton.GetComponentInChildren<Text>(true).text=loverHomeSecondaryChoice==6?"青春之夜":
                loverHomeSecondaryChoice==7?"特别活动":"睡觉";
            var compact = (LovePlusIconMenuItem)loverSleepButton;
            var sleepEntry = loverHomeSecondaryChoice == 5;
            compact.SetIcon(LoadRoomMenuIcon(sleepEntry ? "common_icon_sleep" : "main_icon_special_top_RGBA4"));
        }

        private void StartLoverHomeSecondary()
        {
            if (IsHomeGuideVisible) return;
            RefreshLoverHomeSecondary(LoverLocalNow,true);
            if(!loverHomeNativeActionsAvailable)return;
            if(loverHomeSecondaryChoice==5){PlayLoverSleepFromCompact();return;}
            var selected = loverHomeSecondaryEvent;
            if (selected == null) return;
            if (loverHomeSecondaryChoice == 6)
            {
                if (TryShowYouthTutorial()) return;
                ShowRoomHelpOrContinue(loverHomeRoot, LoverYouthHelp, () => StartLoverHomeSecondaryEvent(selected));
                return;
            }
            StartLoverHomeSecondaryEvent(selected);
        }

        private void StartLoverHomeSecondaryEvent(LovePlusEventState selected)
        {
            try
            {
                storyModeSession.BeginLoverHomeSecondary(selected);
                StartScheduledStoryEvent(persistentSession.StoryMode.PendingFollowupEvent.Copy());
            }
            catch(Exception error){loverHomeStatus.text="剧情暂未开始："+error.Message;}
        }
    }
}
