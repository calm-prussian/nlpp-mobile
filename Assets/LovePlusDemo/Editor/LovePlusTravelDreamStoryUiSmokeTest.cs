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
    // Explicit isolated script replay. This does not bypass or publish a travel queue.
    public static class LovePlusTravelDreamStoryUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static LovePlusDemoBootstrap demo;
        private static string output, previousRoot, failure, entryDisk;
        private static bool previousStartup, previousOptionsEnabled, stopping, cancelled, captured;
        private static EnterPlayModeOptions previousOptions;
        private static int phase, lastFrame, girl, kind, dialogues, choices, completedScripts, archiveIndex, clockAdvances, meals, foodInputs, pointerWaits;
        private static DateTime fixtureClock;
        private static bool returnConfirmed, reachedExcludedMinigame;
        private static LovePlusTravelDreamSession isolatedDream;
        private static string durableBefore;
        private static int storyIndex, actualVoices;
        private static bool storyCompleted;
        private static readonly int[] StoryObjects={0,2};
        private static string excludedReason;
        private static readonly List<int> dreamScenes = new List<int>();
        private static readonly HashSet<uint> verifiedDreamWaits = new HashSet<uint>();
        private static int dreamCaptureScene;
        private static double dreamVisibleSince;
        private static long foodTicket;
        private static int foodPointerPhase;
        private static readonly List<object> boundaries = new List<object>();
        private static double deadline, nextInput, visibleSince;
        private static RenderTexture portraitTarget;
        private static GameObject portraitCameraHost;

        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Natural travel requires graphics; no -nographics or -quit.");
            girl = ReadInteger("LOVEPLUS_TRAVEL_UI_GIRL", 0, 0, 2);
            kind = 0;girl=0;storyIndex=actualVoices=0;storyCompleted=false;isolatedDream=null;
            output = Path.GetFullPath("build/travel-dream-story-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            previousRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            previousStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled; previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            fixtureClock = new DateTime(2012, 4, 15, 8, 0, 0);
            completedScripts = clockAdvances = meals = foodInputs = pointerWaits = 0;
            dreamScenes.Clear();dreamCaptureScene=0;dreamVisibleSince=0;reachedExcludedMinigame=false;excludedReason=null;
            verifiedDreamWaits.Clear();
            foodTicket = -1; foodPointerPhase = 0; returnConfirmed = false; boundaries.Clear();
            phase = 0; lastFrame = -1; dialogues = choices = 0; stopping = cancelled = captured = false; failure = null; demo = null;
            AssetDatabase.DisallowAutoRefresh(); EditorApplication.LockReloadAssemblies();
            Application.logMessageReceived += OnLog; EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }
        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            { deadline = EditorApplication.timeSinceStartup + 2400; EditorApplication.update += Tick; }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged; Application.logMessageReceived -= OnLog;
                EditorApplication.UnlockReloadAssemblies(); AssetDatabase.AllowAutoRefresh();
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", previousRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = previousStartup;
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled; EditorSettings.enterPlayModeOptions = previousOptions;
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                { passed = failure == null, failure, girl, kind, phase, cancelled, captured, dialogues, choices,
                    completedScripts, clockAdvances, meals, foodInputs, pointerWaits, returnConfirmed, returnClock = returnConfirmed ? fixtureClock.ToString("O") : null, boundaries,
                    dreamScenes, verifiedDreamWaits, completedStories=storyIndex, actualVoices, scope="Explicit seeded original t155 objects0 and2, actual script VM, presentation, voice and1122 cleanup. Isolated replay; not natural travel reachability, archive publication or full trip completion." }, Formatting.Indented));
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }
        private static void Tick()
        {
            try
            {
                if(failure!=null){Finish();return;}
                if(Time.frameCount==lastFrame)return;lastFrame=Time.frameCount;
                if(EditorApplication.timeSinceStartup>deadline)throw new TimeoutException("Seeded TripDream story timed out.");
                if(demo==null)demo=UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if(demo==null || !Get<bool>("demoInitialized"))return;
                var live=Get<LovePlusPersistentSession>("persistentSession");
                if(phase==0){Initialize(live);phase=1;return;}
                if(phase==1)
                {
                    var catalog=Get<LovePlusScenarioPlayerCatalogDocument>("scriptBankCatalog");
                    Set("selectedScriptBankEntry",catalog.RequireEntry("script/t155"));
                    Set("scriptBankObjectIndex",StoryObjects[storyIndex]);Set("scriptBankEntrySelector",0);
                    // The live Home legitimately polls incoming calls between editor ticks.
                    // Capture exactly at the replay entry boundary, not one frame earlier.
                    durableBefore=Durable(live);
                    File.WriteAllText(Path.Combine(output,"durable-before-"+storyIndex+".json"),durableBefore);
                    storyCompleted=false;Call("StartScriptBankReplay",null,null);
                    Require(Get<GameObject>("loverHomeRoot")?.activeInHierarchy!=true,"Replay entry retained the Lover Home panel.");
                    phase=2;return;
                }
                var runtime=Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                if(phase==2)
                {
                    if(runtime?.PendingTicket?.Kind!=ScenarioTicketKind.Dialogue)return;
                    var commands=(NativeCommandRegistry)typeof(ScenarioRuntime).GetField("commands",Private).GetValue(runtime);
                    isolatedDream=new LovePlusTravelDreamSession(()=>new LovePlusTravelDreamPresentation(
                        Get<RectTransform>("scenarioArtworkRoot"),runtime.GameState.NextRandom,
                        ()=> (LovePlusTravelDreamPresentation.VoiceFrame)Call("ObserveTravelDreamVoice"),runtime.GameState.NextRandomUnitFloat),
                        ()=>0,()=>live.Progression.LoverMode.Appearance);
                    isolatedDream.Configure(commands, runtime, () => (ScenarioAsyncTicket)Call("CreateScenarioAllWaitTicket"));
                    var process = runtime.LoverScriptProcess ??= new LovePlusLoverScriptProcessState();
                    process.Configure(commands);
                    var background=Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
                    LovePlusScriptBackgroundNameCommands.ConfigureForProcess(commands, background.ResolveNameOnly,
                        n => Call("PresentTravelBackgroundName", n), () => Get<UnityEngine.UI.Text>("scenarioCaptionText") != null);
                    Get<UnityScenarioPresentationSink>("scenarioPresentation").VoiceStarted+=TrackVoice;
                    runtime.RejectGenericPortableCommands=true;
                    commands.CompatibilityFallbackApplied+=(_,f)=>throw new InvalidOperationException("Seeded TripDream fallback "+f.FunctionId);
                    runtime.NativeCommandExecuted += VerifyDreamWait;
                    Get<ScenarioRuntimeDriver>("scenarioDriver").Completed+=_=>storyCompleted=true;
                    phase=3;
                }
                isolatedDream?.Advance(Mathf.Floor(Time.unscaledDeltaTime*1000)*.001f);
                if(storyCompleted)
                {
                    Require(isolatedDream!=null && !isolatedDream.Created,"Original1122 did not release the real presentation.");
                    Require(Get<Canvas>("canvas").GetComponentsInChildren<Transform>(true).All(t=>t.name!="Original TripDream Portrait Aperture"),"Completed story retained its original aperture.");
                    Get<UnityScenarioPresentationSink>("scenarioPresentation").VoiceStarted-=TrackVoice;
                    isolatedDream.Dispose();isolatedDream=null;Call("StopOriginalScenario",true);
                    var durableAfter=Durable(live);
                    File.WriteAllText(Path.Combine(output,"durable-after-"+storyIndex+".json"),durableAfter);
                    Require(durableAfter==durableBefore,"Seeded TripDream replay changed durable state; compare durable-before/after artifacts.");
                    storyIndex++;
                    if(storyIndex==StoryObjects.Length)
                    {
                        Require(actualVoices>0 && new[]{1,3,4,6}.All(dreamScenes.Contains),"Real stories omitted expected native scene transitions.");
                        Require(verifiedDreamWaits.SetEquals(new uint[] { 1123, 1124, 1129 }),
                            "Real stories omitted a TripDream wait boundary.");
                        phase=4;Finish();return;
                    }
                    phase=1;return;
                }
                if(runtime?.Status==ScenarioRuntimeStatus.Faulted)throw new InvalidOperationException("Seeded VM: "+runtime.Error);
                if(EditorApplication.timeSinceStartup<nextInput)return;nextInput=EditorApplication.timeSinceStartup+.15;
                if(isolatedDream?.Frame?.State==2 && runtime?.PendingTicket?.Kind==ScenarioTicketKind.Dialogue)
                {
                    var scene=(int)isolatedDream.Frame.Scene;
                    if(dreamCaptureScene!=scene){dreamCaptureScene=scene;dreamVisibleSince=EditorApplication.timeSinceStartup;}
                    if(!dreamScenes.Contains(scene))
                    {
                        if(EditorApplication.timeSinceStartup-dreamVisibleSince<.6)return;
                        Capture("original-dream-scene-"+scene);dreamScenes.Add(scene);
                    }
                }
                if(runtime?.PendingTicket?.Kind==ScenarioTicketKind.Dialogue){Call("OnScenarioAdvance");dialogues++;}
                else if(runtime?.PendingTicket?.Kind==ScenarioTicketKind.Choice)
                {var button=Buttons().FirstOrDefault(v=>v.name=="Scenario Choice 1");if(button!=null && ClickVisibleChoice(button))choices++;}
            }
            catch(Exception error){failure=error.ToString();Finish();}
        }
        private static void VerifyDreamWait(NativeCommandContext context, ScenarioCommandResult result)
        {
            var native = (uint)context.Operation.function_id;
            if (native is not (1123 or 1124 or 1129)) return;
            Require(context.Runtime.RegisteredAsyncCommands.LastOrDefault() == native &&
                result.ReturnValue == (uint)context.Arguments.Count &&
                isolatedDream.IsRegisteredWaitPending(native) &&
                result.Ticket?.Label == "cmdAllWait:registeredPresentation",
                $"Original TripDream command {native} did not yield on the registered task.");
            verifiedDreamWaits.Add(native);
        }
        private static void TrackVoice(uint selector) { Call("TravelDreamVoiceStarted",selector); if(isolatedDream?.Created==true)actualVoices++; }
        private static void Set(string field,object value)=>typeof(LovePlusDemoBootstrap).GetField(field,Private).SetValue(demo,value);
        private static string Durable(LovePlusPersistentSession live)=>JsonConvert.SerializeObject(
            LovePlusSaveCodec.Capture(live.Progression,live.ScenarioState,1,DateTimeOffset.UnixEpoch,live.StoryMode));
        private static void Initialize(LovePlusPersistentSession persistent)
        {
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(demo, (Func<DateTime>)(() => fixtureClock));
            portraitTarget = new RenderTexture(720, 1592, 24);
            portraitCameraHost = new GameObject("Travel Portrait Input", typeof(Camera));
            var camera = portraitCameraHost.GetComponent<Camera>(); camera.enabled = false; camera.targetTexture = portraitTarget;
            camera.transform.position = new Vector3(0, 0, -10);
            var canvas = Get<Canvas>("canvas"); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            Call("StopOriginalScenario", true); persistent.StartNewGame(); persistent.Progression.OpeningProfile.SetRoomStyle(1);
            persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            persistent.Progression.FriendMode.Complete(girl);
            persistent.Progression.LoverMode.CompleteConfession(girl, persistent.Progression.Relationship((uint)girl), persistent.Progression.Calendar.OriginalDate);
            persistent.StoryMode.CompleteFriendMode();
            persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(persistent.ScenarioState);
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                LovePlusStoryModeDemoContent.Create()).InitializeLoverHome(enterHome: false, observedTime: fixtureClock);
            persistent.Progression.LoverMode.ApplyClockFeeling(255);
            Call("StartOrContinueStory", true, true);
        }
        private static T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(demo);
        private static object Call(string name, params object[] values) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(demo, values);
        private static IEnumerable<Button> Buttons() => Get<Canvas>("canvas").GetComponentsInChildren<Button>().Where(value => value.IsActive() && value.IsInteractable());
        private static bool Click(string label)
        { var button = Buttons().FirstOrDefault(value => value.transform.parent.name == label); return button != null && ClickVisibleChoice(button); }
        private static int ReadInteger(string name, int fallback, int minimum, int maximum)
        {
            var text = Environment.GetEnvironmentVariable(name); if (string.IsNullOrEmpty(text)) return fallback;
            if (!int.TryParse(text, out var value) || value < minimum || value > maximum) throw new ArgumentException(name);
            return value;
        }
        private static string ReadDisk() => string.Join("\n", Directory.GetFiles(Path.Combine(output, "saves"), "*.json").OrderBy(value => value).Select(File.ReadAllText));
        private static void OnLog(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert || message.StartsWith("LOVEPLUS_TRAVEL_START:") || message.StartsWith("LOVEPLUS_TRAVEL_ABORT:"))
                failure = message + "\n" + stack;
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static void Finish() { if (stopping) return; isolatedDream?.Dispose();isolatedDream=null;stopping = true; EditorApplication.update -= Tick; EditorApplication.isPlaying = false; }
        private static bool ClickVisibleChoice(Button button)
        {
            Canvas.ForceUpdateCanvases();
            var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var rect = (RectTransform)button.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            if (hits.Count == 0 || hits[0].gameObject.GetComponentInParent<Button>() != button) return false;
            pointer.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            return true;
        }

        private static void Capture(string name)
        {
            // ScreenCapture has no backbuffer in batch mode. Render the actual
            // heroine camera, then the existing UI on the same portrait target.
            var canvas = Get<Canvas>("canvas");
            var world = Get<Camera>("worldCamera");
            var oldMode = canvas.renderMode; var oldCamera = canvas.worldCamera;
            var oldPlane = canvas.planeDistance; var oldActive = RenderTexture.active;
            var oldTarget = world.targetTexture; var oldAspect = world.aspect;
            var oldWorldMask = world.cullingMask;
            var uiObjects = canvas.GetComponentsInChildren<Transform>(true);
            var uiLayers = uiObjects.Select(value => value.gameObject.layer).ToArray();
            var target = new RenderTexture(720, 1280, 24);
            var pixels = new Texture2D(720, 1280, TextureFormat.RGBA32, false);
            var cameraHost = new GameObject("Ordinary UI capture", typeof(Camera));
            var camera = cameraHost.GetComponent<Camera>();
            try
            {
                camera.enabled = false; camera.targetTexture = target;
                camera.clearFlags = CameraClearFlags.Depth;
                // External heroine renderers can remain on default layer0;
                // isolate only this capture's Canvas to avoid a second model
                // rendered with the UI camera's unrelated perspective.
                camera.cullingMask = 1 << 31;
                foreach (var item in uiObjects) item.gameObject.layer = 31;
                camera.transform.position = new Vector3(0, 0, -10);
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                canvas.GetComponent<CanvasScaler>().SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();
                world.targetTexture = target; world.aspect = 720f / 1280;
                Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
                world.cullingMask &= ~(1 << 31);
                world.Render(); camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 720, 1280), 0, 0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
                if(name.StartsWith("original-dream-scene-",StringComparison.Ordinal))
                {
                    Require(Get<GameObject>("loverHomeRoot")?.activeInHierarchy!=true,"Home panel occludes the dream artwork.");
                    var aperture=canvas.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Original TripDream Portrait Aperture");
                    var layers=aperture.GetComponentsInChildren<RectTransform>().Where(t=>t.name=="Original TripDream Layers").ToArray();
                    Require(layers.Length==2,"Expected both original face layer graphs.");
                    var colors=pixels.GetPixels32();
                    var groups=layers.Select(layer=>
                    {
                        // Unity returns a native-missing component wrapper in the
                        // Editor; ?? tests CLR null and does not invoke Unity's
                        // existence check. Use its overloaded comparison here.
                        var group=layer.GetComponent<CanvasGroup>();
                        if(group==null)group=layer.gameObject.AddComponent<CanvasGroup>();
                        Require(group!=null,"Cannot create authored-layer visibility control.");
                        return group;
                    }).ToArray();
                    var alphas=groups.Select(group=>group.alpha).ToArray();
                    try
                    {
                        // Render the same composed frame with only authored dream
                        // layers hidden. Home labels/world art cannot satisfy this.
                        foreach(var group in groups)group.alpha=0;
                        Canvas.ForceUpdateCanvases();world.Render();camera.Render();
                        RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,720,1280),0,0);pixels.Apply();
                        var hidden=pixels.GetPixels32();var changed=0;
                        for(var y=250;y<1050;y++)for(var x=40;x<680;x++)
                        {
                            var a=colors[y*720+x];var b=hidden[y*720+x];
                            if(Math.Abs(a.r-b.r)+Math.Abs(a.g-b.g)+Math.Abs(a.b-b.b)>45 &&
                                Math.Max(a.r,Math.Max(a.g,a.b))-Math.Min(a.r,Math.Min(a.g,a.b))>25)changed++;
                        }
                        File.WriteAllText(Path.Combine(output,name+"-visibility.json"),JsonConvert.SerializeObject(new{changedAuthoredColorPixels=changed}));
                        Require(changed>10000,"Original dream layers did not contribute visible artwork: "+changed);
                    }
                    finally
                    {
                        for(var i=0;i<groups.Length;i++)groups[i].alpha=alphas[i];
                        Canvas.ForceUpdateCanvases();
                    }
                }
            }
            finally
            {
                world.targetTexture = oldTarget; world.aspect = oldAspect;
                Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
                world.cullingMask = oldWorldMask;
                for (var index = 0; index < uiObjects.Length; index++) uiObjects[index].gameObject.layer = uiLayers[index];
                canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldPlane;
                RenderTexture.active = oldActive; camera.targetTexture = null;
                target.Release(); UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
