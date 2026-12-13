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
    // No -quit: this harness exits after actual Play Mode presentation.
    public static class LovePlusRenewalTutorialUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static string output, previousRoot, failure;
        private static bool previousStartup, previousOptionsEnabled, stopping;
        private static EnterPlayModeOptions previousOptions;
        private static LovePlusDemoBootstrap demo;
        private static int phase, lastFrame, pauseFrames, stageCount, acceptedInputs, voiceScenes, retries;
        private static bool heardVoice;
        private static ScenarioRuntimeDriver lastVoiceDriver;
        private static double deadline, nextDialogue, holdingSeconds, releaseSeconds, kissSeconds;
        private static bool cancelledOnce, held;
        private static object currentOwner;
        private static string pauseSnapshot;
        private static int regionIndex;
        private static float beforeGauge, beforeRemaining;
        private static int nextRomanticLog;
        private static LovePlusRenewalTutorialUi observedTutorialUi;
        private static readonly List<string> tutorialArrows = new List<string>();
        private static readonly bool[] arrowVisible = new bool[3];
        private static bool attentionExplained, successfulKissObserved, arrowFloatingObserved;
        private static object successfulKissResult;
        private static readonly Vector2[] arrowPosition = new Vector2[3];
        private static Vector2 lastPoint;
        private static readonly Dictionary<byte, List<Vector2>> positions = new Dictionary<byte, List<Vector2>>();

        public static void RunSuccessGateFromCommandLine()
        {
            Require(!IsSuccessfulTutorialKiss(null), "An absent session cannot prove a tutorial kiss.");
            Require(!LovePlusRenewalUiInputDriver.HasSuccessfulKiss(null), "An absent session cannot prove an ordinary kiss.");
            for (uint seed = 1; seed <= 10; seed++)
            {
                foreach (var ordinary in new[] { true, false })
                {
                    CheckSuccessGate(seed, false, false, ordinary);
                    CheckSuccessGate(seed, true, false, ordinary);
                    CheckSuccessGate(seed, false, true, ordinary);
                }
                CheckShortSuccessGate(seed);
            }
            Debug.Log("LOVEPLUS_TUTORIAL_SUCCESS_GATE_OK: actual sessions=70");
        }

        private static bool IsSuccessfulTutorialKiss(LovePlusRenewalTutorialKissSession kiss) =>
            kiss != null && kiss.IsTutorial && LovePlusRenewalUiInputDriver.HasSuccessfulKiss(kiss);

        private static void CheckSuccessGate(uint seed, bool early, bool mismatch, bool ordinary)
        {
            var voices = new LovePlusRenewalVoiceCatalog(seed);
            var kiss = ordinary ? CreateOrdinarySuccessGateSession(voices, false) :
                new LovePlusRenewalTutorialKissSession(0, voices);
            var input = new LovePlusRenewalKissInput();
            Require(!IsSuccessfulTutorialKiss(kiss), "An unstarted session cannot prove a tutorial kiss.");
            var seconds = 0.0;
            var held = false;
            for (var frame = 0; frame < 1000 && kiss.AttemptCount == 0; frame++)
            {
                if (kiss.AcceptingInput) seconds += 0.1;
                var cue = kiss.Cue;
                var region = mismatch ? (cue == 0 ? (byte)10 : (byte)1) :
                    new byte[] { 1, 10, 11, 3, 3 }[cue];
                var target = early ? 0.1 : cue == 4 ? 2.6 : 4.6;
                var press = kiss.AcceptingInput && seconds >= target && (cue == 4 || !held);
                input.Step(press, !press && held, press || held ? region : (byte)0, 0.1);
                kiss.Step(0.1, input, true, true, false);
                held = press;
            }
            Require(kiss.AttemptCount == 1, "The success-gate fixture never supplied a real accepted input.");
            if (early)
            {
                Require(kiss.GoodCount == 1 && kiss.Feedback == 1 && kiss.TutorialResult == 2 && kiss.Score == 0,
                    "The regression must reach the actual matching but mistimed result.");
                Require(!LovePlusRenewalUiInputDriver.HasSuccessfulKiss(kiss),
                    "Matching but mistimed GoodCount=1 was incorrectly accepted as a successful kiss; ordinary=" + ordinary);
            }
            else if (mismatch)
            {
                Require(kiss.GoodCount == 0 && kiss.BadCount == 1 && kiss.Feedback == 2,
                    "The regression must reach a real mismatched attempt.");
                Require(!LovePlusRenewalUiInputDriver.HasSuccessfulKiss(kiss), "A mismatched input was accepted as a successful kiss.");
            }
            else
            {
                Require(kiss.GoodCount == 1 && kiss.Feedback == 0 && kiss.TutorialResult == 0 && kiss.Score == 1,
                    "The positive case must reach the original perfect timing window.");
                Require(LovePlusRenewalUiInputDriver.HasSuccessfulKiss(kiss), "The original perfect result was rejected.");
                Require(IsSuccessfulTutorialKiss(kiss) == !ordinary, "An ordinary kiss was counted as tutorial evidence.");
            }
        }

        private static LovePlusRenewalTutorialKissSession CreateOrdinarySuccessGateSession(
            LovePlusRenewalVoiceCatalog voices, bool shortSession) =>
            new LovePlusRenewalOrdinaryKissSession(0, 1, 0, 0, 0,
                new LovePlusRenewalOrdinaryContext(0, false, false, new DateTime(2026, 11, 4, 12, 0, 0), 0, 0, 0),
                voices, shortSession);

        private static void CheckShortSuccessGate(uint seed)
        {
            var kiss = CreateOrdinarySuccessGateSession(new LovePlusRenewalVoiceCatalog(seed), true);
            var input = new LovePlusRenewalKissInput();
            Require(!LovePlusRenewalUiInputDriver.HasSuccessfulKiss(kiss), "A prepared short kiss cannot prove an accepted input.");
            for (var frame = 0; frame < 1000 && kiss.AttemptCount == 0; frame++)
            {
                var press = kiss.AcceptingInput;
                input.Step(press, false, press ? (byte)1 : (byte)0, 0.1);
                kiss.Step(0.1, input, true, true, false);
            }
            Require(kiss.AttemptCount == 1 && kiss.Score == 1 && kiss.Feedback == 0 && kiss.GoodCount == 3,
                "The native short-kiss rule must run after a real accepted input.");
            Require(LovePlusRenewalUiInputDriver.HasSuccessfulKiss(kiss) && !IsSuccessfulTutorialKiss(kiss),
                "A short kiss was rejected or counted as tutorial evidence.");
        }

        public static void RunFromCommandLine()
        {
            RunSuccessGateFromCommandLine();
            LovePlus.Scenario.Editor.RenewalTutorialUiSmokeTest.RunFromCommandLine();
            const string arrowPath = "Assets/LovePlusContent/LovePlusDemo/UI/Renewal/T_Arrow.png";
            AssetDatabase.ImportAsset(arrowPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            Require(AssetDatabase.GetMainAssetTypeAtPath(arrowPath) == typeof(Texture2D),
                "Tutorial arrow must import as 2D, never Cubemap.");
            Require(LovePlus.Content.LovePlusResources.Load<Sprite>("LovePlusDemo/UI/Renewal/T_Arrow") != null,
                "Original tutorial arrow sprite was not imported.");
            output = Path.GetFullPath("build/renewal-tutorial-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            previousRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            previousStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            phase = 0; lastFrame = -1; stageCount = 0; acceptedInputs = voiceScenes = retries = 0;
            heardVoice = false; lastVoiceDriver = null;
            demo = null; currentOwner = null; stopping = cancelledOnce = held = false; failure = null;
            positions.Clear();
            observedTutorialUi = null; tutorialArrows.Clear(); attentionExplained = false;
            successfulKissObserved = arrowFloatingObserved = false;
            successfulKissResult = null;
            Array.Clear(arrowVisible, 0, arrowVisible.Length);
            AssetDatabase.DisallowAutoRefresh(); EditorApplication.LockReloadAssemblies();
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                deadline = EditorApplication.timeSinceStartup + 1200;
                EditorApplication.update += Tick;
            }
            else if (change == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                EditorApplication.UnlockReloadAssemblies(); AssetDatabase.AllowAutoRefresh();
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", previousRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = previousStartup;
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                {
                    passed = failure == null, failure, stageCount, acceptedInputs, cancelledOnce, voiceScenes, heardVoice, retries, tutorialArrows, attentionExplained, successfulKissObserved, successfulKissResult, arrowFloatingObserved,
                    scope = "Natural Home p091, original audio/subscenes, animated model screen hits through production input adapter, pause and checkpoint cancel/replay"
                }, Formatting.Indented));
                Debug.Log((failure == null ? "LOVEPLUS_RENEWAL_TUTORIAL_UI_OK: " : "LOVEPLUS_RENEWAL_TUTORIAL_UI_FAILED: " + failure) + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                if (lastFrame == Time.frameCount) return;
                lastFrame = Time.frameCount;
                Require(EditorApplication.timeSinceStartup < deadline, "Tutorial UI timed out at phase " + phase);
                if (demo == null) demo = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (demo == null || !Get<bool>("demoInitialized")) return;
                var persistent = Get<LovePlusPersistentSession>("persistentSession");
                if (phase == 0)
                {
                    Call("StopOriginalScenario", true);
                    persistent.StartNewGame();
                    // This fixture starts after p000. Preserve a real legal
                    // setMyRoom choice; the unset -1 profile is not a completed
                    // opening and must remain rejected by selector 489.
                    persistent.Progression.OpeningProfile.SetRoomStyle(2);
                    persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                    persistent.Progression.FriendMode.Complete(0);
                    persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0), persistent.Progression.Calendar.OriginalDate);
                    LovePlusLoverActivityStatistics.InitializeNewRelationship(persistent.ScenarioState);
                    LovePlusRenewalRomanticStatistics.InitializeNewRelationship(persistent.ScenarioState, 0);
                    LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(persistent.ScenarioState);
                    persistent.StoryMode.CompleteFriendMode();
                    var scheduler = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                        persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
                    scheduler.InitializeLoverHome(enterHome: false);
                    var document = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState,
                        1, DateTimeOffset.UtcNow, persistent.StoryMode);
                    document.progression.profile_confession_date = DateTime.SpecifyKind(DateTime.Now, DateTimeKind.Unspecified).ToString("O");
                    new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(persistent.SlotName, document);
                    Require(persistent.TryLoad(), "Tutorial boundary fixture did not load.");
                    Call("StartOrContinueStory", true, true);
                    phase = 10;
                    return;
                }
                if (phase == 10)
                {
                    if (Get<bool>("titleLoading") || Get<LovePlusMyroomSaveDialog>("endingSaveDialog")?.IsVisible == true) return;
                    Require(Get<GameObject>("titleRoot").activeInHierarchy, "Confession did not return to Title.");
                    Require(persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                        "Confession did not persist its Home resume boundary.");
                    Require(persistent.ScenarioState.ReadBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag) == 0,
                        "Title handoff incorrectly completed the first tutorial.");
                    Require(persistent.TryLoad(), "Confession handoff failed to reload.");
                    Call("StartOrContinueStory", true, true);
                    phase = 1;
                    return;
                }
                var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                Require(runtime?.Status != ScenarioRuntimeStatus.Faulted, runtime?.Error?.ToString() ?? "Scenario faulted.");
                if (runtime != null) runtime.RejectGenericPortableCommands = true;
                WatchTutorialArrows();
                var voiceDriver = Get<ScenarioRuntimeDriver>("loverRenewalVoiceDriver");
                if (voiceDriver != null && !ReferenceEquals(voiceDriver, lastVoiceDriver))
                { lastVoiceDriver = voiceDriver; voiceScenes++; }
                if (voiceDriver != null && Get<UnityScenarioPresentationSink>("scenarioPresentation").IsVoiceSequencePlaying)
                    heardVoice = true;
                var host = Get<LovePlusLoverSkinshipHost>("loverRenewalHost");
                var input = Get<UnityRenewalSkinshipInput>("loverRenewalInput");
                var touch = Get<LovePlusRenewalTouchOwner>("loverRenewalTouch");
                if (phase == 2)
                {
                    input.FeedEditorSample(true, false, lastPoint);
                    Require(JsonConvert.SerializeObject(touch.Snapshot) == pauseSnapshot, "Paused input advanced the native touch owner.");
                    if (++pauseFrames < 10) return;
                    Call("SetLoverRenewalPaused", false);
                    input.enabled = false; // actual MonoBehaviour cancellation path
                    input.enabled = true;
                    Require(persistent.ScenarioState.ReadBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag) == 0,
                        "Cancellation failed to roll back the script-owned tutorial flag.");
                    Require(LovePlusLoverActivityStatistics.TryReadSkinshipStarts(persistent.ScenarioState, out var starts) && starts == 0,
                        "Cancellation failed to roll back actual stage-entry statistics.");
                    cancelledOnce = true;
                    Call("StopOriginalScenario", true);
                    Require(persistent.TryLoad(), "Cancelled tutorial boundary did not reload.");
                    Call("StartOrContinueStory", true, true);
                    phase = 1; currentOwner = null; positions.Clear(); held = false;
                    return;
                }
                if (host?.Tutorial == true && input != null && input.Active)
                {
                    input.SetEditorSamples(true);
                    if (touch != null && Get<string>("loverRenewalInputOwner") != null && !cancelledOnce)
                    {
                        pauseSnapshot = JsonConvert.SerializeObject(touch.Snapshot);
                        Call("SetLoverRenewalPaused", true);
                        pauseFrames = 0; phase = 2;
                        return;
                    }
                    DriveInput(host, input);
                    // The opportunity gate keeps its text visible. A model press
                    // drives it; ordinary dialogue advance alone is insufficient.
                    if (host.InterruptEnabled && runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue &&
                        persistent.ScenarioState.ReadGlobal(3) == 1) return;
                }
                if (cancelledOnce && stageCount >= 3 && !persistent.HasScheduledEventCheckpoint &&
                    Get<GameObject>("loverHomeRoot")?.activeInHierarchy == true)
                {
                    Require(persistent.ScenarioState.ReadBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag) == 1,
                        "Tutorial completion lost its flag.");
                    Require(successfulKissObserved, "Tutorial never accepted a successful kiss.");
                    Require(arrowFloatingObserved, "Visible tutorial arrows never floated.");
                    Require(acceptedInputs > 5, "Tutorial did not receive model-resolved player input.");
                    Require(voiceScenes > 0 && heardVoice, "Original interaction voices never played through their presentation owner.");
                    Require(persistent.TryLoad() && persistent.ScenarioState.ReadBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag) == 1,
                        "Completed tutorial did not survive disk reload.");
                    Require(tutorialArrows.SequenceEqual(new[] { "0:show", "0:hide", "2:show", "2:hide", "1:show", "1:hide" }),
                        "Natural tutorial did not present all six arrow transitions: " + string.Join(",", tutorialArrows));
                    Require(Get<LovePlusRenewalTutorialUi>("loverRenewalTutorialUi") == null,
                        "Tutorial arrows survived owner disposal.");
                    Capture("completed"); Finish(); return;
                }
                if (EditorApplication.timeSinceStartup < nextDialogue) return;
                nextDialogue = EditorApplication.timeSinceStartup + 0.2;
                if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
                else if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                {
                    // p091 records17/38 offer another attempt after a real
                    // unsuccessful stage. Click the rendered retry choice;
                    // never use its second, skip-ahead answer to pass QA.
                    var button = Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                        .FirstOrDefault(value => value.name == "Scenario Choice 1" && value.IsActive() && value.IsInteractable());
                    if (button == null) return;
                    if (ClickVisibleChoice(button))
                    {
                        Require(++retries <= 3, "Tutorial did not succeed after three real retries.");
                        Capture("retry-" + retries);
                    }
                }
            }
            catch (Exception error) { failure = error.ToString(); Finish(); }
        }

        private static void WatchTutorialArrows()
        {
            var ui = Get<LovePlusRenewalTutorialUi>("loverRenewalTutorialUi");
            if (ui == null) return;
            Require(ui.LoadError == null, ui.LoadError);
            if (!ui.IsReady) return;
            if (!ReferenceEquals(observedTutorialUi, ui))
            {
                observedTutorialUi = ui;
                tutorialArrows.Clear(); attentionExplained = false;
                Array.Clear(arrowVisible, 0, arrowVisible.Length);
            }
            for (var group = 0; group < 3; group++)
            {
                var arrow = ui.transform.Find("Tutorial arrow " + group).GetComponent<Image>();
                Require(!arrow.raycastTarget && arrow.sprite != null && arrow.sprite.rect.width == 32,
                    "Tutorial arrow lost original art or intercepts touch.");
                var visible = arrow.gameObject.activeInHierarchy;
                if (visible && arrowVisible[group] && Vector2.Distance(arrowPosition[group], arrow.rectTransform.anchoredPosition) > .01f)
                    arrowFloatingObserved = true;
                arrowPosition[group] = arrow.rectTransform.anchoredPosition;
                if (visible == arrowVisible[group]) continue;
                arrowVisible[group] = visible;
                tutorialArrows.Add(group + (visible ? ":show" : ":hide"));
                if (group == 1 && visible)
                {
                    attentionExplained = true;
                    Require(Get<LovePlusRenewalFeedbackUi>("loverRenewalFeedback").gameObject.activeInHierarchy,
                        "Attention explanation points at a hidden gauge.");
                }
                Capture("arrow-" + group + (visible ? "-show" : "-hide"));
            }
        }

        private static void DriveInput(LovePlusLoverSkinshipHost host, UnityRenewalSkinshipInput input)
        {
            var touch = Get<LovePlusRenewalTouchOwner>("loverRenewalTouch");
            var romantic = Get<LovePlusRenewalTutorialRomanticSession>("loverRenewalRomantic");
            var kiss = Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss");
            if (IsSuccessfulTutorialKiss(kiss) && !successfulKissObserved)
            {
                successfulKissObserved = true;
                successfulKissResult = new
                {
                    kiss.Cue, kiss.Feedback, kiss.TutorialResult, kiss.Score,
                    kiss.GoodCount, kiss.AttemptCount, kiss.NativeState
                };
                Debug.Log("LOVEPLUS_RENEWAL_UI_PERFECT_KISS: " + JsonConvert.SerializeObject(successfulKissResult));
            }
            var owner = (object)touch ?? romantic ?? (object)kiss;
            if (owner != currentOwner)
            {
                currentOwner = owner; holdingSeconds = releaseSeconds = kissSeconds = 0; regionIndex = 0; held = false;
                positions.Clear(); beforeGauge = romantic?.Gauge ?? 0;
                beforeRemaining = romantic?.RemainingSeconds ?? 0; nextRomanticLog = 59;
                if (owner != null)
                {
                    stageCount++; Capture("stage-" + stageCount + "-" + host.Stage);
                    if (touch != null) touch.AcceptedInput += () =>
                    {
                        acceptedInputs++;
                        Debug.Log("LOVEPLUS_RENEWAL_UI_TOUCH: " + JsonConvert.SerializeObject(touch.Snapshot));
                    };
                    if (romantic != null) romantic.AcceptedInput += () => acceptedInputs++;
                    if (kiss != null) kiss.AcceptedInput += () => acceptedInputs++;
                }
                input.FeedEditorSample(false, false, lastPoint);
                return;
            }
            var seconds = Time.unscaledDeltaTime;
            var press = false;
            byte region = 1;
            if (Get<string>("loverRenewalInputOwner") == null)
                press = host.InterruptEnabled && host.PersonEyes < 4 && !held;
            else if (touch != null)
            {
                region = new byte[] { 1, 2, 3, 6, 9 }[touch.Snapshot.Attempts % 5];
                // Observe the live native person-eyes meter and wait for its
                // lowest value, as the tutorial instructs. The producer keeps
                // advancing normally; neither context nor score is rewritten.
                // First complete attempt deliberately touches during actual high
                // bystander attention, to exercise p091's explanation/group1.
                // Subsequent attempts wait for the normal safe opportunity.
                press = touch.AcceptsInput && host.PersonEyes == (attentionExplained ? 0 : 4) && !held && !VoiceBusy();
            }
            else if (romantic != null)
            {
                // Voice resource loading pauses the production owner. Judge
                // only processed gameplay time, not unchanged editor frames.
                var processedSeconds = beforeRemaining - romantic.RemainingSeconds;
                if (held && processedSeconds > 0)
                {
                    holdingSeconds += processedSeconds;
                    if (holdingSeconds > processedSeconds * 2 && romantic.Gauge - beforeGauge < processedSeconds * 2)
                    { regionIndex++; releaseSeconds = 0.9; holdingSeconds = 0; }
                }
                if (processedSeconds > 0)
                {
                    beforeGauge = romantic.Gauge;
                    beforeRemaining = romantic.RemainingSeconds;
                }
                if (romantic.RemainingSeconds < nextRomanticLog)
                {
                    Debug.Log("LOVEPLUS_RENEWAL_UI_ROMANTIC: region=" + romantic.HitRegion +
                        " gauge=" + romantic.Gauge + " remaining=" + romantic.RemainingSeconds +
                        " accepted=" + acceptedInputs);
                    nextRomanticLog -= 5;
                }
                region = new byte[] { 1, 2, 12, 9, 3, 6 }[regionIndex % 6];
                if (releaseSeconds > 0) releaseSeconds -= processedSeconds;
                else press = true;
            }
            else if (kiss != null)
            {
                if (kiss.AcceptingInput) kissSeconds += seconds;
                region = new byte[] { 1, 10, 11, 3, 3 }[kiss.Cue];
                press = kiss.AcceptingInput && kissSeconds >= (kiss.Cue == 4 ? 2.6 : 4.6) && (kiss.Cue == 4 || !held);
            }
            var point = lastPoint;
            if (press && !TryFindPoint(input, region, romantic != null && held, out point))
            {
                // A moving heroine can temporarily occlude a volume. Continue
                // feeding real time/release samples instead of inventing a hit.
                // Romantic can use another currently visible body region;
                // kiss alternatives are the original same-input-kind regions.
                if (romantic != null) regionIndex++;
                var alternative = kiss == null ? (byte)0 :
                    region == 1 ? (byte)2 : region == 10 ? (byte)12 : region == 11 ? (byte)13 : (byte)4;
                press = alternative != 0 && TryFindPoint(input, alternative, false, out point);
                if (!press) point = lastPoint;
            }
            input.FeedEditorSample(press, !press && held, point);
            held = press; lastPoint = point;
        }

        private static bool TryFindPoint(UnityRenewalSkinshipInput input, byte region, bool moving, out Vector2 result)
        {
            var camera = Get<Camera>("worldCamera");
            var rect = camera.pixelRect;
            // Keep several real screen hits, validating each against the
            // current animated model. Re-scanning the entire viewport every
            // alternating stroke can itself produce multi-second frame gaps.
            if (!positions.TryGetValue(region, out var cached))
                positions[region] = cached = new List<Vector2>();
            foreach (var point in cached)
                if ((!moving || NativeMovementSquared(point, rect) > 9) && input.ResolveEditorRegion(point) == region)
                { result = point; return true; }
            for (var y = rect.yMin + 4; y < rect.yMax; y += 8)
            for (var x = rect.xMin + 4; x < rect.xMax; x += 8)
            {
                var point = new Vector2(x, y);
                if (moving && NativeMovementSquared(point, rect) <= 9) continue;
                if (input.ResolveEditorRegion(point) != region) continue;
                if (cached.Count == 32) cached.RemoveAt(0);
                cached.Add(point); result = point; return true;
            }
            result = lastPoint;
            return false;
        }

        private static float NativeMovementSquared(Vector2 point, Rect rect)
        {
            var delta = point - lastPoint;
            return new Vector2(delta.x * 240f / rect.width, delta.y * 320f / rect.height).sqrMagnitude;
        }

        private static bool VoiceBusy() => (bool)typeof(LovePlusDemoBootstrap).GetProperty("LoverRenewalVoiceBusy", Private).GetValue(demo);
        private static T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(demo);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(demo, args);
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
            // The visible frame is opaque even when character materials write zero to target alpha.
            var pixels = new Texture2D(720, 1280, TextureFormat.RGB24, false);
            var cameraHost = new GameObject("Tutorial UI capture", typeof(Camera));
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
                world.Render(); camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 720, 1280), 0, 0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                world.targetTexture = oldTarget; world.aspect = oldAspect;
                world.cullingMask = oldWorldMask;
                for (var index = 0; index < uiObjects.Length; index++) uiObjects[index].gameObject.layer = uiLayers[index];
                canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldPlane;
                RenderTexture.active = oldActive; camera.targetTexture = null;
                target.Release(); UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static void Finish()
        {
            if (stopping) return;
            stopping = true; EditorApplication.update -= Tick; EditorApplication.isPlaying = false;
        }
    }
}
