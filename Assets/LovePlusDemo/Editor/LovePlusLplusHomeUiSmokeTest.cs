using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Models;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLplusHomeUiSmokeTest
    {
        private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        private static LovePlusDemoBootstrap demo;
        private static string output,previousRoot,failure,entryDisk;
        private static bool previousStartup,previousOptionsEnabled,stopping;
        private static EnterPlayModeOptions previousOptions;
        private static GameObject portraitCameraHost;
        private static RenderTexture portraitTarget;
        private static int phase,lastFrame,guideClicks,voiceCount,entries,lastState=-1,fixtureGirl,settingsStep;
        private static double deadline,lastProgress,nextInput;
        private static DateTime? fixtureClock;
        private static bool requireScript, requireObento;
        private static Newtonsoft.Json.Linq.JObject obentoPixels;
        private static object winterHandTools;
        private static string obentoSource;
        private static byte?[] obentoSourceCounts;
        private static int expectedObentoMain, obentoSelectionStepMinutes;
        private static bool obentoFeelingPrepared;
        private static DateTime? obentoSelectionClock;
        private static readonly Dictionary<ScenarioRuntime, LovePlus.Scenario.Editor.NativeNameVoiceSmokeTest.SceneNameBindingProbe> nameProbes =
            new Dictionary<ScenarioRuntime, LovePlus.Scenario.Editor.NativeNameVoiceSmokeTest.SceneNameBindingProbe>();
        private static readonly HashSet<int> scriptEntries = new HashSet<int>();
        private static readonly List<object> scriptClocks = new List<object>();
        private static readonly List<object> events=new List<object>();
        private static readonly List<int> heroinePixelCounts=new List<int>();
        private static readonly List<object> objectPixelCounts=new List<object>();
        private static readonly List<object> facePixelBounds=new List<object>();
        private static readonly HashSet<int> capturedEntry = new HashSet<int>();
        private static bool requireAudioSettings;
        private static int audioSettingsChecks;
        private static int loadingFrames, loadingReveals;
        private static int returnedBoundaryChecks;
        private static int whiteTransitionFrames, whiteIntermediateFrames, whiteCoverPhases, whiteRevealPhases;
        private static double nextWhiteCapture;
        private static LovePlusScreenTransition.TransitionPhase lastWhitePhase;
        private static bool observingEntryLoading;
        private static bool menuReview;
        private static bool guideReview, declineGuide;
        private static bool bubblesReview;
        private static double bubblesDeadline;
        private static int bubbleMotionFrames;
        private static double nextBubbleMotionFrame;
        private static bool settingsMenuNeedsClose;
        private static int menuReviewStep;
        private static readonly List<string> menuReviewPages = new List<string>();
        public static void RunMenuReviewFromCommandLine()
        {
            Environment.SetEnvironmentVariable("LOVEPLUS_LPLUS_UI_MENU_REVIEW","1");
            RunFromCommandLine();
        }
        public static void RunBubblesReviewFromCommandLine()
        {
            Environment.SetEnvironmentVariable("LOVEPLUS_LPLUS_UI_BUBBLES_REVIEW","1");
            RunMenuReviewFromCommandLine();
        }
        public static void RunFromCommandLine()
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("L+ UI proof requires graphics, no -nographics or -quit.");
            var clockText=Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_CLOCK");
            fixtureClock=string.IsNullOrWhiteSpace(clockText)?(DateTime?)null:DateTime.Parse(clockText,System.Globalization.CultureInfo.InvariantCulture);
            fixtureGirl=int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_GIRL"),out var selectedGirl)?selectedGirl:0;
            Require(fixtureGirl>=0&&fixtureGirl<3,"L+ fixture girl must be story axis0..2.");
            var selectionStep = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_OBENTO_STEP_MINUTES");
            obentoSelectionStepMinutes = string.IsNullOrEmpty(selectionStep) ? 15 :
                int.Parse(selectionStep, System.Globalization.CultureInfo.InvariantCulture);
            Require(obentoSelectionStepMinutes >= 10 && obentoSelectionStepMinutes <= 60,
                "Obento sampling must respect the original 600-second object cooldown.");
            output=Path.GetFullPath("build/lplus-home-ui/"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(output);
            previousRoot=Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT",Path.Combine(output,"saves"));
            previousStartup=LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests=false;
            previousOptionsEnabled=EditorSettings.enterPlayModeOptionsEnabled;previousOptions=EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled=true;EditorSettings.enterPlayModeOptions=EnterPlayModeOptions.DisableDomainReload;
            phase=guideClicks=voiceCount=entries=settingsStep=0;lastFrame=-1;lastState=-1;failure=null;stopping=false;demo=null;events.Clear();heroinePixelCounts.Clear();facePixelBounds.Clear();capturedEntry.Clear();objectPixelCounts.Clear();
            requireScript = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_REQUIRE_SCRIPT") == "1";
            requireObento = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_REQUIRE_OBENTO") == "1";
            obentoPixels = null;
            winterHandTools = null;
            obentoSource = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_OBENTO_SOURCE");
            var obentoMain = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_OBENTO_MAIN");
            expectedObentoMain = string.IsNullOrEmpty(obentoMain) ? 15 :
                int.Parse(obentoMain, System.Globalization.CultureInfo.InvariantCulture);
            Require(expectedObentoMain >= 6 && expectedObentoMain <= 18,
                "An advanced obento continuation requires an original main dish from 6 to 18.");
            obentoSourceCounts = null;
            requireAudioSettings = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_REQUIRE_AUDIO_SETTINGS") == "1";
            audioSettingsChecks = 0;
            menuReview=Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_MENU_REVIEW")=="1";
            guideReview = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_GUIDE_REVIEW") == "1";
            declineGuide = guideReview && Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_DECLINE_GUIDE") == "1";
            bubblesReview=Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_BUBBLES_REVIEW")=="1";
            bubblesDeadline=nextBubbleMotionFrame=0;bubbleMotionFrames=0;
            menuReviewStep=0;menuReviewPages.Clear();settingsMenuNeedsClose=false;
            loadingFrames=loadingReveals=0;observingEntryLoading=false;
            returnedBoundaryChecks=0;
            whiteTransitionFrames=whiteIntermediateFrames=whiteCoverPhases=whiteRevealPhases=0;
            nextWhiteCapture=0;lastWhitePhase=LovePlusScreenTransition.TransitionPhase.Idle;
            obentoFeelingPrepared = false;
            obentoSelectionClock = null;
            Require(string.IsNullOrEmpty(obentoSource) || requireObento && fixtureClock.HasValue,
                "An obento continuation needs its actual date and obento proof.");
            nameProbes.Clear(); scriptEntries.Clear(); scriptClocks.Clear();
            ResetLifecycleProof();
            ResetActivityBoundary();
            ResetPresentationReview();
            BeginHairHistory();
            AssetDatabase.DisallowAutoRefresh();EditorApplication.LockReloadAssemblies();
            Application.logMessageReceived+=OnLog;EditorApplication.playModeStateChanged+=Changed;EditorApplication.isPlaying=true;
        }
        private static void Changed(PlayModeStateChange state)
        {
            if(state==PlayModeStateChange.EnteredPlayMode)
            {deadline=EditorApplication.timeSinceStartup+(guideReview ? 180 : 1200);lastProgress=EditorApplication.timeSinceStartup;EditorApplication.update+=Tick;}
            else if(state==PlayModeStateChange.EnteredEditMode&&stopping)
            {
                EditorApplication.playModeStateChanged-=Changed;Application.logMessageReceived-=OnLog;
                EditorApplication.UnlockReloadAssemblies();AssetDatabase.AllowAutoRefresh();
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT",previousRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests=previousStartup;
                EditorSettings.enterPlayModeOptionsEnabled=previousOptionsEnabled;EditorSettings.enterPlayModeOptions=previousOptions;
                LovePlusScriptTextBankUiProbe.Flush(output);
                File.WriteAllText(Path.Combine(output,"report.json"),JsonConvert.SerializeObject(new{passed=failure==null,failure,fixtureGirl,fixtureClock,phase,guideClicks,voiceCount,entries,settingsStep,requireScript,scriptBindings=nameProbes.Count,scriptEntries,scriptClocks,events,heroinePixelCounts,facePixelBounds,objectPixelCounts,
                    lifecycle=LifecycleResult(),activityBoundary=ActivityBoundaryResult(),requireObento,obentoSource,expectedObentoMain,obentoSelectionStepMinutes,obentoPixels,winterHandTools,requireAudioSettings,audioSettingsChecks,loadingFrames,loadingReveals,whiteTransitionFrames,whiteIntermediateFrames,whiteCoverPhases,whiteRevealPhases,returnedBoundaryChecks,menuReview,menuReviewStep,menuReviewPages,guideReview,declineGuide,scope="Explicit completed-relationship/clock fixture, actual Home L+ guide, exit and reload. The broader run additionally exercises activity, voices and settings. Optional lifecycle proof controls completion of real resource preparation. No natural qualification or Android proof."},Formatting.Indented));
                Debug.Log((failure==null?"LOVEPLUS_LPLUS_HOME_UI_OK: ":"LOVEPLUS_LPLUS_HOME_UI_FAILED: "+failure)+output);
                EditorApplication.Exit(failure==null?0:1);
            }
        }
        private static void Tick()
        {
            try
            {
                if(failure!=null)throw new InvalidOperationException(failure);
                if(lastFrame==Time.frameCount)return;lastFrame=Time.frameCount;
                Require(EditorApplication.timeSinceStartup<deadline,"L+ UI deadline exceeded.");
                if(demo==null)demo=UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if(demo==null||!Get<bool>("demoInitialized"))return;
                LovePlusScriptTextBankUiProbe.Observe(demo, output);
                var persistent=Get<LovePlusPersistentSession>("persistentSession");
                if(phase==0){
                    Set("lplusEditorHomeReady",(Action)(()=>
                    {
                        //Verify at the completed page/save boundary, before the
                        //one-second reveal lets ordinary RT Home timers advance.
                        var before=Snapshot(persistent);
                        Require(persistent.TryLoad(),"L+ completed exit did not save.");
                        Require(before==Snapshot(persistent),"L+ save/reload changed progress at its return boundary.");
                        returnedBoundaryChecks++;
                        Require(Get<GameObject>("dialogueRoot").transform.Find("Original Top Bar").gameObject.activeSelf,
                            "Ordinary story title bar did not restore on return from L+.");
                    }));
                    if(fixtureClock.HasValue)
                    {
                        Set("lplusEditorClock", (Func<DateTime>)(()=>fixtureClock.Value));
                        Set("loverEditorClock", (Func<DateTime>)(()=>fixtureClock.Value));
                    }
                    Initialize(persistent);
                    if (requireAudioSettings)
                    {
                        var settings = Get<LovePlusGameSettingsState>("gameSettings");
                        settings.BgmVolume = .43f; settings.SoundEffectVolume = .62f; settings.VoiceVolume = .71f;
                        Call("ApplyGameSettings");
                    }
                    Get<UnityScenarioPresentationSink>("scenarioPresentation").VoiceStarted+=Voice;phase=1;return;}
                if (requireAudioSettings)
                {
                    var audio = Get<UnityScenarioAudioSink>("audioPresentation");
                    Require(Mathf.Approximately(audio.UserVolume(ScenarioAudioBus.BackgroundMusic), .43f) &&
                        Mathf.Approximately(audio.UserVolume(ScenarioAudioBus.SoundEffect), .62f) &&
                        Mathf.Approximately(audio.UserVolume(ScenarioAudioBus.Environment), .62f) &&
                        Mathf.Approximately(Get<AudioSource>("dialogueAudioSource").volume, .71f),
                        "L+ entry, settings, return or reload overwrote actual user audio settings.");
                    audioSettingsChecks++;
                }
                if (Get<LovePlusStoryModeSession>("storyModeSession")?.IsExecutingLoverHomeInterrupt == true)
                {
                    var homeVm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                    Require(homeVm?.Status != ScenarioRuntimeStatus.Faulted, "Home event around L+ failed: " + homeVm?.Error);
                    if (EditorApplication.timeSinceStartup < nextInput) return;
                    nextInput = EditorApplication.timeSinceStartup + .15;
                    if (homeVm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
                    return;
                }
                var session=Get<LovePlusLplusHomeSession>("lplusHomeSession");
                if (session != null)
                {
                    Require(!Get<GameObject>("dialogueRoot").transform.Find("Original Top Bar").gameObject.activeSelf,
                        "L+ re-enabled the ordinary story title bar, including during script dialogue.");
                    Require(!Get<GameObject>("dialogueRoot").transform.Find("Original Status Bar").gameObject.activeSelf,
                        "L+ re-enabled the ordinary TYPE/FEELING footer during dialogue.");
                    if (Get<Text>("dialogueLineText").gameObject.activeInHierarchy)
                    {
                        var actions = Get<LovePlusLplusHomePanel>("lplusHomePanel").Root.GetComponentsInChildren<Button>()
                            .Where(x => x.name is "Lplus Exit" or "Lplus Tools");
                        Require(!actions.Any(), "L+ footer is visible during actual script dialogue.");
                        if (!File.Exists(Path.Combine(output, "lplus-dialogue.png"))) Capture("lplus-dialogue");
                    }
                }
                var home=Get<GameObject>("loverHomeRoot");
                if (DriveActivityBoundary(session, home)) return;
                if (DrivePresentationReview(session)) return;
                ObserveWhiteTransition();
                if(Get<bool>("lplusEntering"))return;
                if(session!=null && entryDisk==null)
                {
                    //Entry is asynchronous: BeginLplusHomeCheckpoint saves the
                    //actual Home boundary after the covering frame is rendered.
                    var entryDocument=new LovePlusJsonSaveStore(Path.Combine(output,"saves")).Load(persistent.SlotName);
                    var entryState=LovePlusSaveCodec.Restore(entryDocument);
                    Require(entryDocument.scheduled_event_checkpoint==null&&entryState.Progression.IsAtEventBoundary,
                        "L+ entry wrote an in-progress task to disk instead of its Home boundary.");
                    entryDisk=JsonConvert.SerializeObject(entryDocument);
                }
                if(DriveLifecycleProof(persistent,session,home))return;
                if(phase==1||phase==3)
                {
                    if(home==null||!home.activeInHierarchy)return;
                    if (obentoSourceCounts != null && !obentoFeelingPrepared)
                    {
                        persistent.Progression.LoverMode.ApplyDateFeelingLevel(4);
                        obentoFeelingPrepared = true;
                    }
                    var button=Get<Button>("loverHomeLplusButton");
                    if(!ClickVisibleChoice(button))return;
                    entryDisk=null;
                    entries++;phase=phase==1?2:4;nextInput=EditorApplication.timeSinceStartup+1;return;
                }
                if(session==null)
                {
                    if(Get<LovePlusScreenTransition>("lplusTransition").IsRunning)return;
                    Require(home!=null&&home.activeInHierarchy,"L+ vanished before Home return.");
                    Require(Get<GameObject>("loverRoomShellRoot")?.activeInHierarchy == true,
                        "Home room shell did not return after L+.");
                    Require(persistent.ScenarioState.ReadNativeValue(LovePlusLplusHomeSession.GuideStateKey)==1,"L+ guide did not persist at completed exit.");
                    Require(returnedBoundaryChecks==entries,"L+ return boundary was not saved/reloaded on each visit.");
                    if (guideReview)
                    {
                        Require(guideClicks == (declineGuide ? 1 : 6), "Unexpected number of L+ guide pages.");
                        if (phase == 2)
                        {
                            phase = 3;
                            Call("RecreateStoryModeSession");
                            Call("ShowLoverHome");
                            return;
                        }
                        Require(entries == 2, "L+ guide review did not reenter after the saved result.");
                        Capture("guide-returned-reloaded");
                        Finish();
                        return;
                    }
                    Require(!Get<UnityScenarioAudioSink>("audioPresentation").IsModeMuted(ScenarioAudioBus.SoundEffect) &&
                        !Get<UnityScenarioAudioSink>("audioPresentation").IsModeMuted(ScenarioAudioBus.Environment), "L+ output mute leaked after task exit.");
                    Require(new LovePlusLplusSettings(persistent.ScenarioState).EffectsEnabled == (phase==4), "L+ settings save/reload did not retain the confirmed value.");
                    foreach (var probe in nameProbes.Values) probe.VerifyReleased(Get<UnityScenarioPresentationSink>("scenarioPresentation"));
                    if (requireObento)
                    {
                        Require(obentoPixels != null && guideClicks == 6 && scriptEntries.Contains(1),
                            "The actual L+ entry did not finish the obento scene with visible food.");
                        if (obentoSourceCounts != null)
                            Require(winterHandTools != null, "The advanced obento did not render the original temporary food piece.");
                        Require(Get<LovePlusLoverFoodPresenter>("loverDateFoodPresenter") == null,
                            "The returned L+ task retained its food presenter.");
                        if (obentoSourceCounts != null)
                            Require(ObentoCounts(persistent.ScenarioState).SequenceEqual(obentoSourceCounts),
                                "Reusing an obento changed its acquisition history.");
                        Capture("obento-returned-reloaded");
                        Finish(); return;
                    }
                    if(phase==2)
                    {
                        if (requireScript && fixtureClock.HasValue) fixtureClock = fixtureClock.Value.AddMinutes(11);
                        phase=3;Call("RecreateStoryModeSession");Call("ShowLoverHome");return;
                    }
                    Require(!requireScript || scriptEntries.SetEquals(new[] { 1, 2 }) && nameProbes.Count >= 2,
                        "L+ did not execute original script VMs on both real entries.");
                    Require(loadingFrames>0&&loadingReveals==2,"L+ did not cover and safely reveal both entries.");
                    Require(whiteCoverPhases==4 && whiteRevealPhases==4 && whiteIntermediateFrames>4,
                        "Entry/exit must each gradually cover and reveal on both visits.");
                    Require(!menuReview || menuReviewStep==(bubblesReview?17:15),"L+ menu review did not visit all requested pages.");
                    Require(guideClicks==6&&voiceCount>=3&&entries==2&&settingsStep==9,"L+ skipped guide/voice/reentry coverage.");
                    Capture("returned-reloaded");Finish();return;
                }
                Require(Get<GameObject>("loverRoomShellRoot")?.activeInHierarchy != true,
                    "Home room shell covers the independent L+ scene.");
                var transition=Get<LovePlusScreenTransition>("lplusTransition");
                var loading=!Get<bool>("lplusEntryRevealed") && transition.IsCovered ? transition.Surface.gameObject : null;
                if(loading!=null)
                {
                    var image=loading.GetComponent<Image>();
                    var loadingCanvas=loading.GetComponent<Canvas>();
                    var rect=(RectTransform)loading.transform;
                    Require(loading.activeInHierarchy && image.color==Color.white && image.raycastTarget &&
                        rect.anchorMin==Vector2.zero && rect.anchorMax==Vector2.one &&
                        rect.offsetMin==Vector2.zero && rect.offsetMax==Vector2.zero &&
                        loadingCanvas.overrideSorting && loadingCanvas.sortingOrder>Get<Canvas>("canvas").sortingOrder &&
                        loading.GetComponent<GraphicRaycaster>()!=null,
                        "L+ loading must cover the whole viewport and block input above the baseline actor: "+
                        "active="+loading.activeInHierarchy+" color="+image.color+" ray="+image.raycastTarget+
                        " anchors="+rect.anchorMin+"/"+rect.anchorMax+" offsets="+rect.offsetMin+"/"+rect.offsetMax);
                    if(!observingEntryLoading)Capture("loading-entry-"+entries);
                    observingEntryLoading=true;loadingFrames++;
                }
                else if(observingEntryLoading)
                {
                    var actor=Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                    Require(!actor.IsAppearanceLoading && !actor.IsMotionStartPending && actor.HasVisiblePublishedAppearance,
                        "L+ revealed the actor before its outfit and first motion were ready.");
                    observingEntryLoading=false;loadingReveals++;
                }
                if(lastState!=session.NativeState)
                {events.Add(new{state=session.NativeState,activity=session.Current.Activity,mode=session.Current.Mode,clock=session.Current.Clock});lastState=session.NativeState;}
                if(EditorApplication.timeSinceStartup-lastProgress>25)
                {lastProgress=EditorApplication.timeSinceStartup;Debug.Log("LOVEPLUS_LPLUS_UI_PROGRESS: state="+session.NativeState+" activity="+session.Current.Activity+" voices="+voiceCount);}
                if(EditorApplication.timeSinceStartup<nextInput)return;
                var buttons=Get<Canvas>("canvas").GetComponentsInChildren<Button>().Where(x=>x.IsActive()&&x.IsInteractable()).ToArray();
                var guide=buttons.FirstOrDefault(x=>x.name=="Lplus Guide Continue"||x.name=="Lplus Notification Continue");
                if (guide != null)
                {
                    var isTutorial = guide.name == "Lplus Guide Continue";
                    if (isTutorial)
                    {
                        Require(!guideReview || entries == 1, "A read guide reappeared after reentry.");
                        CheckGuideDialog(guide, guideClicks + 1);
                        if (declineGuide && guideClicks == 0)
                            guide = guide.GetComponentInParent<LovePlusInformationDialog>().CancelButton;
                    }
                    Capture("guide-" + guideClicks);
                    if (ClickVisibleChoice(guide))
                    {
                        if (isTutorial) guideClicks++;
                        nextInput = EditorApplication.timeSinceStartup + .3;
                    }
                    return;
                }
                if (guideReview && session.CanExit)
                {
                    var exit = buttons.Single(x => x.name == "Lplus Exit");
                    if (ClickVisibleChoice(exit)) nextInput = EditorApplication.timeSinceStartup + .3;
                    return;
                }
                if(DriveSettings(session,buttons))return;
                if(DriveMenuReview(session,buttons))return;
                if(bubblesReview && entries==1 && menuReviewStep>=17 && session.CanEndConversation)
                {
                    var end=buttons.FirstOrDefault(x=>x.name=="Lplus Exit");
                    var stateBefore=session.NativeState;var modeBefore=session.Conversation.KeywordMode;
                    if(end!=null && ClickVisibleChoice(end))
                    {
                        events.Add(new{endConversationClick=true,stateBefore,modeBefore,frame=Time.frameCount});
                        nextInput=EditorApplication.timeSinceStartup+.3;
                    }
                    return;
                }
                ObserveScriptNames(persistent);
                var runtime=Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                ObserveObento(runtime);
                if (obentoSourceCounts != null && obentoPixels == null && session.CanExit)
                    Require(session.Current.Activity == 10, "The original lunch activity ended without a visible obento.");
                if (obentoSourceCounts != null && obentoPixels == null && obentoSelectionClock.HasValue && session.CanExit)
                {
                    // The original object cooldown is 600 seconds. A 15-minute
                    // QA step aliases the level4 selector's minute/second cycle;
                    // sample other legal windows with the original selector and RNG draws.
                    var nextLunchSelection = obentoSelectionClock.Value.AddMinutes(obentoSelectionStepMinutes);
                    Require(nextLunchSelection.Hour < 15, "The original lunch window ended without a visible obento.");
                    fixtureClock = nextLunchSelection;
                    obentoSelectionClock = null;
                }
                if(runtime?.PendingTicket?.Kind==ScenarioTicketKind.Dialogue){Call("OnScenarioAdvance");nextInput=EditorApplication.timeSinceStartup+.15;return;}
                if(runtime?.PendingTicket?.Kind==ScenarioTicketKind.Choice)
                {var choice=buttons.FirstOrDefault(x=>x.name=="Scenario Choice 1");if(choice!=null)ClickVisibleChoice(choice);return;}
                if(runtime?.PendingTicket?.Kind==ScenarioTicketKind.Touch){ScenarioTouchUiDriver.TryPressBody(Get<UnityScenarioTouchSink>("touchPresentation"));return;}
                if(session.CanExit && capturedEntry.Add(entries)) Capture("idle-entry-"+entries);
                if(session.CanExit && voiceCount >= (phase==2?2:3) && (!requireScript || scriptEntries.Contains(entries)) && (!requireObento || obentoPixels != null))
                {Capture("idle-before-exit-"+entries);if(Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_HAIR_DIAGNOSTICS")=="1")CaptureHairDiagnostics();var exit=buttons.Single(x=>x.name=="Lplus Exit");if(ClickVisibleChoice(exit))nextInput=EditorApplication.timeSinceStartup+.3;}
            }
            catch(Exception error){failure=error.ToString();Finish();}
        }
        private static void ObserveObento(ScenarioRuntime runtime)
        {
            if (!requireObento || runtime == null ||
                Get<UnityScenarioScreenSink>("screenPresentation").OverlayAlpha > .01f) return;
            var pending = Get<object>("lplusPendingScript");
            if (pending == null) return;
            var manager = (LovePlusLoverFoodManagerState)pending.GetType().GetField("FoodManager").GetValue(pending);
            var presenter = Get<LovePlusLoverFoodPresenter>("loverDateFoodPresenter");
            if (manager == null || !manager.IsLunchBox || !manager.FoodsetVisible ||
                !manager.FoodsetPresentationReady || presenter == null) return;
            if (obentoPixels != null)
            {
                if (winterHandTools == null && obentoSourceCounts != null &&
                    manager.TemporaryFood?.PresentationReady == true && presenter.TemporaryPieceVisible)
                    ObserveWinterHandTools(presenter, manager.TemporaryFood);
                return;
            }
            if (runtime.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return;
            var table = Get<LovePlusLplusSceneObjectPresenter>("lplusSceneObjects");
            Require(table.CurrentResource == 0x09da0014 && table.VisibleObject?.activeInHierarchy == true,
                "The actual obento script did not display its original table.");
            var root = (Transform)typeof(LovePlusLoverFoodPresenter).GetField("foodsetRoot", Private).GetValue(presenter);
            Require(root != null, "The obento model root is missing.");
            var originalHeight = new[] { 104f, 100f, 108f }[fixtureGirl];
            Require(manager.FoodsetPosition.SequenceEqual(new[] { 0f, originalHeight, 51f }),
                "The obento script did not apply native582's original placement.");
            if (obentoSourceCounts != null)
                Require((manager.Foodset >> 14 & 63) == expectedObentoMain, "The acquired advanced obento was not reused.");
            var frames = new Newtonsoft.Json.Linq.JArray();
            foreach (var height in new[] { 1280, 1592 })
            {
                var name = "lplus-obento-visible-" + height;
                LovePlusScenarioCapture.Capture(demo, output, name, 720, height);
                var frame = LovePlusLoverHomeUiSmokeTest.VerifyObentoPixelPair(demo, output, runtime,
                    root, manager, name, false, 720, height, verifyRestored: true);
                var bounds = frame["visibleBounds"].ToObject<int[]>();
                Require(bounds[0] > 2 && bounds[2] < 717, "The edible model is clipped at the portrait edge.");
                frames.Add(frame);
            }
            obentoPixels = new Newtonsoft.Json.Linq.JObject
                { ["packed"] = manager.Foodset, ["table"] = table.CurrentResource, ["frames"] = frames };
            var casual = Get<LovePlusFashionPresentationController>("fashionPresentation").CaptureLplusCasual((uint)fixtureGirl);
            Require(casual != null && casual.Cloth[0] >= 0, "L+ lunch did not prepare its original private clothing.");
            if (obentoSourceCounts != null && fixtureGirl == 2)
                obentoPixels["handLongestEdgeMeters"] = VerifyWinterHandSkin();
        }

        private static void ObserveWinterHandTools(LovePlusLoverFoodPresenter presenter,
            LovePlusLoverFoodManagerData.TemporaryFood descriptor)
        {
            var fashion = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            if (fashion.MotionPhaseFrame <= 0f) return;
            var camera = Get<LovePlusCameraPresentationController>("cameraPresentation");
            var originalCamera = new[] { 11u, 96u, 178u }[fixtureGirl];
            Require(camera.CurrentSelector == originalCamera, "Winter obento tool frame lost the original scripted camera.");
            var actor = fashion.ActiveVisual;
            var bones = actor.GetComponent<LovePlusModelIdentity>().BoneTransforms();
            var matrices = actor.GetComponent<LovePlusNativeBoneMatrices>();
            var models = (List<LovePlusLoadedDebugModel>)typeof(LovePlusLoverFoodPresenter)
                .GetField("temporaryModels", Private).GetValue(presenter);
            Require(models.Count > 0 && models.Count == descriptor.ModelIds.Count, "Winter obento temporary model count differs.");
            var expected = new Matrix4x4[models.Count];
            var actual = new Matrix4x4[models.Count];
            for (var index = 0; index < models.Count; index++)
            {
                var model = models[index].Container.transform;
                var attachment = model.GetComponentInParent<LovePlusFoodBoneAttachment>();
                Require(attachment != null && model.gameObject.activeInHierarchy, "Winter obento tool is not visibly attached.");
                attachment.Sample();
                var bone = bones[checked((int)descriptor.ModelAuxiliaryValues[index])];
                expected[index] = actor.transform.localToWorldMatrix * LovePlusNativeBoneMatrices.Unity(matrices.World(bone));
                actual[index] = model.localToWorldMatrix;
                for (var component = 0; component < 16; component++)
                    Require(Mathf.Abs(actual[index][component] - expected[index][component]) < .0005f,
                        "Winter obento hand-tool attachment lost the original affine matrix.");
            }
            var renderers = models.SelectMany(model => model.Container.GetComponentsInChildren<Renderer>())
                .Where(renderer => renderer.enabled).ToArray();
            Require(renderers.Length > 0, "Winter obento tool model has no visible renderers.");
            foreach (var height in new[] { 1280, 1592 })
            {
                var name = "winter-hand-tools-" + height;
                LovePlusScenarioCapture.Capture(demo, output, name, 720, height);
                try
                {
                    foreach (var renderer in renderers) renderer.enabled = false;
                    LovePlusScenarioCapture.Capture(demo, output, name + "-hidden", 720, height);
                }
                finally { foreach (var renderer in renderers) renderer.enabled = true; }
            }
            float[] Matrix(Matrix4x4 value) => Enumerable.Range(0, 16).Select(index => value[index]).ToArray();
            winterHandTools = new { camera = camera.CurrentSelector, motion = fashion.CurrentMotionSelector,
                resource = fashion.CurrentMotion, frame = fashion.MotionPhaseFrame, descriptor.Element, descriptor.Field, descriptor.ModelIds,
                descriptor.ModelAuxiliaryValues, descriptor.PieceModelId, expected = expected.Select(Matrix).ToArray(),
                actual = actual.Select(Matrix).ToArray() };
        }

        private static float VerifyWinterHandSkin()
        {
            var fashion = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            var bones = fashion.ActiveVisual.GetComponent<LovePlusModelIdentity>().BoneTransforms();
            Require(bones.TryGetValue(148, out var handBone) && handBone.name == "bone_61",
                "Obento did not use the visible hair controller's logical hand bone.");
            var matrices = fashion.ActiveVisual.GetComponent<LovePlusNativeBoneMatrices>();
            var originals = (Dictionary<Transform, Transform>)typeof(LovePlusNativeBoneMatrices)
                .GetField("originals", Private).GetValue(matrices);
            var baked = new Mesh();
            var longest = 0f;
            try
            {
                foreach (var renderer in fashion.PublishedDrawOwners[0].Renderers.OfType<SkinnedMeshRenderer>())
                {
                    var palette = renderer.bones;
                    bool IsHand(int slot)
                    {
                        var bone = palette[slot];
                        if (originals.TryGetValue(bone, out var original)) bone = original;
                        return bone == handBone || bone == bones[147];
                    }
                    var handVertices = renderer.sharedMesh.boneWeights.Select(weight =>
                        weight.weight0 > 0 && IsHand(weight.boneIndex0) ||
                        weight.weight1 > 0 && IsHand(weight.boneIndex1) ||
                        weight.weight2 > 0 && IsHand(weight.boneIndex2) ||
                        weight.weight3 > 0 && IsHand(weight.boneIndex3)).ToArray();
                    if (!handVertices.Any(value => value)) continue;
                    renderer.BakeMesh(baked);
                    var vertices = baked.vertices;
                    for (var submesh = 0; submesh < baked.subMeshCount; submesh++)
                    {
                        var indices = baked.GetIndices(submesh);
                        for (var index = 0; index < indices.Length; index += 3)
                        {
                            if (!handVertices[indices[index]] && !handVertices[indices[index + 1]] &&
                                !handVertices[indices[index + 2]]) continue;
                            for (var corner = 0; corner < 3; corner++)
                                longest = Mathf.Max(longest, Vector3.Distance(vertices[indices[index + corner]],
                                    vertices[indices[index + (corner + 1) % 3]]));
                        }
                    }
                }
                // The original hand mesh has a 1.824 cm longest edge. Allow
                // for animation while rejecting the 1.077 m root fallback.
                Require(longest > 0f && longest < .10f, $"Obento hand mesh stretched to {longest:F4} m.");
                return longest;
            }
            finally { UnityEngine.Object.DestroyImmediate(baked); }
        }

        private static void ObserveScriptNames(LovePlusPersistentSession persistent)
        {
            var sink = Get<UnityScenarioPresentationSink>("scenarioPresentation");
            var runtime = Get<ScenarioRuntime>("lplusScriptRuntime");
            if (runtime == null)
            {
                foreach (var probe in nameProbes.Values) probe.VerifyReleased(sink);
                return;
            }
            if (!nameProbes.ContainsKey(runtime))
            {
                foreach (var probe in nameProbes.Values) probe.VerifyReleased(sink);
                var selected = runtime.ScriptInputClock.Value;
                nameProbes.Add(runtime, new LovePlus.Scenario.Editor.NativeNameVoiceSmokeTest.SceneNameBindingProbe(
                    sink, Get<LovePlusDialogueTextResolver>("dialogueTextResolver"), runtime.GameState,
                    persistent.Progression.LoverMode, persistent.StoryMode.Profile, selected));
                if (scriptEntries.Add(entries) && fixtureClock.HasValue)
                    fixtureClock = fixtureClock.Value.AddMinutes(2); //Controlled clock advances while the actual VM waits.
                var row = Get<LovePlusLplusObjectSelector.Selection>("lplusObjectSelection")?.Row;
                if (obentoSourceCounts != null && row.HasValue)
                {
                    obentoSelectionClock = selected;
                    Debug.Log($"LOVEPLUS_LPLUS_OBENTO_SELECTION: row={row.Value}, clock={selected:O}");
                }
                scriptClocks.Add(new { entries, selected, now = fixtureClock, row });
                Capture("original-script-entry-" + entries + "-" + nameProbes.Count);
            }
            var ownerClock = (DateTime?)typeof(LovePlusDemoBootstrap).GetProperty("CurrentLoverScriptTime", Private).GetValue(demo);
            Require(ownerClock == runtime.ScriptInputClock && runtime.LoverHistoryDate == ownerClock,
                "L+ callbacks/history used live task time instead of the script selection snapshot.");
            Require(Get<Coroutine>("lplusScriptCoroutine") == null,
                "L+ retained a completed resource loader as its busy owner.");
        }

        private static bool DriveSettings(LovePlusLplusHomeSession session, Button[] buttons)
        {
            var step=settingsStep;
            var tools=Get<LovePlusLplusToolPanel>("lplusToolsPanel");
            if(settingsMenuNeedsClose && tools!=null && !tools.Complete)
            {
                var back=buttons.FirstOrDefault(x=>x.name=="Lplus Tool Back");
                if(back!=null && ClickVisibleChoice(back))nextInput=EditorApplication.timeSinceStartup+.3;
                return true;
            }
            settingsMenuNeedsClose=false;
            if((entries==1&&step>=6)||(entries==2&&step>=9))return false;
            string target;
            switch(step)
            {
                case 0: case 3: case 6:
                    if(tools==null || tools.Complete)
                    {
                        if(!session.CanOpenTools)return false;
                        Require(session.Settings.EffectsEnabled==(step!=6),"L+ settings baseline/reload changed.");
                        target="Lplus Tools";
                    }
                    else if(tools.Menu.Page==LovePlusLplusToolMenu.PageKind.Main)target="Lplus Tool Item 0";
                    else
                    {
                        Require(tools.Menu.Page==LovePlusLplusToolMenu.PageKind.Settings,"Settings navigation opened another page.");
                        settingsStep++;return true;
                    }
                    break;
                case 1: case 4: case 7:target="Lplus Tool Setting 1";break;
                case 2:target="Lplus Tool Settings Cancel";break;
                default:target="Lplus Tool Settings Apply";break;
            }
            var button=buttons.FirstOrDefault(x=>x.name==target);
            if(button==null)return true;
            if(step==1||step==4||step==7)Capture("settings-open-"+entries+"-"+step);
            if(!ClickVisibleChoice(button))return true;
            if(step is 2 or 5 or 8)settingsMenuNeedsClose=true;
            if(step is not (0 or 3 or 6))settingsStep++;
            nextInput=EditorApplication.timeSinceStartup+.3;
            events.Add(new{settingsStep,action=target,enabled=session.Settings.EffectsEnabled,state=session.NativeState});
            if(step==1||step==4||step==7)
                Require(session.Settings.EffectsEnabled==(step!=7),"Unconfirmed L+ checkbox wrote durable settings.");
            if(step==2)Require(session.Settings.EffectsEnabled,"Cancelling settings changed the option.");
            if(step==5||step==8)
            {
                var enabled=step==8;var audio=Get<UnityScenarioAudioSink>("audioPresentation");
                Require(session.Settings.EffectsEnabled==enabled &&
                    audio.IsModeMuted(ScenarioAudioBus.SoundEffect)!=enabled &&
                    audio.IsModeMuted(ScenarioAudioBus.Environment)!=enabled &&
                    !audio.IsModeMuted(ScenarioAudioBus.BackgroundMusic),"L+ setting did not update only the actual SE/environment outputs.");
                var disk=JsonConvert.SerializeObject(new LovePlusJsonSaveStore(Path.Combine(output,"saves")).Load(Get<LovePlusPersistentSession>("persistentSession").SlotName));
                Require(disk==entryDisk,"L+ option escaped its uncommitted task checkpoint.");
                Capture("settings-applied-"+entries);
            }
            return true;
        }
        private static bool DriveMenuReview(LovePlusLplusHomeSession session, Button[] buttons)
        {
            if(!menuReview || entries!=1 || menuReviewStep>=(bubblesReview?17:15))return false;
            string target;
            switch(menuReviewStep)
            {
                case 0:
                    if(!session.CanOpenTools)return false;
                    CaptureMenuReview("home");CaptureHudReview();target="Lplus Tools";break;
                case 1:CaptureMenuReview("menu");target="Lplus Tool Item 0";break;
                case 2:
                    Require(Get<LovePlusLplusToolPanel>("lplusToolsPanel").Root.GetComponentsInChildren<Button>()
                        .Single(x=>x.name=="Lplus Tool Setting 0").interactable,"Speech recognition setting was not selectable.");
                    CaptureMenuReview("settings");target="Lplus Tool Settings Cancel";break;
                case 3:target="Lplus Tool Item 1";break;
                case 4:CaptureMenuReview("requests");target="Lplus Tool Back";break;
                case 5:target="Lplus Tool Item 2";break;
                case 6:CaptureMenuReview("games");target="Lplus Tool Back";break;
                case 7:target="Lplus Tool Item 1";break;
                case 8:target="Lplus Tool Item 9";break;
                case 9:
                    var timerMenu=Get<LovePlusLplusToolPanel>("lplusToolsPanel").Menu;
                    if(timerMenu.DraftClock.Minute!=28)
                    {
                        if(ClickVisibleChoice(buttons.Single(x=>x.name=="Lplus Clock Plus 1")))
                            nextInput=EditorApplication.timeSinceStartup+.08;
                        return true;
                    }
                    CaptureMenuReview("timer-editor");target="Lplus Tool Clock Back";break;
                case 10:target="Lplus Tool Item 1";break;
                case 11:target="Lplus Tool Item 10";break;
                case 12:
                    var alarmMenu=Get<LovePlusLplusToolPanel>("lplusToolsPanel").Menu;
                    if((alarmMenu.DraftAlarmDays & LovePlusLplusTimeTools.AlarmDays.EveryDay)==0)
                    {
                        if(ClickVisibleChoice(buttons.Single(x=>x.name=="Lplus Tool Alarm Day 0")))
                            nextInput=EditorApplication.timeSinceStartup+.1;
                        return true;
                    }
                    target="Lplus Tool Alarm Days Apply";break;
                case 13:CaptureMenuReview("alarm-editor");target="Lplus Tool Clock Back";break;
                case 15:
                    if(bubblesDeadline==0)bubblesDeadline=EditorApplication.timeSinceStartup+45;
                    var bubble=buttons.FirstOrDefault(x=>x.name.StartsWith("Lplus Keyword Bubble "));
                    Require(EditorApplication.timeSinceStartup<bubblesDeadline,
                        "No qualified visible bubble: state="+session.NativeState+" choices="+
                        string.Join("/",session.Conversation.Choices.Select(x=>x.Caption)));
                    if(bubble==null)return session.CanOpenTools;
                    if(bubbleMotionFrames<16)
                    {
                        if(EditorApplication.timeSinceStartup>=nextBubbleMotionFrame)
                        {
                            LovePlusScenarioCapture.Capture(demo,output,"bubble-motion-"+bubbleMotionFrames.ToString("000"),720,1280);
                            events.Add(new{bubbleMotionFrame=bubbleMotionFrames,time=EditorApplication.timeSinceStartup});
                            bubbleMotionFrames++;nextBubbleMotionFrame=EditorApplication.timeSinceStartup+.25;
                        }
                        return true;
                    }
                    CaptureMenuReview("bubbles");
                    if(ClickVisibleChoice(bubble))
                    {menuReviewStep++;nextInput=EditorApplication.timeSinceStartup+.08;}
                    return true;
                case 16:
                    CaptureMenuReview("bubbles-selected");
                    Require(session.HasPendingKeywordTouch,"Bubble click did not enter its native 300ms selection wait.");
                    menuReviewStep++;nextInput=EditorApplication.timeSinceStartup+.4;return true;
                default:target="Lplus Tool Back";break;
            }
            var button=buttons.FirstOrDefault(x=>x.name==target);
            Require(button!=null,"Actual L+ menu navigation lost "+target);
            if(ClickVisibleChoice(button))
            {
                if(target=="Lplus Tools")
                    Require(!Get<LovePlusLplusHomePanel>("lplusHomePanel").Root.GetComponentsInChildren<Button>()
                        .Any(x=>x.name is "Lplus Exit" or "Lplus Tools"),
                        "Opening L+ tools left the main footer visible for the input frame.");
                menuReviewStep++;nextInput=EditorApplication.timeSinceStartup+.3;
            }
            return true;
        }
        private static void ObserveWhiteTransition()
        {
            var transition=Get<LovePlusScreenTransition>("lplusTransition");
            if(transition==null)return;
            if(transition.Phase!=lastWhitePhase)
            {
                if(transition.Phase==LovePlusScreenTransition.TransitionPhase.Covering)whiteCoverPhases++;
                if(transition.Phase==LovePlusScreenTransition.TransitionPhase.Revealing)whiteRevealPhases++;
                events.Add(new{whitePhase=transition.Phase.ToString(),time=EditorApplication.timeSinceStartup,
                    opacity=transition.Opacity,entry=entries,room=Get<GameObject>("loverHomeRoot")?.activeInHierarchy==true});
                lastWhitePhase=transition.Phase;
            }
            if(!transition.IsRunning)return;
            var image=transition.Surface;var rect=image.rectTransform;
            Require(image.raycastTarget && image.GetComponent<GraphicRaycaster>()!=null &&
                rect.anchorMin==Vector2.zero && rect.anchorMax==Vector2.one &&
                rect.offsetMin==Vector2.zero && rect.offsetMax==Vector2.zero &&
                image.GetComponent<Canvas>().sortingOrder>Get<Canvas>("canvas").sortingOrder,
                "Common white transition must cover the viewport and block input in every phase.");
            if(transition.Opacity>0 && transition.Opacity<1)whiteIntermediateFrames++;
            if(EditorApplication.timeSinceStartup>=nextWhiteCapture && whiteTransitionFrames<100)
            {
                LovePlusScenarioCapture.Capture(demo,output,"white-transition-"+whiteTransitionFrames.ToString("000"),720,1280);
                events.Add(new{whiteFrame=whiteTransitionFrames,time=EditorApplication.timeSinceStartup,
                    opacity=transition.Opacity,phase=transition.Phase.ToString()});
                whiteTransitionFrames++;nextWhiteCapture=EditorApplication.timeSinceStartup+.2;
            }
        }
        private static void CaptureHudReview()
        {
            var panel=Get<LovePlusLplusHomePanel>("lplusHomePanel");
            var hud=(LovePlusLplusHud)typeof(LovePlusLplusHomePanel).GetField("hud",Private).GetValue(panel);
            // Explicit read-only presentation fixtures; no notification, timer
            // or telephone state is injected into the game/save owners.
            hud.Refresh(true,false,false,true,9_000);CaptureMenuReview("hud-mail-timer");
            hud.Refresh(true,false,true,false,0);CaptureMenuReview("hud-mail-alarm");
            hud.Refresh(false,true,true,true,356_000);CaptureMenuReview("hud-call-alarm-timer");
            panel.Refresh(Get<LovePlusLplusHomeSession>("lplusHomeSession"));
        }
        private static void CaptureMenuReview(string page)
        {
            if(menuReviewPages.Contains(page))return;
            foreach(var size in new[]{new Vector2Int(720,1280),new Vector2Int(720,1592),
                new Vector2Int(720,1776),new Vector2Int(768,1024)})
                LovePlusScenarioCapture.Capture(demo,output,"chrome-"+page+"-"+size.x+"x"+size.y,size.x,size.y,
                    verify:()=>
                    {
                        var panel=Get<LovePlusLplusHomePanel>("lplusHomePanel");
                        Require(panel.TitleBar.transform.parent==Get<Canvas>("canvas").transform,
                            "L+ title inherited the safe-area body instead of the fullscreen host.");
                        var heading=(RectTransform)panel.TitleBar.transform;
                        Require(heading.anchorMin==new Vector2(.5f,1) && heading.anchoredPosition.y==-13,
                            "L+ title is no longer pinned to the top.");
                        foreach(var arrow in Get<Canvas>("canvas").GetComponentsInChildren<LovePlusLplusMenuIndicator>())
                        {
                            var mesh=arrow.canvasRenderer.GetMesh();
                            Require(mesh!=null && mesh.vertexCount>0,"L+ navigation arrow has no drawable geometry.");
                        }
                        var frames=Get<Canvas>("canvas").GetComponentsInChildren<LovePlusLplusMenuFrame>();
                        foreach(var bubble in Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                            .Where(x=>x.name.StartsWith("Lplus Keyword Bubble ")))
                        {
                            var safe=Get<RectTransform>("safeAreaRoot");var corners=new Vector3[4];
                            ((RectTransform)bubble.transform).GetWorldCorners(corners);
                            Require(safe.InverseTransformPoint(corners[2]).y<=safe.rect.yMin+safe.rect.height*.45f,
                                "A floating or selected bubble entered the upper face area.");
                        }
                        var clockEditor=page.EndsWith("-editor");
                        Require(page=="home" || page.StartsWith("hud-") || page.StartsWith("bubbles") || clockEditor || frames.Length>0,
                            "L+ menu reverted to a generic option skin.");
                        if(clockEditor)
                        {
                            var popup=Get<Canvas>("canvas").GetComponentInChildren<LovePlusLplusClockPopup>();
                            Require(popup!=null && popup.GetComponentInChildren<LovePlusWindowFrame>()!=null &&
                                popup.GetComponentsInChildren<LovePlusUiNavigationArrow>().Length==6,
                                "L+ clock editor lost ItemPopupPlus or its six shared HD arrows.");
                            var corners=new Vector3[4];((RectTransform)popup.transform).GetWorldCorners(corners);
                            var safe=Get<RectTransform>("safeAreaRoot");
                            Require(safe.InverseTransformPoint(corners[0]).y>=safe.rect.yMin+32 &&
                                safe.InverseTransformPoint(corners[2]).y<safe.rect.center.y,
                                "L+ clock popup escaped the lower half or overlapped its footer.");
                        }
                        foreach(var frame in frames)
                        {
                            var mesh=frame.canvasRenderer.GetMesh();
                            Require(mesh!=null && mesh.colors32.Any(c=>c.r==169 && c.g==213 && c.b==214 && c.a==255) &&
                                mesh.colors32.Any(c=>c.r==0 && c.g==0 && c.b==0 && c.a==221),
                                "L+ frame lost the native cyan mask or translucent black interior.");
                        }
                        foreach(var action in Get<Canvas>("canvas").GetComponentsInChildren<LovePlusTexturedButton>()
                            .Where(x=>x.name.StartsWith("Lplus ") && x.GetComponent<LovePlusArcButtonGraphic>()!=null))
                        {
                            var rect=(RectTransform)action.transform;
                            Require(rect.anchorMin.y==0 && rect.anchorMax.y==0 && rect.pivot.y==0 &&
                                rect.anchoredPosition==Vector2.zero,"L+ footer floated off the bottom: "+action.name);
                        }
                    });
            menuReviewPages.Add(page);
        }
        private static void Voice(uint id){voiceCount++;events.Add(new{voice=id,frame=Time.frameCount});}
        private static string Snapshot(LovePlusPersistentSession session)=>JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(
            session.Progression,session.ScenarioState,session.Revision,DateTimeOffset.UnixEpoch,session.StoryMode));
        private static byte?[] ObentoCounts(ScenarioGameState state) => Enumerable.Range(0, 13)
            .Select(i => state.TryReadU8Flag(0x040001f4u + (uint)i, out var value) ? (byte?)value : null).ToArray();

        private static void Initialize(LovePlusPersistentSession persistent)
        {
            portraitTarget = new RenderTexture(720, 1592, 24);
            portraitCameraHost = new GameObject("Natural Date Portrait Input", typeof(Camera));
            var camera = portraitCameraHost.GetComponent<Camera>(); camera.enabled = false; camera.targetTexture = portraitTarget;
            camera.transform.position = new Vector3(0, 0, -10);
            var canvas = Get<Canvas>("canvas"); canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera; canvas.planeDistance = 1;
            Call("StopOriginalScenario", true);
            var phoneSource = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_SAVE_SOURCE");
            if (!string.IsNullOrEmpty(phoneSource))
            {
                var directory = Path.Combine(output, "saves");
                Directory.CreateDirectory(directory);
                File.Copy(phoneSource, Path.Combine(directory, persistent.SlotName + ".json"), true);
                Require(persistent.TryLoad() && persistent.CanSave && persistent.Progression.LoverMode.GirlId == fixtureGirl,
                    "The isolated phone save did not load at its real Home boundary.");
                Call("StartOrContinueStory", true, true);
                return;
            }
            if (!string.IsNullOrEmpty(obentoSource))
            {
                var directory = Path.Combine(output, "saves");
                Directory.CreateDirectory(directory);
                File.Copy(obentoSource, Path.Combine(directory, persistent.SlotName + ".json"), true);
                var common = Path.Combine(Path.GetDirectoryName(obentoSource), "common-band-settings.json");
                if (File.Exists(common)) File.Copy(common, Path.Combine(directory, Path.GetFileName(common)), true);
                Require(persistent.TryLoad() && persistent.CanSave && persistent.Progression.LoverMode.GirlId == fixtureGirl,
                    "The actual acquisition save did not load at Home.");
                obentoSourceCounts = ObentoCounts(persistent.ScenarioState);
                var day = persistent.StoryMode.LoverCurrentDay;
                Require(obentoSourceCounts[expectedObentoMain - 6] == 1 && fixtureClock.Value >= day.ObservedAt &&
                    !LovePlusFriendTimeFlags.IsEnabled(persistent.ScenarioState, 0x04000007, day.ElapsedDays, day.ObservedAt.Value.Hour, 0),
                    "The continuation must contain the requested acquired obento with its actual cooldown elapsed.");
                Call("StartOrContinueStory", true, true);
                return;
            }
            persistent.StartNewGame(); persistent.Progression.OpeningProfile.SetRoomStyle(1);
            persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            persistent.Progression.OpeningProfile.SetCharacter(fixtureGirl);
            persistent.Progression.FriendMode.Complete(fixtureGirl);
            persistent.Progression.LoverMode.CompleteConfession(fixtureGirl, persistent.Progression.Relationship((uint)fixtureGirl), persistent.Progression.Calendar.OriginalDate);
            persistent.StoryMode.CompleteFriendMode();
            persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(persistent.ScenarioState);
            //Explicit post-confession/title-handoff fixture, like phone/Quiz.
            LovePlusLoverActivityStatistics.InitializeNewRelationship(persistent.ScenarioState);
            LovePlusRenewalRomanticStatistics.InitializeNewRelationship(persistent.ScenarioState, fixtureGirl);
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                LovePlusStoryModeDemoContent.Create()).InitializeLoverHome(observedTime: fixtureClock);
            //The obento component fixture uses original Feeling level2.
            //At the chosen Saturday clock its sixty-minute filter isolates row38.
            if (requireObento) persistent.Progression.LoverMode.ApplyDateFeelingLevel(2);
            else persistent.Progression.LoverMode.ApplyClockFeeling(255);
            //Deliberately only the pre-entry completed relationship is seeded.
            //L+ guide, selection, voices and exit progress are produced by task6c.
            var document = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UtcNow, persistent.StoryMode);
            document.progression.profile_confession_date = DateTime.SpecifyKind((fixtureClock ?? DateTime.Now).Date.AddDays(-7), DateTimeKind.Unspecified).ToString("O");
            new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(persistent.SlotName, document);
            Require(persistent.TryLoad(), "Initial relationship fixture did not load.");
            Call("StartOrContinueStory", true, true);
        }

        private static T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(demo);
        private static void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(demo, value);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethods(Private)
            .Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(demo, args);
        private static void CheckGuideDialog(Button button, int page)
        {
            var dialog = button.GetComponentInParent<LovePlusInformationDialog>();
            Require(dialog != null && dialog.ConfirmButton == button &&
                dialog.rectTransform.sizeDelta == LovePlusInformationDialog.ReferenceSize,
                "The first-entry guide must use the shared information dialog and its standard button.");
            Require(dialog.TitleLabel.text == "T U T O R I A L" && !string.IsNullOrWhiteSpace(dialog.MessageLabel.text),
                "The guide lost its tutorial heading or body text.");
            var subtitle = dialog.transform.Find("Information Subtitle")?.GetComponent<Text>();
            var blocker = dialog.transform.parent.GetComponent<Image>();
            Require(subtitle != null && !string.IsNullOrWhiteSpace(subtitle.text) &&
                blocker != null && blocker.raycastTarget && blocker.color == Color.clear &&
                blocker.rectTransform.anchorMin == Vector2.zero && blocker.rectTransform.anchorMax == Vector2.one,
                "The guide lost its subtitle or transparent input blocker.");
            var expectedLabel = page == 1 ? "是" : page == 6 ? "O K" : "下一步";
            Require(dialog.ConfirmButton.Label.text == expectedLabel &&
                dialog.CancelButton.gameObject.activeInHierarchy == (page == 1) &&
                (page != 1 || dialog.CancelButton.Label.text == "否"),
                "Guide buttons do not match the original first page, continuation or final page.");
            Require(((RectTransform)button.transform).anchoredPosition.x == (page == 1 ? 54 : 0),
                "The guide confirm button is not at the expected shared-dialog anchor.");
            if (page == 3)
                Require(dialog.MessageLabel.text.Contains("麦克风"), "The third guide page lost its microphone text.");
        }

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

        private static void CaptureHairDiagnostics()
        {
            var fashion=Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            var native=fashion.ActiveVisual.GetComponent<LovePlusNativeBoneMatrices>();
            var physics=fashion.ActiveVisual.GetComponent<LovePlusNativePhysicsController>();
            var worlds=(Dictionary<Transform,Matrix4x4>)typeof(LovePlusNativeBoneMatrices).GetField("worlds",Private).GetValue(native);
            var locals=(Dictionary<Transform,Matrix4x4>)typeof(LovePlusNativeBoneMatrices).GetField("locals",Private).GetValue(native);
            var savedWorlds=new Dictionary<Transform,Matrix4x4>(worlds);
            var savedLocals=new Dictionary<Transform,Matrix4x4>(locals);
            var prefix="hair-"+entries+"-";
            Capture(prefix+"original");
            var skins=fashion.PublishedDrawOwners.SelectMany(value=>value.Renderers).OfType<SkinnedMeshRenderer>()
                .Where(value=>value.enabled&&value.gameObject.activeInHierarchy&&value.name.StartsWith("hair::",StringComparison.Ordinal)).ToArray();
            var clones=new List<(SkinnedMeshRenderer Source,GameObject Host,Mesh Mesh,Vector3[] Vertices,BoneWeight[] Weights,Matrix4x4[] Bindposes)>();
            float Error(Matrix4x4 a,Matrix4x4 b)=>Enumerable.Range(0,16).Max(i=>Mathf.Abs(a[i]-b[i]));
            File.WriteAllText(Path.Combine(output,prefix+"proxy-errors.json"),JsonConvert.SerializeObject(skins.Select(skin=>new{
                skin.name,skin.quality,skinWeights=QualitySettings.skinWeights,
                errors=skin.bones.Select((bone,index)=>new{index,error=Error(native.SkinWorld(bone),bone.localToWorldMatrix)}).ToArray()
            }).ToArray(),Formatting.Indented));
            void RefreshCpuSkins()
            {
                foreach(var clone in clones)
                {
                    var source=clone.Source;
                    var palette=source.bones.Select((bone,index)=>source.transform.worldToLocalMatrix*native.SkinWorld(bone)*clone.Bindposes[index]).ToArray();
                    var vertices=new Vector3[clone.Vertices.Length];
                    for(var i=0;i<vertices.Length;i++)
                    {
                        var weight=clone.Weights[i];var vertex=clone.Vertices[i];
                        vertices[i]=palette[weight.boneIndex0].MultiplyPoint3x4(vertex)*weight.weight0+
                            palette[weight.boneIndex1].MultiplyPoint3x4(vertex)*weight.weight1+
                            palette[weight.boneIndex2].MultiplyPoint3x4(vertex)*weight.weight2+
                            palette[weight.boneIndex3].MultiplyPoint3x4(vertex)*weight.weight3;
                    }
                    clone.Mesh.vertices=vertices;clone.Mesh.RecalculateBounds();
                    var properties=new MaterialPropertyBlock();source.GetPropertyBlock(properties);
                    clone.Host.GetComponent<MeshRenderer>().SetPropertyBlock(properties);
                }
            }
            try
            {
                foreach(var source in skins)
                {
                    var host=new GameObject("L+ diagnostic CPU hair",typeof(MeshFilter),typeof(MeshRenderer));
                    host.layer=source.gameObject.layer;host.transform.SetParent(source.transform.parent,false);
                    host.transform.localPosition=source.transform.localPosition;host.transform.localRotation=source.transform.localRotation;
                    host.transform.localScale=source.transform.localScale;
                    var mesh=UnityEngine.Object.Instantiate(source.sharedMesh);host.GetComponent<MeshFilter>().sharedMesh=mesh;
                    var renderer=host.GetComponent<MeshRenderer>();renderer.sharedMaterials=source.sharedMaterials;
                    renderer.sortingLayerID=source.sortingLayerID;renderer.sortingOrder=source.sortingOrder;
                    clones.Add((source,host,mesh,source.sharedMesh.vertices,source.sharedMesh.boneWeights,source.sharedMesh.bindposes));
                    source.forceRenderingOff=true;
                }
                RefreshCpuSkins();Capture(prefix+"cpu-original");
                native.ResetPose();native.Publish();RefreshCpuSkins();
                Capture(prefix+"cpu-animation-only");
            }
            finally
            {
                foreach(var clone in clones)
                {
                    clone.Source.forceRenderingOff=false;
                    UnityEngine.Object.DestroyImmediate(clone.Host);UnityEngine.Object.DestroyImmediate(clone.Mesh);
                }
                worlds.Clear();locals.Clear();
                foreach(var pair in savedWorlds)worlds.Add(pair.Key,pair.Value);
                foreach(var pair in savedLocals)locals.Add(pair.Key,pair.Value);
                native.Publish();
            }
            Capture(prefix+"restored");
            Require(File.ReadAllBytes(Path.Combine(output,prefix+"original.png")).SequenceEqual(
                File.ReadAllBytes(Path.Combine(output,prefix+"restored.png"))),"L+ procedural matrix diagnostic did not restore its exact image.");
            float[] V(Vector3 value)=>new[]{value.x,value.y,value.z};
            object F(object value,string name)=>value?.GetType().GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)?.GetValue(value);
            var groups=((System.Collections.IEnumerable)F(physics,"groups")).Cast<object>();
            File.WriteAllText(Path.Combine(output,prefix+"physics.json"),JsonConvert.SerializeObject(groups.Select(group=>new{
                definition=F(group,"Definition"),
                targets=((Vector3[])F(group,"Targets")).Select(V).ToArray(),
                spheres=((Vector3[])F(group,"SphereTargets")).Select(V).ToArray(),
                capsules=((Vector3[][])F(group,"CapsuleTargets")).Select(row=>row.Select(V).ToArray()).ToArray(),
                positions=((LovePlusNativePhysicsSolver)F(group,"Solver"))?.Positions.Select(V).ToArray(),
                previous=(F(F(group,"Solver"),"previous") as Vector3[])?.Select(V).ToArray(),
                velocity=(F(F(group,"Solver"),"velocity") as Vector3[])?.Select(V).ToArray(),
                springLengths=F(F(group,"Solver"),"lengths")
            }).ToArray(),Formatting.Indented));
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
                world.cullingMask &= ~(1 << 31);
                Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
                Get<LovePlusBackgroundPresentationController>("backgroundPresentation").RefreshViewport();
                world.Render(); camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 720, 1280), 0, 0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
                if(name.StartsWith("idle-"))
                {
                    var composition=Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                    var coordinate=Get<Transform>("originalCharacterCoordinateRoot");
                    float[] V(Vector3 v)=>new[]{v.x,v.y,v.z};
                    float[] M(Matrix4x4 matrix)=>Enumerable.Range(0,16).Select(i=>matrix[i]).ToArray();
                    var identity=composition.ActiveVisual.GetComponent<LovePlusModelIdentity>();
                    var native=composition.ActiveVisual.GetComponent<LovePlusNativeBoneMatrices>();
                    var boneMap=identity.BoneTransforms();
                    var reverseBones=boneMap.ToDictionary(x=>x.Value,x=>x.Key);
                    File.WriteAllText(Path.Combine(output,name+"-pose.json"),JsonConvert.SerializeObject(new {
                        motion=composition.CurrentMotion,phaseFrame=composition.MotionPhaseFrame,
                        automaticMotionReturn=composition.MotionManager?.AutoReturn,
                        camera=Get<LovePlusCameraPresentationController>("cameraPresentation").CurrentSelector,
                        cameraPosition=V(world.transform.position),cameraAngles=V(world.transform.eulerAngles),
                        coordinatePosition=V(coordinate.position),coordinateAngles=V(coordinate.eulerAngles),
                        coordinateScale=V(coordinate.lossyScale),world.fieldOfView,world.aspect,
                        controllerBones=boneMap.Select(x=>new{id=x.Key,
                            parent=reverseBones.TryGetValue(x.Value.parent,out var parentId)?parentId:-1,
                            name=x.Value.name,animatedLocal=M(LovePlusNativeBoneMatrices.Native(Matrix4x4.Translate(x.Value.localPosition)*Matrix4x4.Scale(x.Value.localScale)*Matrix4x4.Rotate(x.Value.localRotation))),
                            nativeLocal=M(native.Local(x.Value)),
                            nativeWorld=M(native.World(x.Value))}).ToArray(),
                        physicsSources=composition.ActiveVisual.GetComponent<LovePlusNativePhysicsController>()?.Sources,
                        renderers=composition.PublishedDrawOwners.SelectMany(x=>x.Renderers).Distinct()
                            .Where(x=>x.sharedMaterial!=null&&(x.sharedMaterial.GetTag("LovePlusSourceModel",false).Contains("face")||x.sharedMaterial.GetTag("LovePlusSourceModel",false).Contains("_00_")))
                            .Select(x=>new {x.name,source=x.sharedMaterial.GetTag("LovePlusSourceModel",false),boundsCenter=V(x.bounds.center),boundsSize=V(x.bounds.size),
                                localPosition=V(x.transform.localPosition),worldPosition=V(x.transform.position),
                                bones=(x as SkinnedMeshRenderer)?.bones.Select(b=>new {b.name,
                                    position=V(b.position),nativePosition=V(coordinate.InverseTransformPoint(b.position))}).ToArray()}).ToArray()
                    },Formatting.Indented));
                }
                if(name.StartsWith("idle-before-exit-"))
                {
                    var session=Get<LovePlusPersistentSession>("persistentSession");
                    Require(JsonConvert.SerializeObject(new LovePlusJsonSaveStore(Path.Combine(output,"saves")).Load(session.SlotName))==entryDisk,
                        "Unfinished L+ task changed its durable entry boundary.");
                    Require(!Get<GameObject>("fullBleedBackdrop").activeInHierarchy,"Home backdrop still covers L+.");
                    Require(world.enabled&&world.gameObject.activeInHierarchy,"L+ world camera is inactive.");
                    var fashion=Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
                    Require(fashion.MotionManager != null && !fashion.MotionManager.AutoReturn,
                        "L+ actor lost the original disabled standby-return flag.");
                    var visual=fashion.ActiveVisual;
                    Require(visual!=null&&visual.activeInHierarchy,"L+ visible heroine is absent.");
                    //The active base skeleton's Container is not the composed
                    //appearance. Body/hair/items are independently published roots.
                    var renderers=fashion.PublishedDrawOwners.SelectMany(value=>value.Renderers)
                        .Distinct().Where(value=>value.enabled&&!value.forceRenderingOff&&value.gameObject.activeInHierarchy).ToArray();
                    Require(renderers.Length>0,"L+ heroine has no enabled renderers.");
                    var original=pixels.GetPixels32();
                    try
                    {
                        foreach(var renderer in renderers)renderer.forceRenderingOff=true;
                        world.Render();camera.Render();RenderTexture.active=target;
                        pixels.ReadPixels(new Rect(0,0,720,1280),0,0);pixels.Apply();
                        var hidden=pixels.GetPixels32();var changed=0;
                        for(var i=0;i<original.Length;i++)
                            if(Math.Abs(original[i].r-hidden[i].r)+Math.Abs(original[i].g-hidden[i].g)+Math.Abs(original[i].b-hidden[i].b)>30)changed++;
                        heroinePixelCounts.Add(changed);
                        Require(changed>2000,"L+ loaded heroine does not contribute visible composed pixels: "+changed);
                    }
                    finally{foreach(var renderer in renderers)renderer.forceRenderingOff=false;}
                    var faceRenderers=renderers.Where(value=>value.sharedMaterial!=null&&
                        value.sharedMaterial.GetTag("LovePlusSourceModel",false).Contains("face")).ToArray();
                    Require(faceRenderers.Length>0,"Published L+ composition has no original face renderer.");
                    try
                    {
                        foreach(var renderer in faceRenderers)renderer.forceRenderingOff=true;
                        world.Render();camera.Render();RenderTexture.active=target;
                        pixels.ReadPixels(new Rect(0,0,720,1280),0,0);pixels.Apply();
                        var hidden=pixels.GetPixels32();var minX=720;var maxX=-1;var minY=1280;var maxY=-1;var changed=0;
                        for(var i=0;i<original.Length;i++)
                        {
                            if(Math.Abs(original[i].r-hidden[i].r)+Math.Abs(original[i].g-hidden[i].g)+Math.Abs(original[i].b-hidden[i].b)<=30)continue;
                            changed++;var x=i%720;var y=i/720;
                            minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
                        }
                        facePixelBounds.Add(new{name,changed,minX,maxX,minY,maxY,fieldOfView=world.fieldOfView,aspect=world.aspect});
                        Require(changed>500&&minX>2&&maxX<717,"L+ face is hidden or cut off horizontally: "+changed+" pixels x="+minX+".."+maxX);
                    }
                    finally{foreach(var renderer in faceRenderers)renderer.forceRenderingOff=false;}
                    var lplus=Get<LovePlusLplusHomeSession>("lplusHomeSession");
                    var expectedObject=LovePlusLplusSceneObjects.Resource(unchecked((uint)lplus.Current.Activity));
                    var objects=Get<LovePlusLplusSceneObjectPresenter>("lplusSceneObjects");
                    Require(objects.CurrentResource==expectedObject,"L+ activity has a different original scene object.");
                    if(expectedObject!=0)
                    {
                        var surface=objects.VisibleObject;
                        Require(surface!=null&&surface.activeInHierarchy,"L+ scene object did not finish loading before idle.");
                        if (Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_UI_TABLE_DEPTH_PROOF") == "1")
                        {
                            // Same pose/camera/frame: submit the actual table after the
                            // scene depth boundary, before the character. An opaque
                            // table submitted before that clear loses its occlusion.
                            var tableRenderers = surface.GetComponentsInChildren<Renderer>();
                            var queues = tableRenderers.SelectMany(x => x.sharedMaterials).Distinct().ToDictionary(x => x, x => x.renderQueue);
                            var orders = tableRenderers.ToDictionary(x => x, x => x.sortingOrder);
                            void Reference(Camera current)
                            {
                                if (current != world) return;
                                foreach (var material in queues.Keys) material.renderQueue = 3000;
                                foreach (var renderer in tableRenderers) renderer.sortingOrder = -1000;
                            }
                            Camera.onPreCull += Reference;
                            int differences;
                            try
                            {
                                world.Render(); camera.Render(); RenderTexture.active = target;
                                pixels.ReadPixels(new Rect(0,0,720,1280),0,0); pixels.Apply();
                                var reference = pixels.GetPixels32();
                                File.WriteAllBytes(Path.Combine(output, name + "-table-depth-reference.png"), pixels.EncodeToPNG());
                                differences = reference.Where((value, index) => Math.Abs(value.r-original[index].r) +
                                    Math.Abs(value.g-original[index].g) + Math.Abs(value.b-original[index].b) > 30).Count();
                            }
                            finally
                            {
                                Camera.onPreCull -= Reference;
                                foreach (var pair in queues) pair.Key.renderQueue = pair.Value;
                                foreach (var pair in orders) pair.Key.sortingOrder = pair.Value;
                            }
                            Require(differences < 100, "L+ table depth was lost before character submission: " + differences + " pixels.");
                            objectPixelCounts.Add(new {name, tableDepthDifference = differences});
                        }
                        try
                        {
                            foreach(var renderer in surface.GetComponentsInChildren<Renderer>())renderer.forceRenderingOff=true;
                            world.Render();camera.Render();RenderTexture.active=target;
                            pixels.ReadPixels(new Rect(0,0,720,1280),0,0);pixels.Apply();var hidden=pixels.GetPixels32();var changed=0;
                            for(var i=0;i<original.Length;i++)
                                if(Math.Abs(original[i].r-hidden[i].r)+Math.Abs(original[i].g-hidden[i].g)+Math.Abs(original[i].b-hidden[i].b)>30)changed++;
                            objectPixelCounts.Add(new{name,resource=expectedObject,changed});
                            Require(changed>200,"Original L+ activity object does not contribute visible pixels: "+changed);
                        }
                        finally{foreach(var renderer in surface.GetComponentsInChildren<Renderer>())renderer.forceRenderingOff=false;}
                    }
                }
            }
            finally
            {
                world.targetTexture = oldTarget; world.aspect = oldAspect;
                Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
                Get<LovePlusBackgroundPresentationController>("backgroundPresentation").RefreshViewport();
                world.cullingMask = oldWorldMask;
                for (var index = 0; index < uiObjects.Length; index++) uiObjects[index].gameObject.layer = uiLayers[index];
                canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldPlane;
                RenderTexture.active = oldActive; camera.targetTexture = null;
                target.Release(); UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
        private static void OnLog(string message,string stack,LogType type)
        {
            if(ObserveExpectedLifecycleFailure(message,type))return;
            if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert||message.StartsWith("LOVEPLUS_LPLUS_START_FAILED:"))failure=message+"\n"+stack;
        }
        private static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
        private static void Finish(){if(stopping)return;stopping=true;EndHairHistory();EditorApplication.update-=Tick;EditorApplication.isPlaying=false;}
    }
}
