using System;
using System.IO;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private uint loverHomeBackgroundSelector = 489;
        private ScenarioGameState loverHomeBackgroundOwner;
        private Text loverHomeLocationCaption;
        private string loverHomeBackgroundWarning;

        private bool TryApplyLoverHomeActionBackground()
        {
            if (!persistentSession.Progression.LoverMode.IsActive ||
                persistentSession.Progression.IsRetrospectActive == true || IsSkipHome) return false;
            if (!ReferenceEquals(loverHomeBackgroundOwner,persistentSession.ScenarioState))
            {
                loverHomeBackgroundOwner=persistentSession.ScenarioState;
                loverHomeBackgroundSelector=489;
            }
            var time=storyModeSession?.LoverCurrentDay?.ObservedAt ?? LoverLocalNow;
            var day=storyModeSession?.LoverCurrentDay;
            var slot=LovePlusLoverScheduleDirectory.SlotAt(time);
            if (slot>=0 && slot<4 && day?.Plan!=null && day.Date==time.Date &&
                LovePlusLoverHomeBackground.TryResolve(day.Plan.Record(slot).Action,out var selector))
                loverHomeBackgroundSelector=selector;
            if (slot==4) loverHomeBackgroundSelector=489;
            if (loverHomeBackgroundSelector==489)
            {
                if(loverHomeLocationCaption!=null)loverHomeLocationCaption.text="自　宅";
                return false;
            }
            var document=backgroundPreparation?.Status==System.Threading.Tasks.TaskStatus.RanToCompletion
                ? backgroundPreparation.Result : null;
            var season=LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(time.Month);
            var light=LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(season,time.Hour);
            var context=(1u<<season)|(0x10u<<light);
            var stickyOptionMask=0u;
            if(new LovePlusLoverClockRecoveryState(persistentSession.ScenarioState).TryReadKnownQuestTimeBits(out var questBits,out var questKnown))
                stickyOptionMask=LovePlusLoverClockRecoveryState.ApplyStickyBackgroundPeriodMask(0u,(byte)(questBits&questKnown),time.Hour);
            if(document==null || !document.TryResolve(loverHomeBackgroundSelector,stickyOptionMask,context,
                new LovePlusBackgroundRuntimeState(persistentSession.Progression.OpeningProfile.RoomStyle),out var resolved))return false;
            var resource=resolved.Resource;
            // The shared phone layer presents the original static JPEGs.
            // Unsupported dynamic scenes keep the existing room fallback and emit a diagnostic.
            if(resource.status!="static_jpeg")
            {
                var warning="selector="+loverHomeBackgroundSelector+", status="+resource.status;
                if(warning!=loverHomeBackgroundWarning)Debug.LogWarning("LOVEPLUS_HOME_BACKGROUND_UNAVAILABLE: "+warning);
                loverHomeBackgroundWarning=warning;return false;
            }
            var hd="LovePlusDemo/HighDefinition/Backgrounds/"+Path.GetFileNameWithoutExtension(resource.asset);
            var useHd=gameSettings?.UseHighDefinitionBackgrounds==true;
            var expectedPath=useHd?hd:resource.unity_resource_path;
            if(roomBackgroundResourcePath==expectedPath && roomBackdrops.Count>0)
            {
                var allPopulated=true;
                for(var i=0;i<roomBackdrops.Count;i++)
                    if(roomBackdrops[i].Image==null || roomBackdrops[i].Image.sprite==null) { allPopulated=false; break; }
                if(allPopulated)
                {
                    backgroundSceneNameCatalog??=LovePlusBackgroundSceneNameCatalog.LoadFromResources();
                    if(loverHomeLocationCaption!=null && backgroundSceneNameCatalog.TryResolve(resource.background_id,out var cachedCaption))
                        loverHomeLocationCaption.text=cachedCaption.Length==2?cachedCaption[0]+"　"+cachedCaption[1]:cachedCaption;
                    return true;
                }
            }
            var image=useHd?LovePlusResources.Load<Sprite>(hd):null;
            var highDefinition=image!=null;
            var path=highDefinition?hd:resource.unity_resource_path;
            image??=LovePlusResources.Load<Sprite>(path);
            if(image==null)return false;
            var upright = LovePlusBackgroundPresentationController.IsUprightStaticSprite(image, highDefinition);
            foreach(var backdrop in roomBackdrops)
            {
                backdrop.Image.sprite=image;backdrop.Image.color=Color.white;backdrop.Image.enabled=true;
                backdrop.Rect.localEulerAngles=new Vector3(0,0,upright?0:LovePlusBackgroundPresentationController.SourceRotationDegrees);
            }
            if(roomBackgroundResourcePath!=path)
                Debug.Log("LOVEPLUS_HOME_ACTION_BACKGROUND: selector="+loverHomeBackgroundSelector+", resource="+path);
            roomBackgroundResourcePath=path;
            backgroundSceneNameCatalog??=LovePlusBackgroundSceneNameCatalog.LoadFromResources();
            if(loverHomeLocationCaption!=null && backgroundSceneNameCatalog.TryResolve(resource.background_id,out var caption))
                loverHomeLocationCaption.text=caption.Length==2?caption[0]+"　"+caption[1]:caption;
            ResizeRoomBackdrops();return true;
        }
    }
}
