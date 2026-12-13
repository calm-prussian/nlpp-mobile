using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDateTravelDebugSmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static LovePlusDemoBootstrap host;
        private static string output, previousRoot, baseline, failure;
        private static bool stopping, previousOptions;
        private static EnterPlayModeOptions options;
        private static int phase, index, lastFrame;
        private static double deadline, entered;
        private static LovePlusPersistentSession source;
        private static GameObject cameraHost;
        private static RenderTexture target;
        private static readonly List<object> cases = new List<object>();
        private static string[] routes;
        private static int routesPerGirl;
        private static bool fromTitle;
        private static readonly Dictionary<string,string> routeGroups = new Dictionary<string,string>();

        public static void RunTitleFromCommandLine()
        {
            RunFromCommandLine();
            fromTitle = true;
        }

        public static void RunFromCommandLine()
        {
            fromTitle = false;
            output = Path.GetFullPath("build/date-travel-debug-20261113/ui-" + DateTime.UtcNow.ToString("HHmmss"));
            Directory.CreateDirectory(output);
            previousRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            previousOptions = EditorSettings.enterPlayModeOptionsEnabled; options = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            phase = index = 0; lastFrame = -1; host = null; stopping = false; failure = null; cases.Clear();
            deadline = EditorApplication.timeSinceStartup + 1200;
            EditorApplication.playModeStateChanged += Changed;
            EditorApplication.isPlaying = true;
        }
        private static T Get<T>(string field) => (T)typeof(LovePlusDemoBootstrap).GetField(field, Private).GetValue(host);
        private static object Call(string name, params object[] args)
        {
            var method=typeof(LovePlusDemoBootstrap).GetMethod(name,Private);
            var values=method.GetParameters().Select((p,i)=>i<args.Length?args[i]:p.DefaultValue).ToArray();
            return method.Invoke(host,values);
        }
        private static void Require(bool value,string message) { if(!value)throw new InvalidOperationException(message); }
        private static void Changed(PlayModeStateChange state)
        {
            if(state==PlayModeStateChange.EnteredPlayMode)EditorApplication.update+=Tick;
            if(state!=PlayModeStateChange.EnteredEditMode||!stopping)return;
            EditorApplication.update-=Tick;EditorApplication.playModeStateChanged-=Changed;
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT",previousRoot);
            EditorSettings.enterPlayModeOptionsEnabled=previousOptions;EditorSettings.enterPlayModeOptions=options;
            File.WriteAllText(Path.Combine(output,"report.json"),JsonConvert.SerializeObject(new {passed=failure==null,failure,cases,sourceUnchanged=failure==null},Formatting.Indented));
            EditorApplication.Exit(failure==null?0:1);
        }
        private static void Tick()
        {
            try
            {
                Require(EditorApplication.timeSinceStartup<deadline,"Debug route UI timeout phase="+phase);
                if(lastFrame==Time.frameCount)return;
                lastFrame=Time.frameCount;
                if(host==null)host=UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if(host==null||!Get<bool>("demoInitialized"))return;
                if(phase==0)
                {
                    if(Get<LovePlusStartupSequenceController>("startupSequence").Phase != LovePlusStartupPhase.Hidden)return;
                    Call("StopOriginalScenario",true);
                    Call("SetPrimaryPanelsInactive");
                    target=new RenderTexture(720,1592,24);cameraHost=new GameObject("Debug route input camera",typeof(Camera));
                    var camera=cameraHost.GetComponent<Camera>();camera.enabled=false;camera.targetTexture=target;camera.transform.position=new Vector3(0,0,-10);
                    var canvas=Get<Canvas>("canvas");canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
                    source=Get<LovePlusPersistentSession>("persistentSession");source.StartNewGame();
                    source.Progression.OpeningProfile.SetRoomStyle(1);source.StoryMode.BeginOpening();source.StoryMode.CompleteOpening();
                    source.Progression.FriendMode.Complete(0);source.Progression.LoverMode.CompleteConfession(0,source.Progression.Relationship(0),source.Progression.Calendar.OriginalDate);
                    LovePlusLoverActivityStatistics.InitializeNewRelationship(source.ScenarioState);
                    LovePlusRenewalRomanticStatistics.InitializeNewRelationship(source.ScenarioState,0);
                    source.StoryMode.CompleteFriendMode();source.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag,1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(source.ScenarioState);
                    new LovePlusStoryModeSession(source.Progression,source.ScenarioState,source.StoryMode,LovePlusStoryModeDemoContent.Create()).InitializeLoverHome(observedTime:new DateTime(2026,4,19,12,0,0));
                    Call("RecreateStoryModeSession");
                    if (fromTitle) Call("ShowTitleOptions");
                    else { Call("ShowLoverSettingsMenu",false); Call("ShowLoverRoomDebugMenu"); }
                    var representativeRoutes=new[]{"date-0-201","date-1-1","date-2-1","ticket-2","ticket-29","calling-501","travel-1","travel-2","travel-3","monthly","obento-14",
                        "special-玩家生日","special-女友生日","special-交往周年","special-情人节","special-白色情人节","special-圣诞节","special-新年初诣","special-烟花大会"};
                    var requested = Environment.GetEnvironmentVariable("LOVEPLUS_DATE_TRAVEL_DEBUG_CASES");
                    if (!string.IsNullOrEmpty(requested)) representativeRoutes = requested.Split(',');
                    routesPerGirl=representativeRoutes.Length;
                    routes=Enumerable.Range(0,3).SelectMany(_=>representativeRoutes).ToArray();
                    var catalog=LovePlusDateTravelDebugCatalog.Build(i=>i.ToString(),i=>i.ToString());
                    foreach(var row in catalog)routeGroups[row.Id]=row.Group;
                    Require(catalog.Select(r=>r.Id).Distinct().Count()==catalog.Count,"Duplicate debug identity.");
                    Require(catalog.Count==168 && LovePlusDateTravelDebugCatalog.Groups.Length==8,"Debug catalog coverage changed.");
                    phase=fromTitle ? -10 : 1;return;
                }
                if (fromTitle && Get<bool>("titleSettingsTransitionBusy")) return;
                if (phase == -10)
                {
                    Call("ShowTitleDebugMenu"); phase = 1; return;
                }
                if(phase==1)
                {
                    if(!Click("Debug Date Travel"))return;
                    Capture("categories"); phase=2;return;
                }
                if(phase==2)
                {
                    if(index==routes.Length){stopping=true;EditorApplication.isPlaying=false;return;}
                    var girl=index/routesPerGirl;
                    if(Get<int>("dateTravelDebugGirl")!=girl){Click("Debug Activity Girl "+girl);return;}
                    var group=routeGroups[routes[index]];
                    var current=Get<string>("dateTravelDebugGroup");
                    if(current!=null && current!=group){if(!Click("Debug Activity Back"))return;return;}
                    if(current==null)
                    {
                        if(!Click("Debug Activity Group "+Array.IndexOf(LovePlusDateTravelDebugCatalog.Groups,group)))return;
                        return;
                    }
                    var wanted=Find("Debug Activity Case "+routes[index]);
                    if(wanted==null)
                    {
                        if(!Click("Debug Activity Next"))return;
                        return;
                    }
                    baseline=Snapshot(source);
                    if(!Click(wanted.name))return;
                    entered=EditorApplication.timeSinceStartup;phase=3;return;
                }
                if(phase==3)
                {
                    var debug=Get<LovePlusPersistentSession>("dateTravelDebugOriginal");
                    if(debug==null)
                    {
                        cases.Add(new {id=routes[index],started=false});
                        throw new InvalidOperationException("Route did not start: "+routes[index]+"; "+string.Join(" / ",Get<GameObject>("dateTravelDebugPage").GetComponentsInChildren<Text>().Select(t=>t.text)));
                    }
                    Require(ReferenceEquals(source,debug),"Original owner was replaced.");
                    var date=Get<LovePlusLoverDateSession>("loverDateSession");
                    var travel=Get<LovePlusLoverTravelSession>("loverTravelSession");
                    var calling=Get<LovePlusLoverCallingDateSession>("callingDateSession");
                    if(travel!=null && !Get<bool>("scenarioSessionActive"))
                    {
                        if(Find("Travel Continue")!=null)Click("Travel Continue");
                        if(EditorApplication.timeSinceStartup-entered<10)return;
                    }
                    var driver=Get<ScenarioRuntimeDriver>("scenarioDriver");
                    if(driver?.Runtime==null || Get<IDisposable>("scenarioLoadingHold") != null)
                    {Require(EditorApplication.timeSinceStartup-entered<80,"Route failed to present: "+routes[index]);return;}
                    if(date!=null)Require(date.Entry.DateType==(routes[index].StartsWith("ticket")?3:routes[index].StartsWith("date-1")?1:routes[index].StartsWith("date-2")?2:0),"Wrong date type.");
                    Require(Snapshot(source)==baseline,"Live source mutated during debug start.");
                    Capture("entry-"+index);
                    var scheduler=Get<LovePlusStoryModeSession>("storyModeSession");
                    var scheduled=scheduler.IsExecutingLoverHomeInterrupt||scheduler.IsExecutingLoverAction?scheduler.CurrentExecutingEvent:null;
                    cases.Add(new {id=routes[index],girl=index/routesPerGirl,started=true,dateType=date?.Entry.DateType,travelKind=travel?.Kind,calling=calling!=null,
                        scheduledToken=scheduled?.Token.ToString("x16")});
                    phase=4;return;
                }
                if(phase==4)
                {
                    if(Find("Date Travel Debug Finish")==null)
                        typeof(LovePlusDemoBootstrap).GetMethod("OpenLoverDebugModal",Private)?.Invoke(host,null);
                    if(!Click("Date Travel Debug Finish"))return;
                    Require(ReferenceEquals(Get<LovePlusPersistentSession>("persistentSession"),source)&&Snapshot(source)==baseline,"Exit did not restore the original state.");
                    index++;phase=2;
                }
            }
            catch(Exception error){failure=error.ToString();Debug.LogError(failure);stopping=true;EditorApplication.isPlaying=false;}
        }
        private static string Snapshot(LovePlusPersistentSession s) => LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
            s.Progression,s.ScenarioState,s.Revision,new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero),s.StoryMode,s.Guide));
        private static Button Find(string name)=>UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b=>b.name==name&&b.gameObject.activeInHierarchy);
        private static bool Click(string name)
        {
            var button=Find(name);if(button==null||!button.interactable)return false;
            Canvas.ForceUpdateCanvases();var rect=(RectTransform)button.transform;var canvas=button.GetComponentInParent<Canvas>().rootCanvas;
            // Capture restores object layers; the disabled portrait input camera
            // must render again before GraphicRaycaster can use rebuilt depths.
            canvas.worldCamera?.Render();
            var pointer=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,position=RectTransformUtility.WorldToScreenPoint(canvas.worldCamera,rect.TransformPoint(rect.rect.center))};
            var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
            if(hits.Count==0||hits[0].gameObject.GetComponentInParent<Button>()!=button)
            {
                if(name=="Date Travel Debug Finish"&&Time.frameCount%60==0)
                    Debug.Log("DEBUG_ROUTE_POINTER: wanted="+name+" hits="+string.Join(",",hits.Take(3).Select(h=>h.gameObject.name)));
                return false;
            }
            pointer.pointerCurrentRaycast=hits[0];
            ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);return true;
        }
        private static void Capture(string name)=>LovePlusScenarioCapture.Capture(host,output,name,720,1592);
    }
}
