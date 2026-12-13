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
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Real captured saves through Bootstrap, Driver END, disk and visible title.</summary>
    public static class LovePlusFriendGraduationHostSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly string[] Cases = { "night", "pending-restart", "error-save", "save-retry", "ordinary-event" };
        private static readonly List<object> Results = new List<object>();
        private static LovePlusDemoBootstrap host;
        private static ScenarioRuntime observed;
        private static string output, evidence, oldRoot, failure;
        private static bool oldStartup, oldOptionsEnabled, stopping, restarted, farewellCaptured, saveBlocked, saveRetried;
        private static EnterPlayModeOptions oldOptions;
        private static int stage, caseIndex, lastFrame, lines, endingRequests, completed;
        private static double deadline, nextInput, titleSince, farewellSince;

        // Run with graphics and without -quit. Only test input is automated.
        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Graduation host verification requires graphics.");
            evidence = Environment.GetEnvironmentVariable("LOVEPLUS_GRADUATION_EVIDENCE") ??
                Path.GetFullPath("build/friend-graduation-investigation/evidence");
            output = Path.GetFullPath("build/friend-graduation-investigation/host-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            oldStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            host = null; observed = null; failure = null; stage = caseIndex = lastFrame = 0; stopping = false;
            Results.Clear();
            Application.logMessageReceived += OnLog;
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            { deadline = EditorApplication.timeSinceStartup + 300; EditorApplication.update += Tick; }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                Application.logMessageReceived -= OnLog;
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = oldStartup;
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(
                    new { passed = failure == null, failure, cases = Results,
                        scope = "Captured saves; real sleep, scene registry, original scripts, Driver completion, persistence and rendered title. No injected ending flags." }, Formatting.Indented));
                if (failure == null) Debug.Log("LOVEPLUS_FRIEND_GRADUATION_HOST_OK: " + output);
                else Debug.LogError("LOVEPLUS_FRIEND_GRADUATION_HOST_FAILED: " + failure);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                if (failure != null) { Finish(); return; }
                if (Time.frameCount == lastFrame) return;
                lastFrame = Time.frameCount;
                Need(EditorApplication.timeSinceStartup < deadline, "timeout: " + Cases[caseIndex] + " stage=" + stage);
                if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || !Get<bool>(host, "demoInitialized")) return;
                var persistent = Get<LovePlusPersistentSession>(host, "persistentSession");
                if (stage == 0) { BeginCase(persistent); return; }
                var driver = Get<ScenarioRuntimeDriver>(host, "scenarioDriver");
                var runtime = driver?.Runtime;
                if (runtime != null && !ReferenceEquals(runtime, observed)) Observe(runtime, persistent);
                if (Cases[caseIndex] == "ordinary-event" &&
                    persistent.StoryMode.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                {
                    Need(completed == 1 && endingRequests == 0 && persistent.Progression.FriendMode.IsActive &&
                        persistent.Progression.Calendar.Day == 5,
                        "ordinary script must return to its own Estimate, not title or a new slot");
                    Need(!persistent.HasScheduledEventCheckpoint, "ordinary script checkpoint must commit");
                    if (persistent.StoryMode.LastNormalResult.NeedsSettlement) return;
                    Need(persistent.Progression.Calendar.DayPart == 1,
                        "ordinary Estimate must settle and advance exactly one slot");
                    AddResult(persistent); return;
                }
                if (persistent.StoryMode.Phase == LovePlusStoryModePhase.FriendModeCompleted)
                {
                    Need(completed == 1 && endingRequests == 1 && lines > 0 && farewellCaptured &&
                        persistent.Progression.FriendMode.IsCompleted && !persistent.Progression.LoverMode.IsActive &&
                        persistent.Progression.Calendar.Day == 100 && persistent.StoryMode.CurrentDaySchedule == null &&
                        persistent.StoryMode.PendingFollowupEvent == null && !persistent.HasScheduledEventCheckpoint,
                        "actual completion must retire the ending without creating day101 schedule");
                    if (Cases[caseIndex] == "save-retry" && !saveRetried)
                    {
                        Need(saveBlocked && Get<GameObject>(host, "summaryRoot").activeInHierarchy,
                            "failed save must retain completion and offer retry");
                        RestoreSaveDirectory();
                        saveRetried = true;
                        Call("ContinueAfterSummary");
                        return;
                    }
                    var title = Get<LovePlusTitlePresentationController>(host, "titlePresentation");
                    if (!Get<GameObject>(title, "titleRoot").activeInHierarchy) return;
                    Need(!Get<GameObject>(host, "summaryRoot").activeInHierarchy &&
                        !Get<GameObject>(host, "dialogueRoot").activeInHierarchy, "graduation must reach the real title");
                    if (titleSince == 0) { titleSince = EditorApplication.timeSinceStartup; return; }
                    if (EditorApplication.timeSinceStartup - titleSince < 3) return;
                    LovePlusScenarioCapture.Capture(host, output, Cases[caseIndex] + "-title", 540, 960);
                    Need(persistent.TryLoad() && persistent.Progression.FriendMode.IsCompleted &&
                        persistent.StoryMode.Phase == LovePlusStoryModePhase.FriendModeCompleted &&
                        !persistent.HasScheduledEventCheckpoint, "title handoff must persist the terminal state");
                    AddResult(persistent); return;
                }
                if (runtime?.Status != ScenarioRuntimeStatus.Suspended) return;
                if (runtime.PendingTicket.Kind == ScenarioTicketKind.Dialogue)
                {
                    if (Cases[caseIndex] == "pending-restart" && !restarted)
                    {
                        var root = persistent.StoryMode.PendingFollowupEvent.Token;
                        var rng = persistent.ScenarioState.CaptureRandomState();
                        Call("StopOriginalScenario", true);
                        Need(persistent.TryLoad() && persistent.StoryMode.PendingFollowupEvent.Token == root &&
                            persistent.Progression.FriendMode.IsActive && persistent.Progression.Calendar.Day == 100 &&
                            persistent.ScenarioState.CaptureRandomState().SequenceEqual(rng),
                            "actual pending reload must preserve root/day/RNG and discard partial VM writes");
                        restarted = true; observed = null;
                        Call("StartOrContinueStory", true, false); return;
                    }
                    if (!farewellCaptured && runtime.CurrentScenarioObject.route?.Key == 0x010032012c040000ul &&
                        runtime.PendingTicket.Payload == 13)
                    {
                        if (farewellSince == 0) { farewellSince = EditorApplication.timeSinceStartup; return; }
                        if (EditorApplication.timeSinceStartup - farewellSince < 2) return;
                        LovePlusScenarioCapture.Capture(host, output, Cases[caseIndex] + "-farewell", 540, 960);
                        farewellCaptured = true;
                    }
                    if (EditorApplication.timeSinceStartup < nextInput) return;
                    nextInput = EditorApplication.timeSinceStartup + .06;
                    lines++; Call("OnScenarioAdvance");
                }
                else if (runtime.PendingTicket.Kind == ScenarioTicketKind.Choice)
                {
                    var buttons = Get<Canvas>(host, "canvas").GetComponentsInChildren<Button>(true);
                    var choice = buttons.FirstOrDefault(b => b.name == "Scenario Choice 1" && b.IsActive() && b.IsInteractable());
                    choice?.onClick.Invoke();
                }
            }
            catch (Exception error) { failure = error.ToString(); Finish(); }
        }

        private static void Observe(ScenarioRuntime runtime, LovePlusPersistentSession persistent)
        {
            observed = runtime;
            var owner = persistent.Progression;
            runtime.NativeCommandExecuted += (context, result) =>
            {
                if (context.Operation.function_id != 301) return;
                endingRequests++;
                Need(ReferenceEquals(persistent.Progression, owner) && owner.FriendMode.IsEnding &&
                    !owner.FriendMode.IsCompleted && owner.FriendMode.RawGameOverValue == uint.MaxValue &&
                    result.ReturnValue == (uint)context.Arguments.Count, "301 writes the live request only, with native arity");
                if (Cases[caseIndex] == "save-retry" && !saveBlocked)
                {
                    // Fail only the isolated test save root. The VM/owners are
                    // unchanged; retry must persist completion without replay.
                    var root = Path.Combine(output, "saves");
                    Directory.Move(root, root + "-held");
                    File.WriteAllText(root, "Injected save failure");
                    saveBlocked = true;
                }
            };
            runtime.ExecutionCompleted += (_, __) =>
            {
                completed++;
                if (Cases[caseIndex] != "ordinary-event")
                    Need(ReferenceEquals(persistent.Progression, owner) && owner.FriendMode.IsEnding &&
                        !owner.FriendMode.IsCompleted, "the same live owner must reach END before completion");
            };
        }

        private static void BeginCase(LovePlusPersistentSession persistent)
        {
            Call("StopOriginalScenario", true);
            var input = Cases[caseIndex] == "error-save" ? "day101-error-save/save01.json" :
                Cases[caseIndex] == "ordinary-event" ? "normal-scheduled-save.json" : "day100-night-backup/save01.json";
            Get<LovePlusJsonSaveStore>(host, "saveStore").Save(persistent.SlotName,
                LovePlusSaveCodec.Deserialize(File.ReadAllText(Path.Combine(evidence, input))));
            Need(persistent.TryLoad(), "captured save must load");
            Call("RecreateStoryModeSession");
            observed = null; lines = endingRequests = completed = 0;
            restarted = farewellCaptured = saveBlocked = saveRetried = false;
            titleSince = nextInput = farewellSince = 0;
            deadline = EditorApplication.timeSinceStartup + 300;
            if (Cases[caseIndex] is "night" or "pending-restart" or "save-retry")
            {
                Need(persistent.StoryMode.Phase == LovePlusStoryModePhase.DayComplete &&
                    persistent.Progression.Calendar.Day == 99, "actual hundredth night input");
                Call("OpenScheduleOrSleepFromRoom");
            }
            else Call("StartOrContinueStory", true, false);
            stage = 1;
        }

        private static void AddResult(LovePlusPersistentSession persistent)
        {
            Results.Add(new { name = Cases[caseIndex], lines, endingRequests, completed, restarted, saveBlocked, saveRetried,
                farewellCaptured, phase = persistent.StoryMode.Phase.ToString(), day = persistent.Progression.Calendar.Day });
            if (++caseIndex == Cases.Length) { Finish(); return; }
            stage = 0;
        }

        private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private).GetValue(owner);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, args);
        private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException("Graduation host: " + message); }
        private static void OnLog(string message, string stack, LogType type)
        {
            if (type is LogType.Exception or LogType.Assert) failure ??= message + "\n" + stack;
        }
        private static void Finish()
        {
            if (stopping) return;
            RestoreSaveDirectory();
            stopping = true; EditorApplication.update -= Tick; EditorApplication.isPlaying = false;
        }

        private static void RestoreSaveDirectory()
        {
            var root = Path.Combine(output, "saves");
            if (!Directory.Exists(root + "-held")) return;
            if (File.Exists(root)) File.Delete(root);
            Directory.Move(root + "-held", root);
        }
    }
}
