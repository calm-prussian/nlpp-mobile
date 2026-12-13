using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Models;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Real Title dispatch, packaged scripts, presentation and isolated save-state replay.</summary>
    public static partial class LovePlusEventGalleryReplaySmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int GirlExitStage = 7;
        private const int ListConfirmStage = 8;
        private const int CategoryStage = 9;
        private const int GalleryOpenStage = 11;
        private static string oldSaveRoot;
        private static string oldContentRoot;
        private static bool oldSkipStartup;
        private static bool oldOptionsEnabled;
        private static EnterPlayModeOptions oldOptions;
        private static string output;
        private static string failure;
        private static bool stopping;
        private static bool verifyNeneSkirt;
        private static bool inspectNeneCelebration;
        private static bool celebrationUniformLine, celebrationMealLine;
        private static (uint Selector, string Clip)? celebrationExpectedMotion;
        private static double celebrationMotionDeadline;
        private static int celebrationMotionCaptureCount;
        private static int celebrationSamples;
        private static double nextCelebrationSample;
        private static int celebrationPreviousFrameRate, celebrationPreviousVSync;
        private static readonly List<object> celebrationSkirtFrames = new List<object>();
        private static float celebrationMinimumAlignment;
        private static bool verifyFirstDateBackground;
        private static bool verifyGalleryCheek;
        private static bool verifyGalleryWeather;
        private static bool verifyGalleryLoadingFade;
        private static bool verifyGalleryControls;
        private static bool verifySeasonalEncounter;
        private static bool verifyMemoryFollowup;
        private static bool verifyNeneCrossingOnly;
        private static bool verifyConfessionPresentation;
        private static ScenarioAsyncTicket forcedDialogueTicket;
        private static bool capturedRooftopConfession;
        private static int memoryFollowupSamples;
        private static double memoryFirstCreditImage;
        private static double memoryNextCreditImage;
        private static Vector3[] firstPetalVertices;
        private static double firstPetalFrameTime;
        private static bool galleryTennisLine;
        private static bool gallerySkipCovered;
        private static bool gallerySkipBackdropRevealed;
        private static bool gallerySkipListSliding;
        private static bool galleryChoiceHidden;
        private static double galleryChoiceDeadline;
        private const string DefaultSlotPreference = "LovePlus.FileSelect.LastSelectedSlot";
        private static int? previousDefaultSlot;
        private const int GallerySkipStage = 10;
        private static bool coveredStreetBackgroundWait;
        private static bool coveredStreetAppearanceWait;
        private static bool streetRevealed;
        private static double cheekDeadline;
        private static double weatherDeadline;
        private static int weatherFrames;
        private static int periodLookCalls;
        private static int previousRoomStyle;
        private static double poseDeadline;
        private static int stage;
        private static int caseIndex;
        private static double deadline;
        private static double nextAdvance;
        private static LovePlusDemoBootstrap host;
        private static LovePlusEventGalleryEntry entry;
        private static ScenarioRuntime observedRuntime;
        private static bool startedCorrectRoute;
        private static bool completed;
        private static bool injectingExpectedFault;
        private static int dialogueCount;
        private static int lastDialogueGeneration;
        private static string beforeScenario;
        private static string beforeProgression;
        private static string beforeStory;
        private static long beforeRevision;
        private static readonly List<object> Results = new List<object>();

        public static void RunNeneSkirtFromCommandLine()
        {
            verifyNeneSkirt = true;
            RunFromCommandLine();
        }

        public static void RunNeneCelebrationFromCommandLine()
        {
            inspectNeneCelebration = true;
            RunFromCommandLine();
        }

        public static void RunFirstDateBackgroundFromCommandLine()
        {
            verifyFirstDateBackground = true;
            RunFromCommandLine();
        }

        public static void RunGalleryCheekFromCommandLine()
        {
            verifyGalleryCheek = true;
            RunFromCommandLine();
        }

        public static void RunGalleryWeatherFromCommandLine()
        {
            verifyGalleryWeather = true;
            RunFromCommandLine();
        }

        public static void RunGalleryLoadingFadeFromCommandLine()
        {
            verifyGalleryLoadingFade = true;
            RunFromCommandLine();
        }

        public static void RunGalleryControlsFromCommandLine()
        {
            verifyGalleryControls = true;
            RunFromCommandLine();
        }

        public static void RunSeasonalEncounterFromCommandLine()
        {
            verifySeasonalEncounter = true;
            RunFromCommandLine();
        }

        public static void RunMemoryFollowupFromCommandLine()
        {
            verifyMemoryFollowup = true;
            RunFromCommandLine();
        }

        public static void RunConfessionPresentationFromCommandLine()
        {
            verifyConfessionPresentation = true;
            RunMemoryFollowupFromCommandLine();
        }

        public static void RunNeneCrossingFromCommandLine()
        {
            verifyNeneCrossingOnly = true;
            RunMemoryFollowupFromCommandLine();
        }

        // Requires a complete local LOVEPLUS_EXTERNAL_CONTENT_ROOT, no content is copied or mutated.
        // Do not pass -quit: this method exits after the PlayMode lifecycle finishes.
        public static void RunFromCommandLine()
        {
            var contentRoot = LovePlusExternalContentRoot.DefaultPath;
            if (!File.Exists(Path.Combine(contentRoot, "catalog.json")))
                throw new InvalidOperationException("Set LOVEPLUS_EXTERNAL_CONTENT_ROOT to the staged complete game content.");
            output = Path.GetFullPath("build/event-gallery-replay/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            if (capsuleSuite) output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_PLAYBACK_OUTPUT") ?? output);
            Directory.CreateDirectory(output);
            oldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            oldContentRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            oldSkipStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            Environment.SetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT", contentRoot);
            // Use the production asynchronous initialization: asset preparation
            // needs Unity frame callbacks even when copyright pages are skipped.
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            stopping = false;
            failure = null;
            host = null;
            caseIndex = stage = 0;
            if (verifyNeneCrossingOnly) caseIndex = 3;
            if (verifyConfessionPresentation) caseIndex = 2;
            Results.Clear();
            if (verifyGalleryControls || capsuleSuite)
            {
                previousDefaultSlot = PlayerPrefs.HasKey(DefaultSlotPreference) ? PlayerPrefs.GetInt(DefaultSlotPreference) : (int?)null;
                PlayerPrefs.SetInt(DefaultSlotPreference, verifyGalleryControls || capsuleLegacyControls ? 1 : 0);
            }
            EditorApplication.playModeStateChanged += StateChanged;
            Application.logMessageReceived += ObserveLog;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                if (inspectNeneCelebration)
                {
                    celebrationSkirtFrames.Clear();
                    celebrationMinimumAlignment = 1f;
                    celebrationPreviousFrameRate = Application.targetFrameRate;
                    celebrationPreviousVSync = QualitySettings.vSyncCount;
                    if (int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_CELEBRATION_FRAME_RATE"), out var frameRate) &&
                        frameRate > 0)
                    {
                        QualitySettings.vSyncCount = 0;
                        Application.targetFrameRate = frameRate;
                    }
                    LovePlusNativePhysicsController.EditorSolverStep += ObserveCelebrationSkirt;
                }
                deadline = EditorApplication.timeSinceStartup + 600;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                if (inspectNeneCelebration)
                {
                    LovePlusNativePhysicsController.EditorSolverStep -= ObserveCelebrationSkirt;
                    Application.targetFrameRate = celebrationPreviousFrameRate;
                    QualitySettings.vSyncCount = celebrationPreviousVSync;
                    File.WriteAllText(Path.Combine(output, "celebration-skirt-frames.json"),
                        JsonConvert.SerializeObject(celebrationSkirtFrames));
                }
                EditorApplication.playModeStateChanged -= StateChanged;
                Application.logMessageReceived -= ObserveLog;
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldSaveRoot);
                Environment.SetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT", oldContentRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = oldSkipStartup;
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                if (verifyGalleryControls || capsuleSuite)
                {
                    if (previousDefaultSlot.HasValue) PlayerPrefs.SetInt(DefaultSlotPreference, previousDefaultSlot.Value);
                    else PlayerPrefs.DeleteKey(DefaultSlotPreference);
                }
                File.WriteAllText(Path.Combine(output, "results.json"), JsonConvert.SerializeObject(
                    new { passed = failure == null, failure, cases = Results }, Formatting.Indented));
                if (failure == null) Debug.Log("LOVEPLUS_EVENT_GALLERY_REPLAY_OK: " + output);
                else Debug.LogError("LOVEPLUS_EVENT_GALLERY_REPLAY_FAILED: " + failure);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                if (failure != null) throw new InvalidOperationException(failure);
                Require(EditorApplication.timeSinceStartup < deadline,
                    "Replay timed out at stage " + stage + " entry " + entry?.Id + " ticket " + observedRuntime?.PendingTicket);
                if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || !Get<bool>(host, "demoInitialized")) return;
                // Native list/category clocks are not the live Title owner's
                // busy signal. Never issue the next click during its zoom.
                if (TitleNavigationMoving) return;
                if (capsuleSuite) { TickCapsulePlayback(); return; }
                if (stage == 0)
                {
                    BeginCase();
                    return;
                }
                var ui = Get<LovePlusEventGalleryUi>(host, "eventGalleryUi");
                if (stage == GalleryOpenStage)
                {
                    Require(ui != null && ui.IsVisible && ui.CurrentPage == LovePlusEventGalleryUi.Page.Home,
                        "Title dispatch opens GalleryHome after its actual white-strip entrance");
                    stage = CategoryStage;
                    return;
                }
                if (stage == CategoryStage)
                {
                    if (entry.Kind == LovePlusEventGalleryKind.MiniDrama && ui.CurrentPage == LovePlusEventGalleryUi.Page.Events &&
                        !TitleNavigationMoving && !ui.CategoryTransitionActive)
                        ui.SelectKind(entry.Kind); // Exercise legacy entries through the internal route.
                    else
                        ContinueCategoryRoute(ui, "回忆画廊", LovePlusEventGalleryUi.Page.Girls, entry.Girl);
                    return;
                }
                if (stage == GirlExitStage)
                {
                    if (ui.CurrentPage == LovePlusEventGalleryUi.Page.Girls || ui.EntryListTransitionActive) return;
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Entries && ui.Girl == entry.Girl,
                        "the actual Update loop opens the selected heroine list");
                    BeginReplay(ui);
                    return;
                }
                if (stage == ListConfirmStage)
                {
                    if (ui.IsVisible || ui.EntryListTransitionActive) return;
                    VerifyGalleryOpeningCover(opaque: true);
                    VerifyReplayStarted(ui);
                    stage = 1;
                    return;
                }
                SampleNameVoiceProbe();
                if (stage == GallerySkipStage)
                {
                    ObserveGallerySkip(ui);
                    return;
                }
                if (stage == 2)
                {
                    if (GalleryOpeningCoverActive) return;
                    if (ui.EntryListTransitionActive)
                    {
                        if (verifyGalleryControls && completed) ObserveGalleryListSlide(ui, "gallery-end-slide");
                        return;
                    }
                    Require(ui.IsVisible && ui.CurrentPage == LovePlusEventGalleryUi.Page.Entries &&
                        ui.Kind == entry.Kind && ui.Girl == entry.Girl &&
                        (verifyGalleryControls || verifySeasonalEncounter || verifyMemoryFollowup && caseIndex != 2 || completed
                            ? ui.SelectedEntry == null : ui.SelectedEntry?.Id == entry.Id),
                        "replay returns to the same gallery list with the expected selection");
                    Require(!Get<bool>(host, "eventGalleryReplay") && Get<ScenarioRuntimeDriver>(host, "scenarioDriver") == null,
                        "return releases the replay driver and replay mode");
                    if (verifySeasonalEncounter)
                    {
                        Call("RefreshScenarioChromeVisibility");
                        var dialogue = Get<GameObject>(host, "dialogueRoot").transform;
                        Require(dialogue.Find("Original Top Bar").gameObject.activeSelf &&
                            dialogue.Find("Original Status Bar").gameObject.activeSelf,
                            "ordinary dialogue chrome is available after leaving gallery playback");
                    }
                    Require(Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation")
                        .RoomStyle == previousRoomStyle, "return restores the previous room style");
                    if (verifyFirstDateBackground)
                        LovePlusScenarioCapture.Capture(host, output, $"first-date-{entry.Girl}-return", 720, 1280);
                    CheckSaveUnchanged();
                    if (verifyGalleryControls && completed)
                        Require(gallerySkipListSliding, "natural END returns through the same vertical list entrance");
                    if (verifyNameVoices) VerifyNameVoiceRetired();
                    Results.Add(new { entry.Id, entry.Token, entry.ObjectIndex, entry.EntrySelector,
                        dialogueCount, completed, interrupted = (verifyGalleryControls || verifySeasonalEncounter || verifyMemoryFollowup) && !completed ||
                            verifyNeneSkirt || inspectNeneCelebration || UsesInterruptedCases && caseIndex == 1,
                        faultRecovery = UsesInterruptedCases && caseIndex == 2,
                        saveUnchanged = true, skirtVerified = verifyNeneSkirt, periodLookCalls, names = NameVoiceReceipt() });
                    var caseCount = inspectNeneCelebration ? 1 :
                        verifyMemoryFollowup || verifySeasonalEncounter ? 4 : verifyGalleryCheek || verifyGalleryWeather ? 1 : 3;
                    if (++caseIndex == caseCount) { Finish(); return; }
                    stage = 0;
                    return;
                }
                if (GalleryOpeningCoverActive) return;
                var driver = Get<ScenarioRuntimeDriver>(host, "scenarioDriver");
                if (completed)
                {
                    Require(!inspectNeneCelebration, "Celebration replay completed before its restaurant checkpoint.");
                    Require(!verifyConfessionPresentation, "confession and summer replay reach their requested checkpoints");
                    Require(!verifyGalleryControls || caseIndex == 2, "skip cases must stop through the button");
                    Require((!UsesInterruptedCases || caseIndex == 0) && dialogueCount > 0 && startedCorrectRoute,
                        "memory completed naturally after the correct route and visible dialogue");
                    if (verifyFirstDateBackground) Require(periodLookCalls == 1, "native1180 ran exactly once");
                    if (verifyGalleryLoadingFade)
                        Require(coveredStreetBackgroundWait && streetRevealed, "the black transition covers the street load and reveals it");
                    stage = 2;
                    return;
                }
                if (driver?.Runtime == null) return;
                var runtime = driver.Runtime;
                Require(runtime.Status != ScenarioRuntimeStatus.Faulted, "runtime fault: " + runtime.Error);
                if (verifySeasonalEncounter)
                {
                    VerifySeasonalEncounter();
                    return;
                }
                if (verifyGalleryLoadingFade) SampleGalleryLoadingFade();
                if (verifyMemoryFollowup && SampleMemoryFollowup(runtime)) return;
                if (observedRuntime != runtime)
                {
                    observedRuntime = runtime;
                    runtime.ExecutionCompleted += (_, __) => completed = true;
                    if (verifyFirstDateBackground)
                    {
                        var background = Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation");
                        LovePlusBackgroundResolution before = null;
                        runtime.NativeCommandStarted += context =>
                        {
                            if (context.Operation.function_id == 1180) before = background.Current;
                        };
                        runtime.NativeCommandExecuted += (context, result) =>
                        {
                            if (context.Operation.function_id != 1180) return;
                            Require(before != null && (before.OptionMask & 0x40) != 0 &&
                                ReferenceEquals(before, background.Current) && result.ReturnValue == 0,
                                "native1180 returned without modifying the current night background");
                            periodLookCalls++;
                        };
                    }
                    Require(!ReferenceEquals(runtime.GameState, Get<LovePlusPersistentSession>(host, "persistentSession").ScenarioState),
                        "the scenario driver uses isolated replay state");
                    Require(Get<int>(host, "scriptBankObjectIndex") == entry.ObjectIndex &&
                        Get<int>(host, "scriptBankEntrySelector") == entry.EntrySelector,
                        "driver launch arguments preserve the original object and entry selector");
                }
                if (verifyNeneSkirt && dialogueCount >= 3 && stage != 3)
                {
                    poseDeadline = EditorApplication.timeSinceStartup + 4;
                    stage = 3;
                }
                if (verifyNeneSkirt && stage == 3)
                {
                    if (EditorApplication.timeSinceStartup < poseDeadline) return;
                    var snapshot = LovePlusStorySkirtProbe.Snapshot(UnityEngine.Object.FindObjectsOfType<LovePlus.Models.LovePlusNativePhysicsController>()
                        .First(value => value.HasPart(2)));
                    File.WriteAllText(Path.Combine(output, "physics-" + caseIndex + ".json"), snapshot.ToString());
                    var skirt = snapshot.Single(row => (int)row["definition"]["part"] == 2);
                    var positions = skirt["positions"].ToObject<float[][]>();
                    var targets = skirt["targets"].ToObject<float[][]>();
                    Vector3 Point(float[] p) => new Vector3(p[0], p[1], p[2]);
                    for (var i = 1; i < positions.Length; i++)
                    {
                        if ((bool)skirt["definition"]["bones"][i]["lock"]) continue;
                        var original = Point(targets[i]) - Point(targets[i - 1]);
                        var simulated = Point(positions[i]) - Point(positions[i - 1]);
                        Require(Vector3.Dot(original.normalized, simulated.normalized) > 0,
                            "Nene restaurant skirt folded back after the unblended entrance motion: node " + i);
                    }
                    Call("ReturnToEventGallery");
                    stage = 2;
                    return;
                }
                CheckSaveUnchanged();
                var generation = Get<int>(host, "scenarioDialoguePresentationGeneration");
                var visibleLine = Get<Text>(host, "dialogueLineText");
                if (inspectNeneCelebration && SampleNeneCelebration(runtime)) return;
                if (verifyGalleryControls && caseIndex == 1 && runtime.PendingTicket?.Kind == ScenarioTicketKind.Choice && !galleryChoiceHidden)
                {
                    if (galleryChoiceDeadline == 0) galleryChoiceDeadline = EditorApplication.timeSinceStartup + 1;
                    var drawn = Get<Button>(host, "eventGallerySkipButton").gameObject.activeInHierarchy;
                    if (drawn && EditorApplication.timeSinceStartup < galleryChoiceDeadline) return;
                    Require(!drawn && !Get<LovePlusDialoguePresenter>(host, "dialoguePresenter").IsScenarioWindowVisible,
                        "choice-only presentation hides the skip button with the dialogue window");
                    galleryChoiceHidden = true;
                }
                if (verifyGalleryControls && (galleryTennisLine || caseIndex == 1 && galleryChoiceHidden &&
                    runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue && !string.IsNullOrWhiteSpace(visibleLine.text)))
                {
                    VerifyGallerySkip(visibleLine);
                    return;
                }
                if (verifyGalleryWeather && weatherDeadline != 0)
                {
                    if (EditorApplication.timeSinceStartup < weatherDeadline) return;
                    var leaves = GameObject.Find("Original red leaves")?.GetComponent<MeshFilter>();
                    Require(leaves != null && leaves.sharedMesh.bounds.size.sqrMagnitude > 0,
                        "autumn background emitted the original leaf atlas geometry");
                    var receivers = Get<Transform>(host, "originalCharacterCoordinateRoot").GetComponentsInChildren<Renderer>();
                    var properties = new MaterialPropertyBlock();
                    Require(receivers.Any(renderer =>
                    {
                        renderer.GetPropertyBlock(properties);
                        return renderer.enabled && properties.GetFloat("_NativeSunbeamsReceiver") == 1;
                    }), "the visible actor receives the autumn background projection");
                    LovePlusScenarioCapture.Capture(host, output, "autumn-" + weatherFrames++, 608, 1344);
                    weatherDeadline = EditorApplication.timeSinceStartup + .8;
                    if (weatherFrames < 2) return;
                    Call("ReturnToEventGallery");
                    stage = 2;
                    return;
                }
                if (verifyGalleryCheek && cheekDeadline != 0)
                {
                    if (EditorApplication.timeSinceStartup < cheekDeadline) return;
                    var model = Get<LovePlusExternalModelCommandSession>(host, "scenarioFashionSession");
                    var face = model.ActivePresentation.GazeState.FaceColor;
                    var materials = Get<Transform>(host, "originalCharacterCoordinateRoot").GetComponentsInChildren<Renderer>()
                        .Where(renderer => renderer.enabled)
                        .SelectMany(renderer => renderer.sharedMaterials).Where(material => material != null).Distinct()
                        .Where(material => material.GetTag("LovePlusComplexModel", false, "").EndsWith("_face", StringComparison.Ordinal))
                        .Where(material => material.GetVectorArray("_NativeTevRgbSources").Any(row => row.w == 2))
                        .ToArray();
                    var materialColors = materials.Select(material =>
                        material.name + "=" + material.GetVectorArray("_NativeTevConstants")[2] + "/" + material.GetTexture("_NativeTex1")?.name);
                    Debug.Log($"GALLERY_CHEEK: selector={model.ActivePresentation.CurrentFaceSelector}, locked={face.Locked}, " +
                        $"alpha={face.Current}, target={face.Target}, material={string.Join(", ", materialColors)}");
                    LovePlusScenarioCapture.Capture(host, output, "burger-cheek", 608, 1344);
                    Require(materials.Length > 0 && model.ActivePresentation.CurrentFaceSelector == 12 &&
                        face.Target == .5f && face.Current == .5f &&
                        materials.All(material => material.GetVectorArray("_NativeTevConstants")[2] == face.Constant),
                        "gallery face 12 publishes the native constant to the visible face");
                    Call("ReturnToEventGallery");
                    stage = 2;
                    return;
                }
                if (generation != lastDialogueGeneration && visibleLine.gameObject.activeInHierarchy &&
                    !string.IsNullOrWhiteSpace(visibleLine.text))
                {
                    lastDialogueGeneration = generation;
                    dialogueCount++;
                    if (verifyFirstDateBackground && dialogueCount == 1)
                    {
                        var background = Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation");
                        Require(background.RoomStyle == LovePlusEventGalleryReplayContext.UnassociatedRoomStyle &&
                            background.Current?.RequestedSelector == 489, "the opening dialogue uses the private gallery room");
                        LovePlusScenarioCapture.Capture(host, output, $"first-date-{entry.Girl}-room", 720, 1280);
                    }
                    if (caseIndex != 0 && UsesInterruptedCases)
                    {
                        Require(startedCorrectRoute, "replay launches the exact catalog route");
                        if (caseIndex == 1) Call("ReturnToEventGallery");
                        else
                        {
                            injectingExpectedFault = true;
                            try { Call("OnScenarioFaulted", new InvalidOperationException("Injected gallery replay smoke fault")); }
                            finally { injectingExpectedFault = false; }
                        }
                        stage = 2;
                        return;
                    }
                }
                if (EditorApplication.timeSinceStartup < nextAdvance) return;
                nextAdvance = EditorApplication.timeSinceStartup + .12;
                if (runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue && dialogueCount > 0)
                    Call("OnScenarioAdvance");
                else if (runtime.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                {
                    var selectedChoice = verifyGalleryLoadingFade && caseIndex == 1 ? 2 : 1;
                    var choice = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(button =>
                        button.name == "Scenario Choice " + selectedChoice && button.IsActive() && button.IsInteractable());
                    choice?.onClick.Invoke();
                }
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
                Finish();
            }
        }

        private static bool UsesInterruptedCases =>
            !verifyNameVoices && !verifyFirstDateBackground && !verifyNeneSkirt && !verifyGalleryLoadingFade &&
            !verifyGalleryControls && !verifySeasonalEncounter && !verifyMemoryFollowup && !inspectNeneCelebration;

        private static bool SampleNeneCelebration(ScenarioRuntime runtime)
        {
            if (runtime.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return false;
            if (celebrationExpectedMotion is { } expected)
            {
                var activeFashion = Get<LovePlusExternalModelCommandSession>(host, "scenarioFashionSession");
                var playing = activeFashion?.CurrentMotionSelector == expected.Selector &&
                    activeFashion.CurrentMotion.Contains(expected.Clip, StringComparison.Ordinal);
                if (!playing || activeFashion.MotionElapsedSeconds < .65f)
                {
                    Require(EditorApplication.timeSinceStartup < celebrationMotionDeadline,
                        $"Restaurant selector {expected.Selector} did not play {expected.Clip}: {activeFashion?.CurrentMotion}");
                    return true;
                }
                LovePlusScenarioCapture.Capture(host, output, $"celebration-motion-{expected.Selector}", 608, 1344);
                Debug.Log($"LOVEPLUS_NENE_RESTAURANT_MOTION_PLAYED selector={expected.Selector} clip={activeFashion.CurrentMotion}");
                celebrationExpectedMotion = null;
                celebrationMotionCaptureCount++;
            }
            var bg = Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation");
            if (celebrationUniformLine && celebrationSamples < 15)
            {
                Require(bg.Current?.Resource.background_id == 10171u && bg.IsUsingHighDefinitionAsset,
                    "Dixie's must use the user's corrected HD background for its original image identity.");
                if (EditorApplication.timeSinceStartup < nextCelebrationSample) return true;
                var physics = UnityEngine.Object.FindObjectsOfType<LovePlus.Models.LovePlusNativePhysicsController>()
                    .FirstOrDefault(value => value.HasPart(2));
                Require(physics != null, "The restaurant uniform must have a real skirt physics part.");
                var snapshot = LovePlusStorySkirtProbe.Snapshot(physics);
                File.WriteAllText(Path.Combine(output, $"celebration-physics-{celebrationSamples:D2}.json"), snapshot.ToString());
                if (celebrationSamples % 5 == 0)
                    LovePlusScenarioCapture.Capture(host, output, $"celebration-skirt-{celebrationSamples:D2}", 608, 1344);
                nextCelebrationSample = EditorApplication.timeSinceStartup + .08;
                return ++celebrationSamples < 15;
            }
            if (!celebrationMealLine || bg.Current?.Resource.background_id != 10166u) return false;
            var model = Get<LovePlusLplusSceneObjectPresenter>(bg, "sceneObject").VisibleObject;
            var fashion = Get<LovePlusExternalModelCommandSession>(host, "scenarioFashionSession");
            if (model == null || !model.activeInHierarchy || fashion?.HasVisiblePublishedAppearance != true) return false;
            Require(celebrationSamples == 15, "The replay skipped the earlier uniform checkpoint.");
            Require(celebrationMotionCaptureCount == 3, "The replay missed a restaurant motion checkpoint.");
            Require(celebrationSkirtFrames.Count > 100 && celebrationMinimumAlignment > 0f,
                "The actual Dixie's uniform skirt reversed during a clothing motion: " + celebrationMinimumAlignment);
            LovePlusScenarioCapture.Capture(host, output, "celebration-table", 608, 1344,
                camera => Require(camera.fieldOfView is > 25f and < 28f,
                    "The portrait seated camera must frame the near edge below the viewport."));
            Call("ReturnToEventGallery");
            stage = 2;
            return true;
        }

        private static void ObserveCelebrationSkirt(
            LovePlusNativePhysicsController owner, int part, float seconds, bool reset, bool after)
        {
            if (!after || part != 2 || host == null ||
                Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation")
                    ?.Current?.Resource.background_id != 10171u) return;
            var fashion = Get<LovePlusExternalModelCommandSession>(host, "scenarioFashionSession");
            if (fashion?.ActiveVisual != owner.gameObject) return;
            const BindingFlags groupFlags = BindingFlags.Instance | BindingFlags.Public;
            foreach (var group in Get<System.Collections.IEnumerable>(owner, "groups"))
            {
                var type = group.GetType();
                var definition = (LovePlusPhysicsGroup)type.GetField("Definition", groupFlags).GetValue(group);
                if (definition.part != 2 || !definition.source.StartsWith("Package_00985/", StringComparison.Ordinal)) continue;
                var solver = (LovePlusNativePhysicsSolver)type.GetField("Solver", groupFlags).GetValue(group);
                var targets = (Vector3[])type.GetField("Targets", groupFlags).GetValue(group);
                var alignment = 1f;
                for (var index = 1; index < targets.Length; index++)
                {
                    if (definition.bones[index].@lock) continue;
                    var animated = targets[index] - targets[index - 1];
                    var simulated = solver.Positions[index] - solver.Positions[index - 1];
                    alignment = Mathf.Min(alignment, Vector3.Dot(animated.normalized, simulated.normalized));
                }
                celebrationMinimumAlignment = Mathf.Min(celebrationMinimumAlignment, alignment);
                celebrationSkirtFrames.Add(new { frame = Time.frameCount, seconds, reset, alignment, motion = fashion.CurrentMotion });
            }
        }

        private static bool SampleMemoryFollowup(ScenarioRuntime runtime)
        {
            var line = Get<Text>(host, "dialogueLineText");
            if (caseIndex == 0 && line.text.Contains("一个电话就直接被录用了"))
            {
                var background = Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation");
                Require(background.Current?.Resource.background_id == 10021, "autumn starts in the original park");
                var leaves = GameObject.Find("Original red leaves")?.GetComponent<MeshFilter>();
                if (leaves == null || leaves.sharedMesh.bounds.size.sqrMagnitude <= 0) return true;
                if (memoryFollowupSamples == 0)
                {
                    firstPetalVertices = leaves.sharedMesh.vertices;
                    firstPetalFrameTime = EditorApplication.timeSinceStartup;
                    LovePlusScenarioCapture.Capture(host, output, "autumn-park-01", 608, 1344);
                    memoryFollowupSamples++;
                    return true;
                }
                if (EditorApplication.timeSinceStartup - firstPetalFrameTime < .7) return true;
                Require(!firstPetalVertices.SequenceEqual(leaves.sharedMesh.vertices), "red leaves move in the original park");
                LovePlusScenarioCapture.Capture(host, output, "autumn-park-02", 608, 1344);
                VerifyCommonSeasonalEffects(background);
                dialogueCount++;
                PressGallerySkip(startedCorrectRoute);
                return true;
            }
            if (caseIndex == 0) return true;
            if (caseIndex == 1 && line.text.Contains("录不完啊"))
            {
                if (EditorApplication.timeSinceStartup < firstPetalFrameTime) return true;
                var background = Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation");
                Require(background.Current?.Resource.background_id == 10765, "the borrowing record opens in the original library");
                var root = GameObject.Find("Original background model");
                var table = root.GetComponentsInChildren<Renderer>().First(value => value.name.StartsWith("table_prop::"));
                var fashion = Get<LovePlusExternalModelCommandSession>(host, "scenarioFashionSession");
                Require(fashion.CurrentMotionSelector == 90 && Mathf.Abs(root.transform.InverseTransformPoint(table.bounds.center).y - 1.05f) < .002f,
                    "the original seated motion uses the fitted library desk plane");
                Debug.Log($"LOVEPLUS_GALLERY_LIBRARY_POSE: motion={fashion.CurrentMotionSelector}, " +
                    $"frame={fashion.MotionPhaseFrame:F2}, surfaceY={table.bounds.center.y:F4}");
                LovePlusScenarioCapture.Capture(host, output, "library-" + memoryFollowupSamples++, 608, 1344);
                firstPetalFrameTime = EditorApplication.timeSinceStartup + .65;
                if (memoryFollowupSamples >= 2)
                {
                    dialogueCount++;
                    PressGallerySkip(startedCorrectRoute);
                }
                return true;
            }
            if (caseIndex == 1) return true;
            if (caseIndex == 2)
            {
                if (verifyConfessionPresentation && VerifyForcedDialogue(runtime, line)) return true;
                var staff = Get<LovePlusCapsuleStaffRoll>(host, "scenarioStaffRoll");
                var roll = staff?.VisibleModeForCapture() ?? -1;
                var sprite = Get<LovePlusEventSpritePresentationController>(host, "eventSpritePresentation");
                var screen = Get<UnityScenarioScreenSink>(host, "screenPresentation");
                var selector = sprite.Current?.RequestedSelector;
                var now = Time.realtimeSinceStartupAsDouble;
                if (selector is >= 0x52 and <= 0x55 && memoryFirstCreditImage == 0) memoryFirstCreditImage = now;
                if (selector == 0x56 && memoryNextCreditImage == 0) memoryNextCreditImage = now;
                if (roll == memoryFollowupSamples)
                {
                    Require(roll == 0 ? !sprite.IsVisible : sprite.IsVisible, "credits overlay the authored 3D scene or CG");
                    var creditRoot = GameObject.Find("Memory Gallery Staff Roll");
                    Require(creditRoot != null && ((RectTransform)creditRoot.transform).anchorMax == Vector2.one,
                        "memory credits use the portrait viewport");
                    if (verifyConfessionPresentation)
                    {
                        Require(capturedRooftopConfession && forcedDialogueTicket != null &&
                            !ReferenceEquals(runtime.PendingTicket, forcedDialogueTicket),
                            "the confession advances the forced line without a tap");
                        CaptureMemoryCreditLayout(staff, creditRoot, roll, "memory-staff-" + memoryFollowupSamples++);
                        if (roll == 1) CaptureMemoryCreditPages(staff, creditRoot);
                    }
                    else
                    {
                        LovePlusScenarioCapture.Capture(host, output, "memory-staff-" + memoryFollowupSamples++, 608, 1344);
                    }
                }
                // Leave enough time to observe a sheet transition with real script timing.
                if (memoryFollowupSamples == 2 && selector == 0x56 && screen.OverlayAlpha == 0f && !screen.IsFading)
                {
                    Require(memoryFirstCreditImage > 0 && memoryNextCreditImage > memoryFirstCreditImage,
                        "the first credits illustration precedes the second");
                    Debug.Log($"LOVEPLUS_GALLERY_CREDIT_CG_INTERVAL: {memoryNextCreditImage - memoryFirstCreditImage:F3}s");
                    LovePlusScenarioCapture.Capture(host, output, "memory-staff-next-cg", 608, 1344);
                    Call("ReturnToEventGallery");
                    Require(Get<LovePlusCapsuleStaffRoll>(host, "scenarioStaffRoll") == null,
                        "return retires the memory credit owner");
                    stage = 2;
                    return true;
                }
            }
            if (caseIndex == 3 && verifyConfessionPresentation)
                return VerifySummerPause(line);
            if (caseIndex == 3)
            {
                var sprite = Get<LovePlusEventSpritePresentationController>(host, "eventSpritePresentation");
                var screen = Get<UnityScenarioScreenSink>(host, "screenPresentation");
                var background = Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation");
                if (sprite.IsVisible && sprite.Current?.RequestedSelector == 0x5b)
                {
                    if (memoryFollowupSamples == 0 && screen.FadeColor == Color.white && screen.OverlayAlpha is > .35f and < .75f)
                    {
                        LovePlusScenarioCapture.Capture(host, output, "nene-crossing-white-fade", 608, 1344);
                        memoryFollowupSamples++;
                    }
                    if (memoryFollowupSamples == 1 && runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue &&
                        screen.OverlayAlpha == 0f)
                    {
                        LovePlusScenarioCapture.Capture(host, output, "nene-crossing-dialogue", 608, 1344);
                        memoryFollowupSamples++;
                    }
                }
                if (background.Current?.RequestedSelector == 468 && runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue &&
                    line.gameObject.activeInHierarchy && screen.OverlayAlpha == 0f &&
                    Get<Button>(host, "eventGallerySkipButton").IsActive())
                {
                    Require(memoryFollowupSamples == 2 && !sprite.IsVisible &&
                        background.Current.Resource.background_id == 11079, "the crossing dissolves into the authored city scene");
                    LovePlusScenarioCapture.Capture(host, output, "nene-crossing-city", 608, 1344);
                    PressGallerySkip(startedCorrectRoute);
                    return true;
                }
            }
            return false;
        }

        private static bool VerifyForcedDialogue(ScenarioRuntime runtime, Text line)
        {
            var presenter = Get<LovePlusDialoguePresenter>(host, "dialoguePresenter");
            if (!presenter.ForceAutoMessage || runtime.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return false;
            if (!presenter.HasScenarioLine) return true;
            var advance = Get<Button>(presenter, "advanceButton");
            var auto = Get<Button>(presenter, "autoModeButton");
            var art = Get<Image>(presenter, "autoModeImage");
            Require(!auto.gameObject.activeSelf && !art.gameObject.activeSelf && !advance.IsInteractable(),
                "native forced AUTO conceals the toggle and disables manual advance");
            if (forcedDialogueTicket == null && Get<Coroutine>(presenter, "scenarioLineCoroutine") != null)
            {
                var typed = line.text;
                var ticket = runtime.PendingTicket;
                advance.onClick.Invoke();
                Require(line.text == typed && ReferenceEquals(runtime.PendingTicket, ticket),
                    "a tap during forced typing cannot finish or advance the line");
                forcedDialogueTicket = ticket;
                LovePlusScenarioCapture.Capture(host, output, "confession-forced-auto", 608, 1344);
            }
            if (!capturedRooftopConfession && line.text.StartsWith("是不是", StringComparison.Ordinal))
            {
                capturedRooftopConfession = true;
                LovePlusScenarioCapture.Capture(host, output, "confession-rooftop", 608, 1344);
            }
            dialogueCount = Mathf.Max(1, dialogueCount);
            return true;
        }

        private static bool VerifySummerPause(Text line)
        {
            var presenter = Get<LovePlusDialoguePresenter>(host, "dialoguePresenter");
            var full = Get<string>(presenter, "scenarioLineText");
            if (!presenter.HasScenarioLine || string.Concat(full.Where(c => !char.IsWhiteSpace(c))) != "・・・")
                return false;
            if (line.text != full) return true;
            Require(full == "・\n・\n・" && line.alignment == TextAnchor.UpperCenter,
                "the summer encounter pause preserves three centered rows");
            LovePlusScenarioCapture.Capture(host, output, "manaka-summer-pause", 608, 1344);
            dialogueCount++;
            PressGallerySkip(startedCorrectRoute);
            return true;
        }

        private static void VerifyMemoryCreditLayout(GameObject creditRoot, int mode)
        {
            var credit = (RectTransform)creditRoot.transform;
            var scale = Mathf.Min(credit.rect.width / 320, credit.rect.height / 240);
            var limit = Mathf.Max(1, Mathf.RoundToInt(16 * scale));
            var visible = credit.GetComponentsInChildren<Text>()
                .Where(label => !string.IsNullOrWhiteSpace(label.text)).ToArray();
            Require(visible.Length != 0 && visible.All(label => label.fontSize <= limit),
                "memory credits are four reference pixels smaller");
            if (mode == 0)
            {
                var box = (RectTransform)Get<GameObject>(host, "dialogueRoot").transform.Find("Original Dialogue Window");
                var label = visible.Single().rectTransform;
                float Top(RectTransform rect) => credit.InverseTransformPoint(rect.TransformPoint(0, rect.rect.yMax, 0)).y;
                Require(Top(label) - label.rect.height > Top(box), "walking credits sit above the dialogue window");
                return;
            }
            Require(visible.All(label => label.alignment == TextAnchor.MiddleCenter),
                "scrolling credit headings and names center in their own cells");
            foreach (var label in visible)
                Require(label.preferredWidth + 1f <= label.rectTransform.rect.width &&
                        label.preferredHeight <= label.rectTransform.rect.height,
                    "each printed credit fits its own row and column: " + label.text);
            foreach (var group in visible.GroupBy(label => label.rectTransform.parent))
            {
                var boxes = group.Select(label =>
                {
                    var rect = label.rectTransform;
                    return new Rect(rect.anchoredPosition.x + rect.rect.xMin,
                        rect.anchoredPosition.y + rect.rect.yMin, rect.rect.width, rect.rect.height);
                }).ToArray();
                for (var first = 0; first < boxes.Length; first++)
                for (var second = first + 1; second < boxes.Length; second++)
                    Require(!boxes[first].Overlaps(boxes[second]), "credit row and column rectangles stay separate");
            }
        }

        private static void CaptureMemoryCreditLayout(LovePlusCapsuleStaffRoll staff, GameObject root, int mode, string name)
        {
            void Reflow() => typeof(LovePlusCapsuleStaffRoll).GetMethod("RefreshView", Private).Invoke(staff, null);
            LovePlusScenarioCapture.Capture(host, output, name, 608, 1344, reflow: Reflow,
                verify: () => VerifyMemoryCreditLayout(root, mode));
        }

        private static void CaptureMemoryCreditPages(LovePlusCapsuleStaffRoll staff, GameObject creditRoot)
        {
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            var field = typeof(LovePlusCapsuleStaffRoll).GetField("child", Private);
            var live = (LovePlusStaffRollPlayback)field.GetValue(staff);
            var refresh = typeof(LovePlusCapsuleStaffRoll).GetMethod("RefreshView", Private);
            try
            {
                foreach (var (name, search) in new[]
                {
                    ("cast", "青春的一页：姐崎宁宁"), ("columns", "THIN HEE CHONG"), ("dedication", "▲苗字▲")
                })
                {
                    var page = Enumerable.Range(0, LovePlusStaffRollContent.ScrollPageCount).First(index =>
                        LovePlusStaffRollContent.ScrollRows(index, text.Resolve).Any(row =>
                            row.center?.Contains(search) == true || row.left?.Contains(search) == true));
                    var preview = new LovePlusStaffRollPlayback(live.Girl, 1, true, 0);
                    var found = false;
                    for (var tick = 1; tick <= 8500 && !found; tick++)
                    {
                        preview.Tick(tick * .026);
                        for (var strip = 0; strip < 4; strip++)
                        {
                            if (preview.StripPage(strip) == page && preview.StripPosition(strip) >= 310f)
                                found = true;
                        }
                    }
                    Require(found, "the original scroll reaches credit page " + page);
                    field.SetValue(staff, preview);
                    CaptureMemoryCreditLayout(staff, creditRoot, 1, $"memory-staff-{name}");
                    if (name == "dedication")
                    {
                        var resolver = Get<LovePlusDialogueTextResolver>(host, "dialogueTextResolver");
                        var nameText = resolver.Resolve("▲苗字▲ ▲名前▲", richText: false);
                        var labels = creditRoot.GetComponentsInChildren<Text>();
                        Require(nameText.IsFullyResolved && labels.Any(label => label.text == nameText.Text) &&
                                labels.Any(label => label.text == "*"),
                            "the ending dedication displays the replay profile name and the original separator");
                    }
                }
            }
            finally
            {
                field.SetValue(staff, live);
                refresh.Invoke(staff, null);
            }
        }

        private static void VerifyCommonSeasonalEffects(LovePlusBackgroundPresentationController background)
        {
            var particles = Get<object>(background, "sceneWeatherEffects");
            void Select(uint identity, int weather)
            {
                particles.GetType().GetMethod("Select", Private).Invoke(particles, new object[] { identity, weather });
                particles.GetType().GetMethod("Advance", Private).Invoke(particles,
                    new object[] { 1f / 30, Vector3.zero, true, Color.black, 0f });
            }
            string ParticleTexture(string name) =>
                GameObject.Find(name)?.GetComponent<MeshRenderer>().sharedMaterial.mainTexture.name;
            Select(10048, 0);
            Require(ParticleTexture("Original ginkgo leaves") == "ginkgo", "slot 2 uses the original ginkgo atlas");
            Select(10021, 2);
            Require(GameObject.Find("Original scene rain") != null && GameObject.Find("Original ginkgo leaves") == null &&
                GameObject.Find("Original red leaves") == null, "rain suppresses falling leaves");
            Select(10021, 3);
            Require(GameObject.Find("Original scene snow") != null && GameObject.Find("Original scene rain") == null,
                "snow replaces the rain layer");
            Select(10364, 0);
            Require(ParticleTexture("Original scene fireflies") == "rgb8_firefly",
                "slot 4 uses the original firefly texture");
            Select(10021, 0);
            Debug.Log("LOVEPLUS_GALLERY_COMMON_SEASONAL_EFFECTS_OK");
        }

        private static void VerifySeasonalEncounter()
        {
            var line = Get<Text>(host, "dialogueLineText");
            var button = Get<Button>(host, "eventGallerySkipButton");
            if (!button.IsActive()) return;
            VerifyGalleryChrome(host);
            var background = Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation");
            var resource = background.Current?.Resource;
            Require(resource != null, "the seasonal encounter has an active background");
            var flowering = caseIndex == 0;
            var autumn = caseIndex == 3;
            var leafMesh = GameObject.Find(autumn ? "Original red leaves" : "Original cherry blossoms")?.GetComponent<MeshFilter>();
            var season = new[] { "spring", "summer", "winter", "autumn" }[caseIndex];
            if (caseIndex == 0 && dialogueCount > 0)
            {
                if (dialogueCount == 1 && line.text.Contains("春天果然人手不够啊"))
                {
                    Require(resource.background_id == 10015 && leafMesh != null, "the petals remain active on the second park line");
                    LovePlusScenarioCapture.Capture(host, output, "encounter-spring-park-second-line", 608, 1344);
                    dialogueCount++;
                    Call("OnScenarioAdvance");
                }
                else if (dialogueCount == 2 && line.text.Contains("家庭餐厅"))
                {
                    Require(resource.background_id != 10015 && leafMesh == null, "the next background retires the park petals");
                    Debug.Log($"LOVEPLUS_GALLERY_SPRING_PARK_END_OK: nextBackground={resource.background_id}");
                    dialogueCount++;
                    PressGallerySkip(startedCorrectRoute);
                }
                return;
            }
            if (!line.text.Contains("一个电话就直接被录用了")) return;
            if (flowering || autumn)
            {
                Require(resource.background_id == (flowering ? 10015u : 10021u) && leafMesh != null &&
                    leafMesh.GetComponent<MeshRenderer>().sharedMaterial.mainTexture.name == (flowering ? "cherry_blossom" : "red_leaves"),
                    "the seasonal park uses the original foreground particle texture");
                var vertices = leafMesh.sharedMesh.vertices;
                var camera = Get<Camera>(host, "worldCamera");
                if (!vertices.Any(vertex =>
                {
                    if (vertex == Vector3.zero) return false;
                    var point = camera.WorldToViewportPoint(leafMesh.transform.TransformPoint(vertex));
                    return point.z > camera.nearClipPlane && point.x > .05f && point.x < .95f &&
                        point.y > .25f && point.y < .95f;
                })) return;
                if (firstPetalVertices == null)
                {
                    firstPetalVertices = vertices;
                    firstPetalFrameTime = EditorApplication.timeSinceStartup;
                    LovePlusScenarioCapture.Capture(host, output, $"encounter-{season}-particles-first", 608, 1344);
                    return;
                }
                if (EditorApplication.timeSinceStartup - firstPetalFrameTime < .25) return;
                Require(!vertices.SequenceEqual(firstPetalVertices), "foreground particles move during the opening line");
            }
            else Require(leafMesh == null, "non-spring encounter does not show cherry blossoms");
            Debug.Log($"LOVEPLUS_GALLERY_ENCOUNTER_OK: id={entry.Id}, background={resource.background_id}, particles={leafMesh != null}");
            LovePlusScenarioCapture.Capture(host, output, "encounter-" + season, 608, 1344);
            dialogueCount = 1;
            if (flowering) Call("OnScenarioAdvance");
            else
            {
                if (autumn) VerifyCommonSeasonalEffects(background);
                PressGallerySkip(startedCorrectRoute);
            }
        }

        internal static void VerifyGalleryChrome(LovePlusDemoBootstrap owner)
        {
            var dialogue = Get<GameObject>(owner, "dialogueRoot").transform;
            Require(!dialogue.Find("Original Top Bar").gameObject.activeSelf &&
                !dialogue.Find("Original Status Bar").gameObject.activeSelf,
                "gallery playback hides the season bar and the entire status surface");
            var button = Get<Button>(owner, "eventGallerySkipButton");
            var canvas = Get<Canvas>(owner, "canvas");
            var screen = (RectTransform)canvas.transform;
            var face = button.GetComponentInChildren<LovePlusRoundedRectGraphic>();
            var topLeft = screen.InverseTransformPoint(face.rectTransform.TransformPoint(
                new Vector2(face.rectTransform.rect.xMin, face.rectTransform.rect.yMax)));
            Require(Mathf.Abs(screen.rect.yMax - topLeft.y) < .01f &&
                Mathf.Abs(topLeft.x - screen.rect.xMin) < .01f,
                "the skip button face is flush with the top-left canvas edges");
        }

        private static void VerifyGallerySkip(Text visibleLine)
        {
            var screen = Get<UnityScenarioScreenSink>(host, "screenPresentation");
            if (screen.IsFading || screen.OverlayAlpha > 0f || Get<LovePlusStartupSequenceController>(host, "startupSequence").IsLoading) return;
            if (galleryTennisLine)
            {
                if (!visibleLine.text.EndsWith("……）", StringComparison.Ordinal)) return;
                var context = Get<LovePlusEventGalleryPlaybackContext>(host, "eventGalleryContext");
                Require(context.Profile.FamilyName == "北条" && context.Profile.GivenName == "新一" &&
                    Get<Text>(host, "dialogueSpeakerText").text == "北条",
                    "the original speaker marker resolves to the remembered slot's surname");
                Require(visibleLine.GetComponentInParent<LovePlusDialogueTextScroller>().TopPadding == 12f,
                    "the real dialogue frame has the adjusted top padding");
            }
            PressGallerySkip(startedCorrectRoute);
        }

        private static bool GalleryPlaybackActive => Get<bool>(host, "eventGalleryReplay") ||
            Get<LovePlusCapsulePlaybackSession>(host, "capsulePlayback") != null;

        private static bool GalleryOpeningCoverActive => Get<Image>(host, "eventGalleryEntryCover") != null;

        private static void VerifyGalleryOpeningCover(bool opaque)
        {
            var cover = Get<Image>(host, "eventGalleryEntryCover");
            var transition = LovePlusScreenTransition.ForCanvas(Get<Canvas>(host, "canvas"));
            Require(cover != null && transition.Surface == cover && cover.raycastTarget &&
                transition.CurrentColor == LovePlusScreenTransition.TransitionColor.White &&
                (!opaque || transition.IsCovered && transition.Opacity == 1f),
                "gallery confirmation owns the blocking white cover before preparing playback");
        }

        private static string GalleryCapturePrefix => capsuleLegacyControls ? $"capsule-skip-{capsuleCase}" : $"gallery-skip-{caseIndex}";

        private static void PressGallerySkip(bool correctRoute)
        {
            var button = Get<Button>(host, "eventGallerySkipButton");
            if (!button.IsActive()) return; // Wait for the message window's LateUpdate.
            Require(correctRoute && button.IsInteractable(), "the gallery skip button is clickable");
            VerifyGalleryChrome(host);
            LovePlusScenarioCapture.Capture(host, output, GalleryCapturePrefix + "-before", 608, 1344);
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)button.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Require(hits.Count > 0 && hits[0].gameObject == button.gameObject,
                "the replay button receives touch at its visible position: " + string.Join(", ", hits.Select(hit => hit.gameObject.name)));
            var face = button.GetComponentInChildren<LovePlusRoundedRectGraphic>();
            var restPosition = face.rectTransform.anchoredPosition;
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            Require(face.rectTransform.anchoredPosition == restPosition + new Vector2(2f, -2f) && Get<Color>(face, "borderColor").b > .9f,
                "pointer-down applies the blue border and diagonal offset");
            LovePlusScenarioCapture.Capture(host, output, GalleryCapturePrefix + "-pressed", 608, 1344);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            Require(face.rectTransform.anchoredPosition == restPosition, "pointer-up restores the face without moving the hit target");
            var queueDuringFade = verifyGalleryControls && caseIndex == 0;
            var screen = Get<UnityScenarioScreenSink>(host, "screenPresentation");
            if (queueDuringFade) screen.Fade(false, 12, 250);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            var transition = LovePlusScreenTransition.ForCanvas(Get<Canvas>(host, "canvas"));
            Require(GalleryPlaybackActive && !transition.IsCovered &&
                (queueDuringFade
                    ? screen.IsFading && !transition.IsRunning && Get<bool>(host, "eventGallerySkipInProgress")
                    : transition.IsRunning),
                "press starts or queues the black cover before retiring the replay");
            button.onClick.Invoke();
            stage = GallerySkipStage;
        }

        private static void ObserveGallerySkip(LovePlusEventGalleryUi ui)
        {
            var transition = LovePlusScreenTransition.ForCanvas(Get<Canvas>(host, "canvas"));
            if (transition.Opacity == 1f && GalleryPlaybackActive && !gallerySkipCovered)
            {
                gallerySkipCovered = true;
                Require(transition.CurrentColor == LovePlusScreenTransition.TransitionColor.Black, "the cover is black");
                LovePlusScenarioCapture.Capture(host, output, GalleryCapturePrefix + "-cover", 608, 1344);
            }
            if (transition.Phase == LovePlusScreenTransition.TransitionPhase.Revealing &&
                transition.Opacity > 0f && transition.Opacity < .85f && !gallerySkipBackdropRevealed)
            {
                Require(!ui.IsVisible && !GalleryPlaybackActive, "the backdrop fades in before the list");
                gallerySkipBackdropRevealed = true;
                LovePlusScenarioCapture.Capture(host, output, GalleryCapturePrefix + "-backdrop", 608, 1344);
            }
            if (transition.IsRunning) return;
            if (Get<bool>(host, "eventGallerySkipInProgress")) return;
            if (ui.EntryListTransitionActive)
            {
                ObserveGalleryListSlide(ui, GalleryCapturePrefix + "-slide");
                return;
            }
            Require(gallerySkipCovered && gallerySkipBackdropRevealed && gallerySkipListSliding &&
                ui.IsVisible && Get<CanvasGroup>(ui, "entryListInput").interactable &&
                !Get<Button>(host, "eventGallerySkipButton").gameObject.activeSelf && !completed,
                "skip covers the scene, reveals the backdrop and slides in an interactive list");
            LovePlusScenarioCapture.Capture(host, output, GalleryCapturePrefix + "-return", 608, 1344);
            Debug.Log($"LOVEPLUS_GALLERY_SKIP_OK: id={(capsuleLegacyControls ? capsuleEntry.Id : entry.Id)}");
            stage = 2;
        }

        private static void ObserveGalleryListSlide(LovePlusEventGalleryUi ui, string screenshot)
        {
            var panel = Get<RectTransform>(ui, "entryListPanel");
            if (gallerySkipListSliding || panel.anchoredPosition.y <= 0f) return;
            Require(panel.anchoredPosition.x == 0f && !Get<CanvasGroup>(ui, "entryListInput").interactable,
                "the whole list enters vertically with input blocked");
            gallerySkipListSliding = true;
            LovePlusScenarioCapture.Capture(host, output, screenshot, 608, 1344);
        }

        private static void SampleGalleryLoadingFade()
        {
            var background = Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation");
            if (background.Current?.Resource?.background_id != 11078) return;

            var screen = Get<UnityScenarioScreenSink>(host, "screenPresentation");
            var loading = Get<LovePlusStartupSequenceController>(host, "startupSequence");
            if (screen.OverlayAlpha == 1f && screen.FadeColor == Color.black)
            {
                Require(loading.Phase != LovePlusStartupPhase.Loading, "loading art cannot cover the black fade");
                if (loading.IsLoading)
                {
                    if (!coveredStreetBackgroundWait && background.IsLoading)
                    {
                        coveredStreetBackgroundWait = true;
                        LovePlusScenarioCapture.Capture(host, output, $"lp04-{caseIndex + 8}-black", 608, 1344);
                    }
                    coveredStreetAppearanceWait |=
                        Get<LovePlusExternalModelCommandSession>(host, "scenarioFashionSession").IsAppearanceLoading;
                }
            }
            if (coveredStreetBackgroundWait && !streetRevealed && !screen.IsFading && screen.OverlayAlpha == 0f)
            {
                streetRevealed = true;
                LovePlusScenarioCapture.Capture(host, output, $"lp04-{caseIndex + 8}-street", 608, 1344);
                Debug.Log($"LOVEPLUS_LP04_GALLERY_OK: id={entry.Id}, backgroundWait={coveredStreetBackgroundWait}, appearanceWait={coveredStreetAppearanceWait}");
            }
        }

        private static void BeginCase()
        {
            if (verifyNeneSkirt || verifySeasonalEncounter || inspectNeneCelebration)
            {
                Get<Camera>(host, "worldCamera").aspect = 608f / 1344f;
            }
            var session = Get<LovePlusPersistentSession>(host, "persistentSession");
            var catalog = LovePlusEventGalleryCatalog.LoadResource();
            celebrationSamples = 0;
            nextCelebrationSample = 0;
            celebrationExpectedMotion = null;
            celebrationMotionCaptureCount = 0;
            celebrationUniformLine = celebrationMealLine = false;
            if (inspectNeneCelebration)
                Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation").SetUseHighDefinitionAssets(true);
            entry = catalog.RequireEntry(inspectNeneCelebration ? "memory:2:8" :
                verifyGalleryWeather ? "memory:0:17" : verifyGalleryCheek ? "memory:0:7" :
                verifyConfessionPresentation && caseIndex == 3 ? "memory:0:1" :
                verifyMemoryFollowup ? new[] { "memory:2:2", "memory:2:35", "memory:2:65", "memory:2:10" }[caseIndex] :
                verifySeasonalEncounter ? $"memory:2:{new[] { 0, 1, 3, 2 }[caseIndex]}" :
                verifyGalleryControls ? new[] { "memory:0:0", "memory:0:7", "memory:0:4" }[caseIndex] :
                verifyGalleryLoadingFade ? new[] { "memory:0:7", "memory:0:8", "memory:0:10" }[caseIndex] :
                verifyNameVoices ? new[] { "memory:0:31", "minidrama:1:10", "minidrama:2:19" }[caseIndex] : verifyFirstDateBackground ? $"memory:{caseIndex}:76" :
                verifyNeneSkirt ? "memory:2:4" : new[] { "memory:0:2", "minidrama:1:0", "memory:0:31" }[caseIndex]);
            session.ScenarioState.WriteBitFlag(entry.UnlockHistoryId, 1);
            var saved = session.Save();
            if (verifyGalleryControls && caseIndex == 0)
            {
                saved.story_mode.profile.family_name = "北条";
                saved.story_mode.profile.given_name = "新一";
                new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save("save02", saved);
                saved = LovePlusSaveCodec.Capture(session.Progression, session.ScenarioState, session.Revision, storyMode: session.StoryMode);
            }
            beforeScenario = JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot());
            beforeProgression = JsonConvert.SerializeObject(saved.progression);
            beforeStory = JsonConvert.SerializeObject(saved.story_mode);
            beforeRevision = session.Revision;
            startedCorrectRoute = completed = false;
            galleryTennisLine = gallerySkipCovered = gallerySkipBackdropRevealed = gallerySkipListSliding = galleryChoiceHidden = false;
            galleryChoiceDeadline = 0;
            coveredStreetBackgroundWait = coveredStreetAppearanceWait = streetRevealed = false;
            dialogueCount = 0;
            firstPetalVertices = null;
            firstPetalFrameTime = 0;
            memoryFollowupSamples = 0;
            memoryFirstCreditImage = memoryNextCreditImage = 0;
            periodLookCalls = 0;
            lastDialogueGeneration = Get<int>(host, "scenarioDialoguePresentationGeneration");
            observedRuntime = null;
            Call("DispatchTitleSelection", new LovePlusTitleDispatch(2, 0x16, false));
            var ui = Get<LovePlusEventGalleryUi>(host, "eventGalleryUi");
            Require(ui != null, "Title dispatch creates its Gallery host");
            stage = GalleryOpenStage;
        }

        private static void ContinueCategoryRoute(LovePlusEventGalleryUi ui, string category,
            LovePlusEventGalleryUi.Page girls, int girl)
        {
            if (TitleNavigationMoving || ui.CategoryTransitionActive) return;
            if (ui.CurrentPage == LovePlusEventGalleryUi.Page.Home) { Click(ui, "事件画廊"); return; }
            if (ui.CurrentPage == LovePlusEventGalleryUi.Page.Events)
            {
                Require(!ui.GetComponentsInChildren<Button>().Any(button => button.transform.parent.name == "梦境之后的画廊" ||
                    button.name == "梦境之后的画廊"), "the retired category has no visible button");
                Click(ui, category);
                return;
            }
            Require(ui.CurrentPage == girls, "actual category motion opens the requested heroine page");
            Click(ui, "Gallery Girl " + girl);
            Require(ui.CurrentPage == girls, "click waits for the heroine exit");
            stage = GirlExitStage;
        }

        private static void BeginReplay(LovePlusEventGalleryUi ui)
        {
            var displayedEntries = ui.DisplayedEntries.ToArray();
            var rowIndex = Array.FindIndex(displayedEntries, candidate => candidate.Id == entry.Id);
            Click(ui, "Gallery Entry " + rowIndex);
            Require(ui.SelectedEntry.Id == entry.Id, "the newly unlocked native catalog entry is selected");
            previousRoomStyle = Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation").RoomStyle;
            BeginNameVoiceProbe(verifyNameVoices);
            Click(ui, "Gallery OK");
            Require(ui.IsVisible && !Get<bool>(host, "eventGalleryReplay"),
                "the list stays visible until the white cover can hide playback preparation");
            VerifyGalleryOpeningCover(opaque: false);
            stage = ListConfirmStage;
        }

        private static void VerifyReplayStarted(LovePlusEventGalleryUi ui)
        {
            Require(Get<bool>(host, "eventGalleryReplay") && !ui.IsVisible, "OK starts gallery replay and hides menus");
            var replayState = Get<ScenarioGameState>(host, "activeScenarioState");
            var expectedLover = entry.ReplayFriendMode ? uint.MaxValue : (uint)entry.Girl;
            Require(replayState.ReadNativeValue(0x4749524cu, uint.MaxValue) == expectedLover,
                "gallery replay uses the native friend/lover context");
            if (entry.ReplayPersonality >= 0)
            {
                var personalityKey = unchecked(0xA5000000u + 91u * 65537u + (uint)entry.Girl);
                Require(replayState.ReadNativeValue(personalityKey, uint.MaxValue) == (uint)entry.ReplayPersonality,
                    "gallery replay sets native command 91 personality from the original token table");
            }
            deadline = EditorApplication.timeSinceStartup + 600;
            nextAdvance = 0;
        }

        private static void CheckSaveUnchanged()
        {
            var session = Get<LovePlusPersistentSession>(host, "persistentSession");
            Require(JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot()) == beforeScenario,
                "replay does not mutate saved flags, globals, appearance, RNG or weather");
            // Progression snapshots deliberately reject a live event. Check them after cleanup.
            if (session.Progression.IsAtEventBoundary)
            {
                var saved = LovePlusSaveCodec.Capture(session.Progression, session.ScenarioState, session.Revision, storyMode: session.StoryMode);
                Require(JsonConvert.SerializeObject(saved.progression) == beforeProgression &&
                    JsonConvert.SerializeObject(saved.story_mode) == beforeStory,
                    "replay does not change calendar, relationships, completed events or story mode");
            }
            Require(session.Revision == beforeRevision, "replay cannot write a save-slot revision");
        }

        private static void ObserveLog(string message, string trace, LogType type)
        {
            if (inspectNeneCelebration && message.StartsWith("LOVEPLUS_ORIGINAL_DIALOGUE:", StringComparison.Ordinal))
            {
                if (message.Contains("record=lp2:script:a001:object:0003:record:004,")) celebrationUniformLine = true;
                if (message.Contains("record=lp2:script:a001:object:0004:record:008,")) celebrationMealLine = true;
                if (message.Contains("record=lp2:script:a001:object:0003:record:001,"))
                    celebrationExpectedMotion = (72, "m_00062_00");
                else if (message.Contains("record=lp2:script:a001:object:0003:record:007,"))
                    celebrationExpectedMotion = (71, "m_01022_30");
                else if (message.Contains("record=lp2:script:a001:object:0003:record:011,"))
                    celebrationExpectedMotion = (2, "m_01072_00");
                if (celebrationExpectedMotion.HasValue)
                    celebrationMotionDeadline = EditorApplication.timeSinceStartup + 6;
            }
            if (verifyGalleryControls && caseIndex == 0 &&
                message.StartsWith("LOVEPLUS_ORIGINAL_DIALOGUE:", StringComparison.Ordinal) &&
                message.Contains("record=lp2:script:t000:object:0000:record:003,", StringComparison.Ordinal))
                galleryTennisLine = true;
            if (verifyGalleryCheek && message.StartsWith("LOVEPLUS_ORIGINAL_DIALOGUE:", StringComparison.Ordinal) &&
                message.Contains("record=lp2:script:t142:object:0205:record:032,"))
                cheekDeadline = EditorApplication.timeSinceStartup + 1.4;
            if (verifyGalleryWeather && message.StartsWith("LOVEPLUS_ORIGINAL_DIALOGUE:", StringComparison.Ordinal) &&
                message.Contains("record=lp2:script:t001:object:0010:record:001,"))
                weatherDeadline = EditorApplication.timeSinceStartup + 1.4;
            if (message.StartsWith("LOVEPLUS_DEMO_SCRIPT_BANK_START:", StringComparison.Ordinal) && entry != null)
                startedCorrectRoute = message.Contains("entry=script/" + entry.ScriptOwner + ", object=" + entry.ObjectIndex +
                    ", entrySelector=" + entry.EntrySelector + ",");
            if (!injectingExpectedFault && (message.StartsWith("LOVEPLUS_EVENT_GALLERY_PLAY_FAILED:", StringComparison.Ordinal) ||
                message.StartsWith("LOVEPLUS_ORIGINAL_SCENARIO_FAULT:", StringComparison.Ordinal) ||
                message.StartsWith("LOVEPLUS_EVENT_GALLERY_REPLAY_FAILED:", StringComparison.Ordinal)))
                failure = message + "\n" + trace;
        }

        private static void Click(LovePlusEventGalleryUi ui, string name)
        {
            var owner = ui.GetComponentsInChildren<Transform>().Single(node => node.name == name);
            var button = owner.GetComponentInChildren<Button>();
            Require(button != null && button.IsInteractable(), "gallery button is clickable: " + name);
            button.onClick.Invoke();
        }

        private static bool TitleNavigationMoving => Get<bool>(host, "titleSettingsTransitionBusy");

        private static void Call(string method, params object[] arguments) =>
            typeof(LovePlusDemoBootstrap).GetMethod(method, Private).Invoke(host, arguments);
        private static T Get<T>(object value, string name) => (T)value.GetType().GetField(name, Private).GetValue(value);
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Event gallery replay smoke failed: " + message);
        }
        private static void Finish()
        {
            if (stopping) return;
            stopping = true;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
    }
}
