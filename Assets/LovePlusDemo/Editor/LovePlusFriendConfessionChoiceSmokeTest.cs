using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    // Restore a natural declaration checkpoint and supply player input through the real host/UI.
    public static class LovePlusFriendConfessionChoiceSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static LovePlusDemoBootstrap host;
        private static ScenarioRuntime observed;
        private static Camera inputCamera;
        private static RenderTexture inputTarget;
        private static RenderTexture previousWorldTarget;
        private static Camera previousCanvasCamera;
        private static RenderMode previousCanvasMode;
        private static float previousWorldAspect, previousCanvasPlane;
        private static string source, sourceHash, output, oldRoot, failure;
        private static bool stopping, oldOptionsEnabled, accepted, targetSeen, completed;
        private static EnterPlayModeOptions oldOptions;
        private static int stage, frame, caseIndex;
        private static double deadline, nextInput, targetSince;
        private static bool held, restarted, branchSelected;
        private static uint choiceResult;
        private static Vector2 lastPoint;
        private static int inputSamples;
        private static readonly List<object> Results = new();
        private static readonly List<object> Choices = new();

        public static void RunComponentsFromCommandLine()
        {
            LovePlus.Scenario.Editor.LoverSkinshipHostSmokeTest.RunAll();
            LovePlus.Scenario.Editor.RenewalShortKissSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.ScheduledSkinshipSessionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_CONFESSION_COMPONENTS_OK LoverHost/ShortKiss/ScheduledOwner");
        }

        // Graphics required, no -quit. Never touches the source save or the running QA Editor.
        public static void RunFromCommandLine()
        {
            source = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_CONFESSION_SAVE") ??
                "build/friend-confession-choice/evidence/save01.json");
            sourceHash = Hash(source);
            output = Path.GetFullPath("build/friend-confession-choice/run-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled; oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            host = null; observed = null; failure = null; stage = caseIndex = frame = 0; stopping = false;
            Results.Clear(); Choices.Clear();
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
            if (Hash(source) != sourceHash) failure ??= "Input evidence changed";
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            { passed = failure == null, failure, source, sourceHash, stage, caseIndex, accepted, targetSeen,
                completed, inputSamples, cases = Results, choices = Choices,
                scope = "Natural save restored at event checkpoint; real script and choice raycasts, END, title save, Lover restore. Automated dialogue input; no injected relationship/flags." }, Formatting.Indented));
            Debug.Log("LOVEPLUS_CONFESSION_CHOICE_" + (failure == null ? "OK" : "FAILED") + ": " + output);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        private static LovePlusPersistentSession Persistent => Get<LovePlusPersistentSession>(host, "persistentSession");
        private static void Tick()
        {
            try
            {
                if (failure != null) { Finish(); return; }
                if (frame == Time.frameCount) return; frame = Time.frameCount;
                Need(EditorApplication.timeSinceStartup < deadline, "timeout stage " + stage);
                if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || !Get<bool>(host, "demoInitialized")) return;
                if (stage == 0)
                {
                    if (Get<LovePlusStartupSequenceController>(host, "startupSequence").IsLoading) return;
                    var canvas = Get<Canvas>(host, "canvas");
                    previousCanvasCamera = canvas.worldCamera; previousCanvasMode = canvas.renderMode;
                    previousCanvasPlane = canvas.planeDistance;
                    inputTarget = new RenderTexture(540, 960, 24);
                    inputCamera = new GameObject("Confession Portrait Input Camera", typeof(Camera)).GetComponent<Camera>();
                    inputCamera.enabled = false; inputCamera.targetTexture = inputTarget; inputCamera.cullingMask = 0;
                    var world = Get<Camera>(host, "worldCamera");
                    previousWorldTarget = world.targetTexture; previousWorldAspect = world.aspect;
                    world.targetTexture = inputTarget; world.aspect = 540f / 960;
                    inputCamera.transform.position = new Vector3(0, 0, -10);
                    canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = inputCamera; canvas.planeDistance = 1;
                    BeginCase(); stage = 1; return;
                }
                var driver = Get<ScenarioRuntimeDriver>(host, "scenarioDriver");
                var runtime = driver?.Runtime;
                DriveKiss();
                if (runtime != null && !ReferenceEquals(runtime, observed))
                {
                    observed = runtime;
                    runtime.ExecutionCompleted += (_, __) => completed = true;
                    runtime.ExecutionResumed += (ticket, value) =>
                    { if (ticket.Kind == ScenarioTicketKind.Choice) choiceResult = value; };
                    runtime.NativeCommandExecuted += (context, result) =>
                    {
                        if (context.Operation.function_id is 498 or 499 or 500 or 501 or 502 or 1075 or 301 or 875 or 876 or 1138)
                            Debug.Log("LOVEPLUS_CONFESSION_NATIVE: " + context.Operation.function_id + " " + string.Join(",", context.Arguments) + " => " + result.ReturnValue);
                    };
                }
                if (stage == 2)
                {
                    Need(Persistent.Progression.LoverMode.IsActive && Persistent.Progression.LoverMode.GirlId == 2,
                        "Lover owner preserved after handoff");
                    var title = Get<LovePlusTitlePresentationController>(host, "titlePresentation");
                    if (title.Phase != LovePlusTitlePhase.TouchStart || Get<bool>(host, "titleLoading")) return;
                    File.WriteAllText(Path.Combine(output, "case-" + caseIndex + "-complete-save.json"),
                        File.ReadAllText(Path.Combine(output, "saves", Persistent.SlotName + ".json")));
                    Need(Persistent.TryLoad() && !Persistent.HasScheduledEventCheckpoint && Persistent.Progression.LoverMode.IsActive &&
                        Persistent.Progression.ProfileGirl == 2, "terminal save restores Lover and profile");
                    Call("StartOrContinueStory", true, true); stage = 3; nextInput = EditorApplication.timeSinceStartup + 2; return;
                }
                if (stage == 3)
                {
                    if (EditorApplication.timeSinceStartup < nextInput) return;
                    var firstDate = Persistent.StoryMode.PendingFollowupEvent?.Type == 4 &&
                        Persistent.StoryMode.PendingFollowupEvent?.Token == LovePlusLoverHomeInterruptResolver.FirstDateToken(2) &&
                        runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue;
                    var tutorial = Persistent.StoryMode.PendingFollowupEvent?.Token == 0x10005b000a000000UL &&
                        runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue;
                    var home = Get<GameObject>(host, "loverHomeRoot").activeInHierarchy;
                    if (!home && !firstDate && !tutorial) return;
                    Need(firstDate && ReferenceEquals(runtime.LoverSkinshipHost?.Lover, Persistent.Progression.LoverMode),
                        "restored completed confession enters the post-confession first date ([tka]142:208) before p091 with the actual Lover owner");
                    LovePlusScenarioCapture.Capture(host, output, "case-" + caseIndex + "-lover-entry", 540, 960);
                    Results.Add(new { caseIndex, accepted, targetSeen, completed, firstDate, tutorial, home, lover = Persistent.Progression.LoverMode.GirlId,
                        profileGirl = Persistent.Progression.ProfileGirl, revision = Persistent.Revision });
                    if (++caseIndex == 3) { Finish(); return; }
                    BeginCase(); stage = 1; return;
                }
                if (Persistent.Progression.FriendMode.IsCompleted && Persistent.Progression.LoverMode.IsActive)
                {
                    Need(accepted && targetSeen && completed && !Persistent.HasScheduledEventCheckpoint,
                        "successful END owns the actual transition");
                    stage = 2; return;
                }
                if (runtime?.Status != ScenarioRuntimeStatus.Suspended) return;
                if (EditorApplication.timeSinceStartup < nextInput) return;
                if (runtime.PendingTicket.Kind == ScenarioTicketKind.Dialogue)
                {
                    if (caseIndex > 0 && branchSelected)
                    {
                        Need(choiceResult == (uint)caseIndex + 1, "each calling-name choice retains its one-based result");
                        LovePlusScenarioCapture.Capture(host, output, "case-" + caseIndex + "-continued", 540, 960);
                        Results.Add(new { caseIndex, accepted, targetSeen, choiceResult, restarted,
                            continuedToDialogue = true, completeEndingCoveredByCase0 = true });
                        if (++caseIndex == 3) { Finish(); return; }
                        BeginCase(); return;
                    }
                    nextInput = EditorApplication.timeSinceStartup + .08;
                    Call("OnScenarioAdvance"); return;
                }
                if (runtime.PendingTicket.Kind != ScenarioTicketKind.Choice) return;
                var id = "lp2:script:a002:object:" + runtime.CurrentScenarioObject.index.ToString("D4");
                var target = id == "lp2:script:a002:object:0003";
                var options = Get<RectTransform>(host, "dialogueOptionsRoot");
                var buttons = options.GetComponentsInChildren<Button>(true).Where(b => b.name.StartsWith("Scenario Choice ")).ToArray();
                var audit = new { id, ticket = runtime.PendingTicket.ToString(), buttons = buttons.Select(b => new
                { b.name, active = b.gameObject.activeInHierarchy, interactable = b.IsInteractable(),
                    text = b.GetComponentInChildren<Text>(true)?.text,
                    groups = b.GetComponentsInParent<CanvasGroup>(true).Select(g => new { g.name, g.alpha, g.interactable, g.blocksRaycasts }).ToArray(),
                    graphics = b.GetComponentsInChildren<Graphic>(true).Select(g => new { g.name, g.depth, cull = g.canvasRenderer.cull }).ToArray() }).ToArray() };
                if (target)
                {
                    if (targetSince == 0) { targetSince = EditorApplication.timeSinceStartup; return; }
                    if (EditorApplication.timeSinceStartup - targetSince < 2) return;
                    File.WriteAllText(Path.Combine(output, "case-" + caseIndex + "-choice-ui.json"), JsonConvert.SerializeObject(audit, Formatting.Indented));
                    LovePlusScenarioCapture.Capture(host, output, "case-" + caseIndex + "-choices", 540, 960);
                    Need(accepted && buttons.Length == 3, "accepted confession creates the three calling-name options");
                    foreach (var button in buttons)
                    {
                        Need(button.gameObject.activeInHierarchy && button.IsInteractable() &&
                            button.GetComponentsInParent<CanvasGroup>(true).All(g => g.alpha > .9f && g.interactable && g.blocksRaycasts),
                            "calling-name choice must be visibly interactive: " + button.name);
                        Raycast(button);
                    }
                    if (caseIndex == 2 && !restarted)
                    {
                        // Interrupt AFTER the kiss but BEFORE the choice. Disk must still restore
                        // the pre-event checkpoint, including Friend state and RNG.
                        var baseline = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(source)));
                        Call("StopOriginalScenario", true);
                        Need(Persistent.TryLoad() && !Persistent.Progression.LoverMode.IsActive &&
                            Persistent.ScenarioState.CaptureRandomState().SequenceEqual(baseline.ScenarioState.CaptureRandomState()) &&
                            JsonConvert.SerializeObject(Persistent.Progression.Relationship(2)) == JsonConvert.SerializeObject(baseline.Progression.Relationship(2)),
                            "interrupted declaration restores complete pre-kiss relationship/RNG instead of committing partial acceptance");
                        restarted = true; observed = null; accepted = false; targetSince = 0;
                        Call("StartOrContinueStory", true, false); return;
                    }
                    targetSeen = true;
                }
                Need(buttons.Length == runtime.PendingTicket.Payload, "choice UI matches pending ticket");
                Choices.Add(audit);
                if (id == "lp2:script:a002:object:0000") accepted = true;
                Click(buttons.OrderBy(b => b.name).ElementAt(target ? caseIndex : 0));
                if (target) branchSelected = true;
                nextInput = EditorApplication.timeSinceStartup + .1;
            }
            catch (Exception error) { failure = error.ToString(); Finish(); }
        }

        private static void BeginCase()
        {
            Call("StopOriginalScenario", true);
            Get<LovePlusJsonSaveStore>(host, "saveStore").Save(Persistent.SlotName,
                LovePlusSaveCodec.Deserialize(File.ReadAllText(source)));
            Need(Persistent.TryLoad() && Persistent.HasScheduledEventCheckpoint && Persistent.Progression.Calendar.Day == 85 &&
                Persistent.Progression.FriendMode.IsActive && !Persistent.Progression.LoverMode.IsActive,
                "natural pre-confession checkpoint restores with no injected progress");
            accepted = targetSeen = completed = restarted = branchSelected = held = false;
            choiceResult = 0; observed = null; targetSince = 0;
            deadline = EditorApplication.timeSinceStartup + 900;
            Call("StartOrContinueStory", true, false);
        }

        private static void DriveKiss()
        {
            var input = Get<UnityRenewalSkinshipInput>(host, "loverRenewalInput");
            var kiss = Get<LovePlusRenewalTutorialKissSession>(host, "loverRenewalKiss");
            if (input == null || !input.Active || kiss == null) return;
            input.SetEditorSamples(true);
            var busy = (bool)typeof(LovePlusDemoBootstrap).GetProperty("LoverRenewalVoiceBusy", Private).GetValue(host);
            var press = kiss.AcceptingInput && !busy && !held;
            var point = lastPoint;
            if (press)
            {
                byte region = new byte[] { 1, 10, 11, 3, 3 }[kiss.Cue];
                var rect = Get<Camera>(host, "worldCamera").pixelRect;
                var found = false;
                for (var y = rect.yMin + 4; y < rect.yMax && !found; y += 8)
                    for (var x = rect.xMin + 4; x < rect.xMax; x += 8)
                    {
                        var candidate = new Vector2(x, y);
                        if (input.ResolveEditorRegion(candidate) != region) continue;
                        point = candidate; found = true; break;
                    }
                press = found;
            }
            input.FeedEditorSample(press, !press && held, point);
            inputSamples++; held = press; lastPoint = point;
        }

        private static PointerEventData Raycast(Button button)
        {
            Canvas.ForceUpdateCanvases(); inputCamera.Render();
            var rect = (RectTransform)button.transform;
            var point = RectTransformUtility.WorldToScreenPoint(inputCamera, rect.TransformPoint(rect.rect.center));
            var pointer = new PointerEventData(EventSystem.current) { position = point, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
            Need(hits.Count > 0 && ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) == button.gameObject,
                "choice raycast must reach " + button.name + " at " + point + "; hits=" + string.Join(",", hits.Take(5).Select(h => h.gameObject.name)));
            pointer.pointerCurrentRaycast = hits[0]; return pointer;
        }
        private static void Click(Button button)
        {
            var pointer = Raycast(button);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }
        private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private).GetValue(owner);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, args);
        private static string Hash(string path) => BitConverter.ToString(SHA256.Create().ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException("Confession choice: " + message); }
        private static void Log(string message, string stack, LogType type)
        { if (type is LogType.Exception or LogType.Assert) failure ??= message + "\n" + stack; }
        private static void Finish()
        {
            if (stopping) return;
            if (inputCamera != null)
            {
                var canvas = Get<Canvas>(host, "canvas");
                canvas.worldCamera = previousCanvasCamera; canvas.renderMode = previousCanvasMode; canvas.planeDistance = previousCanvasPlane;
                var world = Get<Camera>(host, "worldCamera"); world.targetTexture = previousWorldTarget; world.aspect = previousWorldAspect;
                inputCamera.targetTexture = null; UnityEngine.Object.DestroyImmediate(inputCamera.gameObject); inputCamera = null;
            }
            if (inputTarget != null) { inputTarget.Release(); UnityEngine.Object.DestroyImmediate(inputTarget); inputTarget = null; }
            stopping = true; EditorApplication.update -= Tick; EditorApplication.isPlaying = false;
        }
    }
}
