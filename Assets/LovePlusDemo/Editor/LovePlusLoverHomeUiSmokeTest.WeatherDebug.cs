using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool weatherDebugReview;
        private static int weatherDebugReviewStep, weatherDebugReviewWeather;
        private static double weatherDebugReviewAt;
        private static LovePlusPersistentSession weatherDebugBaseline;
        private static object weatherDebugRandom;
        private static string weatherDebugState;
        private static string[] weatherDebugSaveFiles;
        private static object weatherDebugWindBaseline;
        private static int weatherDebugLightingBaseline;

        public static void RunWeatherDebugReviewFromCommandLine()
        {
            weatherDebugReview = true; weatherDebugReviewStep = weatherDebugReviewWeather = 0;
            Run(false);
        }

        private static string WeatherDebugSnapshot() => JsonConvert.SerializeObject(new {
            progression=weatherDebugBaseline.Progression, state=weatherDebugBaseline.ScenarioState.CaptureSnapshot(),
            story=LovePlusSaveCodec.Capture(weatherDebugBaseline.Progression, weatherDebugBaseline.ScenarioState,
                weatherDebugBaseline.Revision, storyMode:weatherDebugBaseline.StoryMode).story_mode, weatherDebugBaseline.Revision });

        private static string[] WeatherDebugFiles() => Directory.GetFiles(Path.Combine(output,"saves"),"*",SearchOption.AllDirectories)
            .OrderBy(value=>value).Select(value=>value+":"+Convert.ToBase64String(System.Security.Cryptography.SHA256.Create().ComputeHash(File.ReadAllBytes(value)))).ToArray();

        private static void WeatherDebugUnchanged()
        {
            Require(ReferenceEquals(Get<LovePlusPersistentSession>("persistentSession"),weatherDebugBaseline),"Weather preview did not restore the live session.");
            Require(WeatherDebugSnapshot()==weatherDebugState,"Weather preview mutated live progress/state.");
            Require(WeatherDebugFiles().SequenceEqual(weatherDebugSaveFiles),"Weather preview wrote a real save.");
            Require(ReferenceEquals(typeof(LovePlusDemoBootstrap).GetField("processRandom",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null),weatherDebugRandom),"Weather preview replaced the real process RNG.");
            var background=Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
            Require(ReferenceEquals(background.Wind,weatherDebugWindBaseline) && background.NativeLightingEnvironment==weatherDebugLightingBaseline,
                "Weather preview leaked its wind clock or lighting history.");
        }

        private static void WeatherDebugClick(string name)
        {
            var matches=Get<Canvas>("canvas").GetComponentsInChildren<Button>().Where(b=>b.gameObject.activeInHierarchy && b.name==name).ToArray();
            Require(matches.Length==1 && matches[0].interactable,"Missing weather preview control: "+name);
            matches[0].onClick.Invoke();
        }

        private static void CaptureWeatherDebug(string name, int width, int height)
        {
            var debug=Get<GameObject>("scenarioDebugOverlayRoot");var visible=debug.activeSelf;
            debug.SetActive(false);
            try { LovePlusScenarioCapture.Capture(host,output,name,width,height); }
            finally { debug.SetActive(visible); }
        }

        private static void TickWeatherDebugReview()
        {
            if (weatherDebugReviewStep is 3 or 6 or 9 or 10 && Get<LovePlusPersistentSession>("weatherDebugOriginal")==null)
                throw new InvalidOperationException("Weather scene returned early: " + string.Join(" | ",
                    Get<GameObject>("weatherDebugPage").GetComponentsInChildren<Text>().Select(t=>t.text)));
            if(weatherDebugReviewStep==0)
            {
                Call("ShowTitle"); Call("ShowGameDebugMenu",LovePlusGameSettingsHost.Title);
                weatherDebugReviewStep=1;return;
            }
            if(weatherDebugReviewStep==1)
            {
                var button=Get<Canvas>("canvas").GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name=="Debug Weather Test" && b.gameObject.activeInHierarchy);
                if(button==null)return;
                button.onClick.Invoke();weatherDebugReviewStep=2;return;
            }
            if(weatherDebugReviewStep==2)
            {
                if(Get<GameObject>("weatherDebugPage")?.activeInHierarchy!=true)return;
                weatherDebugBaseline=Get<LovePlusPersistentSession>("persistentSession");
                weatherDebugState=WeatherDebugSnapshot();weatherDebugSaveFiles=WeatherDebugFiles();
                weatherDebugRandom=typeof(LovePlusDemoBootstrap).GetField("processRandom",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
                weatherDebugWindBaseline=Get<LovePlusBackgroundPresentationController>("backgroundPresentation").Wind;
                weatherDebugLightingBaseline=Get<LovePlusBackgroundPresentationController>("backgroundPresentation").NativeLightingEnvironment;
                CaptureWeatherDebug("weather-debug-menu",720,1592);
                WeatherDebugClick("Weather Debug Case 0");weatherDebugReviewStep=3;return;
            }
            var runtime=Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if(weatherDebugReviewStep==3)
            {
                if(runtime?.PendingTicket?.Kind==ScenarioTicketKind.Dialogue)
                {Call("OnScenarioAdvance");return;}
                if(runtime?.PendingTicket?.Kind!=ScenarioTicketKind.Choice)return;
                var expected=new[]{2,0,1,3}[weatherDebugReviewWeather];
                Require(runtime.ScriptWeather==expected && runtime.GameState.NativeWeather.weather==expected,"Preview query weather disagrees with the requested visual weather.");
                var rain=Get<Camera>("worldCamera").transform.Find("Original scene rain");
                Require((rain?.gameObject.activeInHierarchy==true)==(expected==2),"Rain renderer did not follow preview selection.");
                var snow=Get<Camera>("worldCamera").transform.Find("Original scene snow");
                Require((snow?.gameObject.activeInHierarchy==true)==(expected==3),"Snow renderer did not follow preview selection.");
                if (expected==3) LovePlusSceneSnowSmokeTest.Verify(
                    Get<LovePlusBackgroundPresentationController>("backgroundPresentation"), Get<Camera>("worldCamera"),
                    output, CaptureWeatherDebug);
                CaptureWeatherDebug("weather-debug-"+expected,720,1592);
                if(++weatherDebugReviewWeather<4)
                {WeatherDebugClick("Weather Debug Live "+new[]{2,0,1,3}[weatherDebugReviewWeather]);return;}
                WeatherDebugClick("Weather Debug Choose");weatherDebugReviewStep=4;return;
            }
            if(weatherDebugReviewStep==4)
            {
                if(Get<GameObject>("weatherDebugPage")?.activeInHierarchy!=true)return;
                WeatherDebugUnchanged();WeatherDebugClick("Weather Debug Select 2");
                weatherDebugReviewStep=5;return;
            }
            if(weatherDebugReviewStep==5)
            {
                if(Get<GameObject>("weatherDebugPage")?.activeInHierarchy!=true)return;
                WeatherDebugClick("Weather Debug Case 1");weatherDebugReviewStep=6;return;
            }
            if(weatherDebugReviewStep==6)
            {
                if(runtime?.PendingTicket?.Kind!=ScenarioTicketKind.Dialogue || !Get<GameObject>("characterRoot").activeSelf)return;
                CaptureWeatherDebug("weather-debug-greeting-rain",720,1592);
                var fashion=Get<LovePlusFashionPresentationController>("fashionPresentation");
                Debug.Log("LOVEPLUS_WEATHER_DEBUG_GREETING_ITEMS: "+JsonConvert.SerializeObject(fashion.CaptureItemVisualState(0)));
                Require(fashion.CaptureItemVisualState(0).ActiveItems.Contains(369u),"Rainy greeting lost the permitted umbrella on an uncommitted outfit.");
                WeatherDebugClick("Weather Debug Live 0");weatherDebugReviewStep=61;return;
            }
            if(weatherDebugReviewStep==61)
            {
                if(runtime?.PendingTicket?.Kind!=ScenarioTicketKind.Dialogue || !Get<GameObject>("characterRoot").activeSelf)return;
                Require(!Get<LovePlusFashionPresentationController>("fashionPresentation").CaptureItemVisualState(0).ActiveItems.Contains(369u),"Sunny greeting retained its automatic umbrella.");
                CaptureWeatherDebug("weather-debug-greeting-sunny",720,1592);
                WeatherDebugClick("Weather Debug Choose");weatherDebugReviewStep=7;return;
            }
            if(weatherDebugReviewStep==7)
            {
                if(Get<GameObject>("weatherDebugPage")?.activeInHierarchy!=true)return;
                WeatherDebugUnchanged();weatherDebugReviewStep=8;return;
            }
            if(weatherDebugReviewStep==8)
            {
                if(Get<GameObject>("weatherDebugPage")?.activeInHierarchy!=true)return;
                WeatherDebugClick("Weather Debug Case 2");weatherDebugReviewStep=9;return;
            }
            if(weatherDebugReviewStep==9)
            {
                if(runtime?.PendingTicket?.Kind!=ScenarioTicketKind.Dialogue)return;
                if(Get<LovePlusBackgroundPresentationController>("backgroundPresentation").Current?.Resource.background_id!=10571)
                {Call("OnScenarioAdvance");return;}
                weatherDebugReviewAt=Time.realtimeSinceStartup+3;weatherDebugReviewStep=10;return;
            }
            if(weatherDebugReviewStep==10)
            {
                if(Time.realtimeSinceStartup<weatherDebugReviewAt)return;
                var leaves=GameObject.Find("Original red leaves")?.GetComponent<MeshFilter>();
                Require(leaves!=null && leaves.sharedMesh.bounds.size.sqrMagnitude>0,"Autumn preview has no leaf geometry.");
                var block=new MaterialPropertyBlock();
                Require(Get<Transform>("originalCharacterCoordinateRoot").GetComponentsInChildren<Renderer>().Any(renderer=>{
                    renderer.GetPropertyBlock(block);return renderer.enabled && block.GetFloat("_NativeSunbeamsReceiver")==1;
                }),"Autumn preview actor has no tree-shadow receiver.");
                CaptureWeatherDebug("weather-debug-autumn",720,1592);
                WeatherDebugClick("Weather Debug Choose");weatherDebugReviewStep=11;return;
            }
            if(weatherDebugReviewStep==11)
            {
                if(Get<GameObject>("weatherDebugPage")?.activeInHierarchy!=true)return;
                WeatherDebugUnchanged();WeatherDebugClick("Weather Debug Case 0");
                // Cancel while the real script/model preparation is still pending.
                WeatherDebugClick("Weather Debug Choose");weatherDebugReviewAt=Time.realtimeSinceStartup+1;
                weatherDebugReviewStep=12;return;
            }
            if(weatherDebugReviewStep==12 && Time.realtimeSinceStartup>=weatherDebugReviewAt)
            {
                WeatherDebugUnchanged();Require(Get<GameObject>("weatherDebugControls")==null,"Cancelled preview left controls behind.");
                Require(Get<Camera>("worldCamera").transform.Find("Original scene snow")==null,"Retired preview left snow resources behind.");
                Debug.Log("LOVEPLUS_WEATHER_DEBUG_REVIEW_OK: actual UI, four weather scenes, greeting, autumn leaves/shadows, load cancellation, original saves/state/RNG untouched");
                Finish();
            }
        }
    }
}
