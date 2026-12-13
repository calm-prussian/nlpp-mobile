using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using LovePlus.Scenario;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    // Real saved Friend progress, scripts and presentation, with isolated player input/storage.
    public static class LovePlusFriendBackgroundSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static LovePlusDemoBootstrap host;
        private static ScenarioRuntime observed;
        private static string source, sourceHash, output, oldRoot, failure;
        private static bool stopping, oldOptionsEnabled, preludeComplete;
        private static EnterPlayModeOptions oldOptions;
        private static int stage, frame, snapshots;
        private static bool verifyScheduleTransitions;
        private static bool verifyOrdinaryScheduleOnly;
        private static int startDay, whiteCovers, summaryCovers, summaries;
        private static bool sawAction, sawSummaryCover, sawScriptedAction;
        private static long beforeSave;
        private static byte[] beforeSchedule;
        private static bool capturedSaveProgress;
        private static Image lastScheduleCover;
        private static double deadline, nextInput;
        private static readonly List<object> Results = new();
        private static readonly HashSet<string> Seen = new();
        private static LovePlusPersistentSession Persistent => Get<LovePlusPersistentSession>(host, "persistentSession");

        public static void RunRegressionsFromCommandLine()
        {
            RunBoundaryFromCommandLine();
            LovePlus.Scenario.Editor.ScenarioRuntimeSmokeTest.RunFadeFromCommandLine();
            LovePlusBackgroundMotionCommandSmokeTest.Run();
            Debug.Log("LOVEPLUS_BACKGROUND_REGRESSIONS_OK");
        }

        public static void RunBoundaryFromCommandLine()
        {
            foreach (var primed in new[] { false, true })
            foreach (var mode in new uint[] { 0, 1, 8, 9, 10, 12, 4, 6 })
            {
                var root = new GameObject("Script background boundary regression"); root.SetActive(false);
                try
                {
                    var fixture = root.AddComponent<LovePlusDemoBootstrap>();
                    var background = root.AddComponent<LovePlusBackgroundPresentationController>();
                    var camera = new GameObject("Boundary camera", typeof(Camera)); camera.transform.SetParent(root.transform);
                    var database = LovePlusBackgroundDocument.FromJson(File.ReadAllText("resource/animations/runtime/unity_backgrounds_v1.json"));
                    background.Initialize(camera.GetComponent<Camera>(), database);
                    typeof(LovePlusDemoBootstrap).GetField("backgroundPresentation", Private).SetValue(fixture, background);
                    background.SetBackground(11105, 0);
                    if (primed) { background.FadeBackground(true, 0, 1); background.AdvanceBackgroundFade(.01f); }
                    background.FadeBackground(true, mode, 1); background.AdvanceBackgroundFade(.01f);
                    background.SetBackground(11104, 0);
                    Need(background.BackgroundFadeAmount == (!primed && (mode == 4 || mode == 6) ? 0 : 1), "background changes within a script preserve its fade");
                    typeof(LovePlusDemoBootstrap).GetMethod("ResetPortableScreenBoundary", Private).Invoke(fixture, new object[] { "regression" });
                    background.AdvanceBackgroundFade(.002f);
                    // Original 3ef3c0 keeps channels outside the selected target untouched.
                    var expected0 = primed && mode != 0 && mode != 1 && mode != 10 && mode != 12 ? 1 : 0;
                    var expected1 = primed && mode != 0 && mode != 1 && mode != 8 && mode != 9 ? 1 : 0;
                    Need(background.BackgroundFadeChannel0Amount == expected0 && background.BackgroundFadeChannel1Amount == expected1,
                        "original lifecycle restores only selected channels at boundary, mode=" + mode + " primed=" + primed);
                    background.AdvanceBackgroundFade(20);
                    Need(!background.IsBackgroundFading, "retired fade must not resume later");
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            Debug.Log("LOVEPLUS_BACKGROUND_BOUNDARY_OK cases=16");
        }

        // Graphics required. Self exits; no -quit. Never opens or writes the QA save root.
        public static void RunFromCommandLine() => Start(false);

        public static void RunScheduleTransitionsFromCommandLine() => Start(true);

        public static void RunOrdinaryScheduleTransitionsFromCommandLine() => Start(true, ordinaryOnly: true);

        private static void Start(bool verifyTransitions, bool ordinaryOnly = false)
        {
            verifyScheduleTransitions = verifyTransitions;
            verifyOrdinaryScheduleOnly = ordinaryOnly;
            whiteCovers = summaryCovers = summaries = 0;
            sawAction = sawSummaryCover = sawScriptedAction = false;
            capturedSaveProgress = false;
            lastScheduleCover = null;
            source = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_BACKGROUND_SAVE"));
            sourceHash = Hash(source);
            output = Path.GetFullPath("build/friend-background-missing/run-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled; oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            preludeComplete = false; host = null; observed = null; failure = null; stage = frame = snapshots = 0; stopping = false;
            Results.Clear(); Seen.Clear();
            Application.logMessageReceived += Log;
            EditorApplication.playModeStateChanged += PlayState;
            EditorApplication.isPlaying = true;
        }
        private static void PlayState(PlayModeStateChange value)
        {
            if (value == PlayModeStateChange.EnteredPlayMode)
            { deadline = EditorApplication.timeSinceStartup + 900; EditorApplication.update += Tick; }
            if (value != PlayModeStateChange.EnteredEditMode || !stopping) return;
            EditorApplication.playModeStateChanged -= PlayState; Application.logMessageReceived -= Log;
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldRoot);
            EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled; EditorSettings.enterPlayModeOptions = oldOptions;
            if (Hash(source) != sourceHash) failure ??= "Source save changed";
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            { passed = failure == null, failure, sourceHash, snapshots, whiteCovers, summaryCovers, summaries, results = Results }, Formatting.Indented));
            Debug.Log("LOVEPLUS_FRIEND_BACKGROUND_" + (failure == null ? "OK" : "FAILED") + ": " + output);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }
        private static void Tick()
        {
            try
            {
                if (failure != null) { Finish(); return; }
                if (frame == Time.frameCount) return; frame = Time.frameCount;
                Need(EditorApplication.timeSinceStartup < deadline, "timeout stage=" + stage);
                if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || !Get<bool>(host, "demoInitialized")) return;
                if (stage == 0)
                {
                    if (Get<LovePlusStartupSequenceController>(host, "startupSequence").IsLoading) return;
                    Get<LovePlusJsonSaveStore>(host, "saveStore").Save(Persistent.SlotName,
                        LovePlusSaveCodec.Deserialize(File.ReadAllText(source)));
                    Need(Persistent.TryLoad(), "save restores");
                    if (verifyScheduleTransitions)
                    {
                        var profile = Persistent.StoryMode.Profile;
                        if (!LovePlusLoverPlayerNameSession.TryReadPronunciation(Persistent.ScenarioState, 0, out _))
                        {
                            Need(profile.FamilyNameReadingCode >= 0 && profile.GivenNameReadingCode >= 0,
                                "transition fixture must supply known name readings");
                            LovePlusLoverPlayerNameSession.InitializeNewPlayer(Persistent.ScenarioState, profile);
                        }
                        Call("StartOrContinueStory", true, false);
                        if (verifyOrdinaryScheduleOnly)
                        {
                            var ordinary = new LovePlusStoryModeSession(Persistent.Progression, Persistent.ScenarioState,
                                Persistent.StoryMode, Get<LovePlusScheduleContent>(host, "storyModeContent"), originalEvents: null);
                            typeof(LovePlusDemoBootstrap).GetField("storyModeSession", Private).SetValue(host, ordinary);
                        }
                        startDay = Persistent.Progression.Calendar.Day;
                        Need(Persistent.StoryMode.Phase == LovePlusStoryModePhase.Planning, "fixture begins before schedule confirmation");
                        stage = 20;
                        return;
                    }
                    Call("StartOrContinueStory", true, false);
                    if (Persistent.Progression.Calendar.Day == 62)
                    {
                        // Replay the actual prior event from its saved descriptor, retaining only
                        // transient presentation. Reload disk before the next natural day.
                        Call("EnsureScriptBankCatalogLoaded");
                        var token = Persistent.StoryMode.CurrentDaySchedule.Slots[2].CommittedCandidate.EventState.Token;
                        var loaded = LovePlusScenarioPlayerLoader.LoadRoute(Get<LovePlusContentScanResult>(host, "scriptBankScan"),
                            Get<LovePlusScenarioPlayerCatalogDocument>(host, "scriptBankCatalog"), token);
                        var scene = new LovePlusDemoSceneDefinition("background-prior-event", "Prior event presentation", loaded.Entry.sceneId,
                            loaded.ScenarioObject.index, "k001.scenario.json.gz", "Prior event", "Prior event", true,
                            startsWithCharacter: false, includedInStoryRoute: false, visibleInSceneSelect: false, openingCharacter: 1);
                        var mode = Enum.Parse(typeof(LovePlusDemoBootstrap).GetNestedType("DemoPlayMode", BindingFlags.NonPublic), "SceneReplay");
                        Call("StartScene", scene, mode, 0, null, loaded);
                        stage = 10;
                    }
                    else stage = 1; nextInput = EditorApplication.timeSinceStartup + 1; return;
                }
                if (stage == 20)
                {
                    var dialog = Get<LovePlusMyroomSaveDialog>(host, "roomSaveDialog");
                    beforeSave = Persistent.Revision;
                    dialog.Show();
                    Get<Button>(dialog, "yesButton").onClick.Invoke();
                    Get<Button>(dialog, "noButton").onClick.Invoke();
                    Need(dialog.Stage == LovePlusMyroomSaveDialogStage.Saving && Persistent.Revision == beforeSave,
                        "confirmed save must show progress before writing");
                    stage = 21;
                    return;
                }
                if (stage == 21)
                {
                    var dialog = Get<LovePlusMyroomSaveDialog>(host, "roomSaveDialog");
                    if (dialog.IsVisible)
                    {
                        if (!capturedSaveProgress && Persistent.Revision == beforeSave)
                        {
                            LovePlusScenarioCapture.Capture(host, output, "save-progress", 540, 960);
                            capturedSaveProgress = true;
                        }
                        return;
                    }
                    Need(capturedSaveProgress, "a progress frame was available before writing");
                    Need(Persistent.Revision == beforeSave + 1, "confirmed save writes once and restores the room");
                    beforeSchedule = File.ReadAllBytes(Path.Combine(output, "saves", Persistent.SlotName + ".json"));
                    stage = 1;
                }
                if (verifyScheduleTransitions && ObserveScheduleTransition()) return;
                var driver = Get<ScenarioRuntimeDriver>(host, "scenarioDriver");
                var runtime = driver?.Runtime;
                if (runtime != null && !ReferenceEquals(observed, runtime))
                {
                    observed = runtime;
                    runtime.ExecutionCompleted += (_, __) => { if (stage == 10) preludeComplete = true; };
                    runtime.NativeCommandExecuted += (c, r) =>
                    {
                        if (c.Operation.function_id is 55 or 66 or 67 or 64 or 65)
                            Debug.Log("LOVEPLUS_BACKGROUND_PROBE_NATIVE: " + c.Operation.function_id + " " + string.Join(",", c.Arguments));
                    };
                }
                if (EditorApplication.timeSinceStartup < nextInput) return;
                if (stage == 10 && preludeComplete)
                {
                    var previousBackground = Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation");
                    Debug.Log("LOVEPLUS_BACKGROUND_PRIOR_END: amount=" + previousBackground.BackgroundFadeAmount);
                    Need(Persistent.TryLoad(), "prelude cannot commit gameplay writes");
                    Call("StartOrContinueStory", true, false); stage = 1;
                }
                var story = Persistent.StoryMode;
                if (stage == 1 && story.Phase == LovePlusStoryModePhase.DayComplete)
                {
                    if (verifyScheduleTransitions)
                    {
                        Need(Persistent.Progression.Calendar.Day == startDay &&
                            whiteCovers >= (verifyOrdinaryScheduleOnly ? 9 : 3) && summaryCovers == summaries &&
                            summaries >= (verifyOrdinaryScheduleOnly ? 4 : 1) && !sawAction && !sawSummaryCover,
                            "one day reaches the room after action and SD transitions");
                        if (verifyOrdinaryScheduleOnly)
                            Need(File.Exists(Path.Combine(output, "schedule-action.png")), "ordinary action preview was rendered");
                        Call("OnApplicationPause", true);
                        Call("OnApplicationPause", false);
                        var disk = Path.Combine(output, "saves", Persistent.SlotName + ".json");
                        Need(Persistent.Revision == beforeSave + 1 && File.ReadAllBytes(disk).SequenceEqual(beforeSchedule),
                            "Friend schedule or pause wrote before manual save");
                        Call("SaveFromUi");
                        var saved = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(disk)));
                        Need(Persistent.Revision == beforeSave + 2 && saved.StoryMode.Phase == LovePlusStoryModePhase.DayComplete,
                            "Friend manual save did not persist the completed schedule");
                        Debug.Log("LOVEPLUS_FRIEND_PLAN_MANUAL_SAVE_OK");
                        Finish();
                        return;
                    }
                    if (Persistent.Progression.Calendar.Day >= 65) { Finish(); return; }
                    Call("SleepAndStartNextDay"); nextInput = EditorApplication.timeSinceStartup + 1; return;
                }
                if (stage == 1 && story.Phase == LovePlusStoryModePhase.Planning)
                {
                    var session = Get<LovePlusStoryModeSession>(host, "storyModeSession");
                    var categories = new uint[] { 7, 13, 13, 3 };
                    for (var slot = 0; slot < 4; slot++)
                    {
                        var candidates = story.CurrentDaySchedule.Slots[slot].Candidates;
                        var preferred = slot == 1 ? 8u : categories[slot];
                        var permitted = Enumerable.Range(0, candidates.Count).Where(i => !verifyOrdinaryScheduleOnly ||
                            candidates[i].Source == LovePlusScheduleCandidateSource.Normal && !candidates[i].EventState.IsEvent).ToArray();
                        var index = permitted.Where(i => candidates[i].Action.Category == preferred)
                            .DefaultIfEmpty(permitted[0]).First();
                        session.CommitCandidate(slot, index);
                    }
                    Call("ConfirmStorySchedule");
                    if (verifyScheduleTransitions)
                        Need(story.Phase == LovePlusStoryModePhase.Planning, "schedule dispatch must wait for the white cover");
                    nextInput = EditorApplication.timeSinceStartup + 1;
                    return;
                }
                if (stage == 1 && story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                {
                    if (story.LastNormalResult.NeedsSettlement || verifyScheduleTransitions) return;
                    Call("ContinueAfterNormalActionResult"); nextInput = EditorApplication.timeSinceStartup + .2; return;
                }
                if (runtime?.Status != ScenarioRuntimeStatus.Suspended) return;
                if (runtime.PendingTicket.Kind is not (ScenarioTicketKind.Dialogue or ScenarioTicketKind.Choice)) return;
                if (verifyScheduleTransitions && story.LastNormalResult?.NeedsSettlement == true)
                    sawScriptedAction = true;
                var bg = Get<LovePlusBackgroundPresentationController>(host, "backgroundPresentation");
                var key = Persistent.Progression.Calendar.Day + ":" + runtime.CurrentScenarioObject.index + ":" + bg.CurrentScriptBackground;
                if (bg.Current?.Resource.status == "static_jpeg" && Seen.Add(key)) Audit(bg, runtime);
                if (runtime.PendingTicket.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
                else
                {
                    var buttons = Get<RectTransform>(host, "dialogueOptionsRoot").GetComponentsInChildren<Button>(true);
                    var choice = buttons.FirstOrDefault(b => b.name.StartsWith("Scenario Choice ", StringComparison.Ordinal) &&
                        b.IsActive() && b.IsInteractable());
                    if (choice == null) return;
                    choice.onClick.Invoke();
                }
                nextInput = EditorApplication.timeSinceStartup + .1;
            }
            catch (Exception error) { failure = error.ToString(); Finish(); }
        }

        private static bool ObserveScheduleTransition()
        {
            var canvas = Get<Canvas>(host, "canvas");
            var transition = LovePlusScreenTransition.ForCanvas(canvas);
            var root = Get<GameObject>(host, "normalResultRoot");
            var summary = Get<LovePlusNormalActionResultPresenter>(host, "normalResultPresenter");
            if (transition.Surface != null && transition.Opacity == 1f &&
                !ReferenceEquals(transition.Surface, lastScheduleCover))
            {
                lastScheduleCover = transition.Surface;
                Need(transition.CurrentColor == LovePlusScreenTransition.TransitionColor.White,
                    "Friend action and SD transitions must both use white");
                whiteCovers++;
                if (sawScriptedAction || sawAction && root.activeInHierarchy)
                {
                    sawSummaryCover = true;
                    summaryCovers++;
                    if (summaryCovers == 1)
                        LovePlusScenarioCapture.Capture(host, output, "schedule-cover-summary-white", 540, 960);
                }
                if (whiteCovers == 1)
                    LovePlusScenarioCapture.Capture(host, output, "schedule-cover-entry-white", 540, 960);
            }
            if (!transition.IsRunning && root.activeInHierarchy &&
                !sawSummaryCover && !summary.IsReadyToReveal)
            {
                Need(root.transform.Find("Animated Action Icon") == null &&
                    root.transform.Find("Result Title") == null && root.transform.Find("Result Stage") == null,
                    "action preview must contain no schedule icon or labels");
                if (!sawAction && summaries == 0)
                    LovePlusScenarioCapture.Capture(host, output, "schedule-action", 540, 960);
                sawAction = true;
                Need(Persistent.StoryMode.LastNormalResult.NeedsSettlement,
                    "action preview must precede settlement");
            }
            if (sawSummaryCover && transition.Phase == LovePlusScreenTransition.TransitionPhase.Covered)
                Need(!summary.IsReadyToReveal || summary.CurrentNativeFrame == 0,
                    "opaque resource wait cannot consume the SD animation");
            if (sawSummaryCover && !transition.IsRunning && summary.IsReadyToReveal)
            {
                Need(!Persistent.StoryMode.LastNormalResult.NeedsSettlement, "summary reveals the committed result");
                if (summaries == 0)
                {
                    Get<Camera>(summary, "sdCamera").Render();
                    LovePlusScenarioCapture.Capture(host, output, "schedule-summary", 540, 960, reflow: () =>
                        typeof(LovePlusNormalActionResultPresenter).GetMethod("LayoutSdStage", Private).Invoke(summary, null));
                }
                summaries++;
                sawAction = sawSummaryCover = sawScriptedAction = false;
            }
            return Get<bool>(host, "friendScheduleTransitionActive");
        }
        private static void Audit(LovePlusBackgroundPresentationController bg, ScenarioRuntime runtime)
        {
            var renderer = Get<SpriteRenderer>(bg, "spriteRenderer");
            var material = renderer.sharedMaterial;
            var camera = Get<Camera>(host, "worldCamera");
            var row = new { day = Persistent.Progression.Calendar.Day + 1, script = runtime.CurrentScenarioObject.index,
                background = bg.CurrentScriptBackground, bg.BackgroundVisible, bg.BackgroundFadeAmount,
                renderer.enabled, active = renderer.gameObject.activeInHierarchy, sprite = renderer.sprite?.name,
                texture = renderer.sprite?.texture?.name, material = material?.name, color = material?.GetColor("_Color").ToString(),
                fade = material?.GetFloat("_FadeAmount"), camera.farClipPlane, camera.cullingMask,
                position = renderer.transform.position.ToString(), scale = renderer.transform.lossyScale.ToString(),
                frustum = GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera), renderer.bounds) };
            Results.Add(row); snapshots++;
            Debug.Log("LOVEPLUS_BACKGROUND_PROBE: " + JsonConvert.SerializeObject(row));
            LovePlusScenarioCapture.Capture(host, output, "background-" + snapshots, 540, 960);
            File.WriteAllText(Path.Combine(output, "audit.json"), JsonConvert.SerializeObject(Results, Formatting.Indented));
            if (stage == 1) Need(bg.BackgroundFadeAmount == 0 && renderer.enabled && renderer.sprite != null && row.frustum, "ordinary dialogue must not inherit the previous script background fade");
        }
        private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private).GetValue(owner);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, args);
        private static string Hash(string path) { using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant(); }
        private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException("Friend background: " + message); }
        private static void Log(string message, string stack, LogType type)
        {
            if (type is LogType.Exception or LogType.Assert || verifyScheduleTransitions &&
                (message.StartsWith("LOVEPLUS_ORIGINAL_SCENARIO_FAULT:", StringComparison.Ordinal) ||
                 message.StartsWith("LOVEPLUS_STORY_RESULT_PREPARATION_FAILED:", StringComparison.Ordinal)))
                failure ??= message + "\n" + stack;
        }
        private static void Finish()
        { if (stopping) return; stopping = true; EditorApplication.update -= Tick; EditorApplication.isPlaying = false; }
    }
}
