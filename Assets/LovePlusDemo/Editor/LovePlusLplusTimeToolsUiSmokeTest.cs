using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// <summary>Actual Home/button/modal/original057/END/feedback/save path.
    /// Only completed-relationship, RTC and battery inputs are controlled.
    /// No query injection, state forcing, script edits or completion injection.</summary>
    public static partial class LovePlusLplusTimeToolsUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static LovePlusDemoBootstrap demo;
        private static string output, oldSaveRoot, failure, entryDisk;
        private static bool oldStartup, oldOptionsEnabled, stopping;
        private static EnterPlayModeOptions oldOptions;
        private static DateTime clock;
        private static int girl, phase, lastFrame, guideClicks, checks, lastState, timerFrame, alarmFrame;
        private static double deadline, nextInput, lastProgress;
        private static GameObject portraitHost;
        private static RenderTexture portraitTarget;
        private static byte[] resultPayload;
        private static DateTime selectedAlarm;
        private static readonly List<object> events = new();
        private static readonly List<VmProof> scripts = new();
        private sealed class VmProof
        {
            [JsonIgnore] public ScenarioRuntime Runtime;
            public short Keyword;
            public string Bank, Token;
            public int StartFrame, EndFrame = -1;
            public DateTime? ScriptClock;
            public bool Ended, CompletedEventObserved;
            public uint FlagsBefore, PackedBefore, NotificationsBefore, FlagsAtEnd, PackedAtEnd, NotificationsAtEnd;
            public string[] Feedback;
        }

        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("L+ time-tools PlayMode proof needs graphics; omit -nographics and -quit.");
            var source = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_TOOLS_UI_CLOCK");
            clock = string.IsNullOrWhiteSpace(source) ? new DateTime(2026, 11, 16, 19, 20, 0) :
                DateTime.Parse(source, CultureInfo.InvariantCulture);
            girl = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_TOOLS_UI_GIRL"), out var selected) ? selected : 0;
            appearanceOnly = Environment.GetEnvironmentVariable("LOVEPLUS_LPLUS_APPEARANCE_UI") == "1";
            appearanceStage = 0;
            cameraLifecycleVerified = false;
            appearanceSelectionHooked = false;
            if (girl < 0 || girl > 2 || clock.Second > 55)
                throw new ArgumentException("Use girl0..2 and RTC seconds0..55 so actual seconds-button input stays within its minute.");
            using (var sha = SHA256.Create())
                if (Hex(sha.ComputeHash(File.ReadAllBytes("extracted/partition0/exefs/code.bin"))) != CodeHash)
                    throw new InvalidOperationException("Original code.bin changed.");
            output = Path.GetFullPath("build/lplus-time-tools-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            oldStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled; oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            phase = guideClicks = checks = 0; lastFrame = lastState = -1; nextInput = 0;
            failure = entryDisk = null; resultPayload = null; stopping = false; demo = null; scripts.Clear(); events.Clear();
            AssetDatabase.DisallowAutoRefresh(); EditorApplication.LockReloadAssemblies();
            Application.logMessageReceived += OnLog;
            EditorApplication.playModeStateChanged += Changed;
            EditorApplication.isPlaying = true;
        }
        private static void Changed(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                if (appearanceOnly) LovePlusLplusCameraClipCompletionSmokeTest.BeginPlayModeDestructionProof();
                deadline = EditorApplication.timeSinceStartup + 1200;
                lastProgress = EditorApplication.timeSinceStartup;
                EditorApplication.update += Tick;
            }
            else if (change == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.update -= Tick;
                EditorApplication.playModeStateChanged -= Changed;
                Application.logMessageReceived -= OnLog;
                EditorApplication.UnlockReloadAssemblies(); AssetDatabase.AllowAutoRefresh();
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldSaveRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = oldStartup;
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled; EditorSettings.enterPlayModeOptions = oldOptions;
                if (portraitTarget != null) { portraitTarget.Release(); UnityEngine.Object.DestroyImmediate(portraitTarget); portraitTarget = null; }
                if (portraitHost != null) UnityEngine.Object.DestroyImmediate(portraitHost);
                portraitHost = null;
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                {
                    passed = failure == null, failure, checks, phase, appearanceOnly, appearanceStage, cameraLifecycleVerified, girl, clock, guideClicks,
                    codeSha256 = CodeHash, scripts, events, selectedAlarm,
                    savedSharedPayload = resultPayload == null ? null : Hex(resultPayload),
                    scope = appearanceOnly ? AppearanceProofScope : "Completed-relationship/RTC/battery fixture. Actual Home button, raycast menu/clock clicks, original STAT qualification and057 VM tokens/END, actual Shared feedback and normal exit/save/reload. No injected query, state, completion or arbitrary touch-topic input. No Android/device proof."
                }, Formatting.Indented));
                Debug.Log((failure == null ? "LOVEPLUS_LPLUS_TIME_TOOLS_UI_PASS: " : "LOVEPLUS_LPLUS_TIME_TOOLS_UI_FAILED: ") + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }
        private static void Tick()
        {
            try
            {
                if (failure != null) throw new InvalidOperationException(failure);
                if (lastFrame == Time.frameCount) return; lastFrame = Time.frameCount;
                Need(EditorApplication.timeSinceStartup < deadline, "L+ time-tools UI deadline exceeded.");
                demo ??= UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (demo == null || !Get<bool>("demoInitialized")) return;
                var persistent = Get<LovePlusPersistentSession>("persistentSession");
                if (phase == 0)
                {
                    if (appearanceOnly && !cameraLifecycleVerified)
                    {
                        if (!LovePlusLplusCameraClipCompletionSmokeTest.PollPlayModeDestructionProof()) return;
                        cameraLifecycleVerified = true;
                        events.Add(new { kind = "actual-camera-OnDestroy-across-frame", frame = Time.frameCount });
                    }
                    Set("lplusEditorClock", (Func<DateTime>)(() => clock));
                    Set("loverEditorClock", (Func<DateTime>)(() => clock));
                    Set("lplusEditorBattery", (Func<float?>)(() => 1f));
                    Initialize(persistent); phase = 1; return;
                }
                var session = Get<LovePlusLplusHomeSession>("lplusHomeSession");
                if (session != null)
                {
                    ObserveVm(session);
                    if (lastState != session.NativeState)
                    {
                        events.Add(new { kind = "state", frame = Time.frameCount, phase, state = session.NativeState,
                            mode = session.Current.Mode, keyword = session.Conversation.CurrentId, clock });
                        lastState = session.NativeState;
                    }
                }
                if (EditorApplication.timeSinceStartup - lastProgress > 25)
                {
                    lastProgress = EditorApplication.timeSinceStartup;
                    Debug.Log("LOVEPLUS_LPLUS_TIME_TOOLS_UI_PROGRESS: phase=" + phase + " state=" + session?.NativeState +
                        " keyword=" + session?.Conversation.CurrentId + " scripts=" + scripts.Count);
                }
                if (EditorApplication.timeSinceStartup < nextInput) return;
                if(appearanceOnly&&appearanceStage==3)
                {
                    if(session!=null||Get<GameObject>("loverHomeRoot")?.activeInHierarchy!=true)return;
                    VerifyAppearanceReload(persistent);return;
                }
                var guide = Buttons().FirstOrDefault(x => x.name == "Lplus Guide Continue" || x.name == "Lplus Notification Continue");
                if (guide != null)
                {
                    if (Click(guide)) { if (guide.name == "Lplus Guide Continue") guideClicks++; Delay(); }
                    return;
                }
                switch (phase)
                {
                    case 1:
                        if (Get<GameObject>("loverHomeRoot")?.activeInHierarchy != true) { DriveDialogue(); return; }
                        if (!Click(Get<Button>("loverHomeLplusButton"))) return;
                        entryDisk = JsonConvert.SerializeObject(new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Load(persistent.SlotName));
                        events.Add(new { kind = "actual-home-Lplus-entry", frame = Time.frameCount, clock });
                        phase = 2; Delay(); return;
                    case 2:
                        Need(session != null, "Actual Home entry did not retain its L+ task.");
                        if(appearanceOnly) { TickAppearanceProof(session,persistent);return; }
                        if (!ClickName("Lplus Tools")) { DriveDialogue(); return; }
                        Capture("timer-main-menu"); phase = 3; return;
                    case 3: if (ClickName("Lplus Tool Item 1")) phase = 4; return;
                    case 4: if (ClickName("Lplus Tool Item 9")) { Capture("timer-clock"); phase = 5; } return;
                    case 5: if (ClickName("Lplus Clock Plus 2")) phase = 6; return;
                    case 6:
                        var timerMenu = Get<LovePlusLplusToolPanel>("lplusToolsPanel").Menu;
                        Need(timerMenu.DraftClock.Hour == 0 && timerMenu.DraftClock.Minute == 0 && timerMenu.DraftClock.Second == 1,
                            "Actual timer control did not select one second.");
                        if (ClickName("Lplus Tool Clock Apply"))
                        {
                            timerFrame = Time.frameCount; phase = 7;
                            events.Add(new { kind = "timer-confirm", frame = timerFrame, clock, payload = Hex(session.Shared.ToNativePayload()) });
                        }
                        return;
                    case 7:
                        Need(session != null, "Timer request lost its L+ owner.");
                        var timerRequest = scripts.FirstOrDefault(x => x.Keyword == 0x161 && x.StartFrame >= timerFrame);
                        if (timerRequest?.Ended != true || session.Conversation.IsPlaying || (session.Shared.NotificationFlags & 1) == 0)
                        { DriveDialogue(); return; }
                        Need(timerRequest.CompletedEventObserved && session.TimeTools.TimerEnabled,
                            "Timer request skipped actual057 END or already stopped before its due response.");
                        Need(timerRequest.Feedback.SequenceEqual(new[] { "22:0" }), "Original timer request feedback changed.");
                        Capture("timer-request-completed"); clock = clock.AddSeconds(2); phase = 8;
                        events.Add(new { kind = "controlled-RTC-advance-for-timer", clock, frame = Time.frameCount }); return;
                    case 8:
                        var timerReply = scripts.FirstOrDefault(x => x.StartFrame >= timerFrame && x.Feedback.Contains("17:0"));
                        if (timerReply?.Ended != true || session.TimeTools.TimerEnabled) { DriveDialogue(); return; }
                        Need(timerReply.CompletedEventObserved && (session.Shared.Flags & 0x78) == 0,
                            "Actual timer due-response END did not clear the original shared timer bits.");
                        Capture("timer-due-response-completed"); phase = 9; return;
                    case 9:
                        if (!ClickName("Lplus Tools")) { DriveDialogue(); return; }
                        Capture("alarm-main-menu"); phase = 10; return;
                    case 10: if (ClickName("Lplus Tool Item 1")) phase = 11; return;
                    case 11: if (ClickName("Lplus Tool Item 10")) { Capture("alarm-days"); phase = 12; } return;
                    case 12:
                        var alarmMenu = Get<LovePlusLplusToolPanel>("lplusToolsPanel").Menu;
                        if ((alarmMenu.DraftAlarmDays & LovePlusLplusTimeTools.AlarmDays.EveryDay) == 0)
                        { ClickName("Lplus Tool Alarm Day 0"); return; }
                        if (ClickName("Lplus Tool Alarm Days Apply")) phase = 13; return;
                    case 13: if (ClickName("Lplus Clock Plus 2")) { Capture("alarm-clock"); phase = 14; } return;
                    case 14:
                        selectedAlarm = Get<LovePlusLplusToolPanel>("lplusToolsPanel").Menu.DraftClock;
                        Need(selectedAlarm == clock.AddSeconds(1), "Actual alarm controls did not select the next second.");
                        if (ClickName("Lplus Tool Clock Apply"))
                        {
                            alarmFrame = Time.frameCount; phase = 15;
                            events.Add(new { kind = "alarm-confirm", frame = alarmFrame, clock, selectedAlarm,
                                payload = Hex(session.Shared.ToNativePayload()) });
                        }
                        return;
                    case 15:
                        var alarmRequest = scripts.FirstOrDefault(x => x.Keyword == 0x155 && x.StartFrame >= alarmFrame);
                        if (alarmRequest?.Ended != true || session.Conversation.IsPlaying) { DriveDialogue(); return; }
                        Need(alarmRequest.CompletedEventObserved && alarmRequest.Feedback.SequenceEqual(new[] { "22:0" }) && session.TimeTools.AlarmEnabled,
                            "Actual alarm request did not traverse its original057 script/END/feedback.");
                        Capture("alarm-request-completed"); clock = clock.AddSeconds(2); phase = 16;
                        events.Add(new { kind = "controlled-RTC-advance-for-alarm", clock, frame = Time.frameCount }); return;
                    case 16:
                        var alarmReply = scripts.FirstOrDefault(x => x.StartFrame >= alarmFrame && x.Feedback.Contains("15:0"));
                        if (alarmReply?.Ended != true || (session.Shared.Flags & 0x1000) != 0) { DriveDialogue(); return; }
                        Need(alarmReply.CompletedEventObserved && ((session.Shared.PackedState >> 8) & 31) == clock.Day,
                            "Actual alarm response did not stop its ring/record the processed day after END.");
                        var beforeCount = (alarmReply.PackedBefore >> 13) & 7;
                        var expectedCount = Math.Min(7u, beforeCount + (uint)alarmReply.Feedback.Count(x => x == "14:0"));
                        Need(((session.Shared.PackedState >> 13) & 7) == expectedCount,
                            "Actual alarm response count differs from its original ordered feedback rows.");
                        Capture("alarm-due-response-completed"); phase = 17; return;
                    case 17:
                        //The existing task exposes exit only at idle9. Wait
                        //for its original input/answer cycles; never force it.
                        if (!session.CanExit || !ClickName("Lplus Exit")) { DriveDialogue(); return; }
                        events.Add(new { kind = "actual-idle-exit-click", frame = Time.frameCount, clock }); phase = 18; return;
                    case 18:
                        if (session != null || Get<GameObject>("loverHomeRoot")?.activeInHierarchy != true) return;
                        VerifyReload(persistent); Capture("returned-saved-reloaded"); Finish(); return;
                }
            }
            catch (Exception error) { failure = error.ToString(); Finish(); }
        }

        private static void ObserveVm(LovePlusLplusHomeSession session)
        {
            var runtime = Get<ScenarioRuntime>("lplusScriptRuntime");
            if (runtime == null) return;
            Need(runtime.Status != ScenarioRuntimeStatus.Faulted, "Actual L+ VM failed: " + runtime.Error);
            var existing = scripts.FirstOrDefault(value => ReferenceEquals(value.Runtime, runtime));
            if (existing != null) { if (!existing.Ended) BeforeEnd(existing, session.Shared); return; }
            if (!session.Conversation.IsPlaying) return; //Ordinary object/voice has separate coverage.
            var word = LovePlusLplusKeywordCatalog.ForGirl(girl).Find(session.Conversation.CurrentId);
            Need(word != null, "Playing actual L+ keyword has no original descriptor.");
            var loaded = Get<LovePlusLoadedScenario>("selectedScriptBankLoaded");
            var token = ((ulong)loaded.ScenarioObject.route.dispatch_route_high << 32) | loaded.ScenarioObject.route.dispatch_route_low;
            Need(token == (word.ScriptToken & 0xffffffffffff0000UL) &&
                runtime.ScriptInputClock == session.Conversation.SelectedPlayback.Clock,
                "Actual loaded script/Process clock differs from the real selected keyword descriptor.");
            var proof = new VmProof
            {
                Runtime = runtime, Keyword = word.Id, Bank = loaded.Entry.script, Token = word.ScriptToken.ToString("x16"),
                StartFrame = Time.frameCount, ScriptClock = runtime.ScriptInputClock,
                FlagsBefore = session.Shared.Flags, PackedBefore = session.Shared.PackedState,
                NotificationsBefore = session.Shared.NotificationFlags,
                Feedback = LovePlusLplusKeywordCatalog.ForGirl(girl).FeedbackRows.Where(row => row.KeywordId == word.Id)
                    .Select(row => row.Type + ":" + row.Value).ToArray()
            };
            scripts.Add(proof);
            if (proof.Keyword == 0x161 || proof.Keyword == 0x155 || proof.Feedback.Contains("17:0") || proof.Feedback.Contains("15:0"))
                Need(proof.Bank.EndsWith("057", StringComparison.OrdinalIgnoreCase), "Required timer/alarm request did not load the formal057 bank.");
            BeforeEnd(proof, session.Shared);
            runtime.ExecutionCompleted += (_, __) =>
            {
                try
                {
                    BeforeEnd(proof, session.Shared);
                    Need(runtime.Status == ScenarioRuntimeStatus.Completed, "VM completion observer saw no actual END.");
                    proof.Ended = true; proof.CompletedEventObserved = true; proof.EndFrame = Time.frameCount;
                    proof.FlagsAtEnd = session.Shared.Flags; proof.PackedAtEnd = session.Shared.PackedState;
                    proof.NotificationsAtEnd = session.Shared.NotificationFlags;
                    events.Add(new { kind = "actual-Lplus-END-before-feedback", proof.Keyword, proof.Token, proof.EndFrame });
                }
                catch (Exception error) { failure = error.ToString(); }
            };
            Capture("keyword-" + proof.Keyword + "-playing-" + scripts.Count);
        }
        private static void BeforeEnd(VmProof proof, LovePlusLplusSharedState shared)
        {
            if (proof.Feedback.Contains("22:0"))
                Need((shared.NotificationFlags & 1) == (proof.NotificationsBefore & 1), "Request feedback22 was committed before its real VM END.");
            if (proof.Feedback.Contains("17:0"))
                Need((shared.Flags & 8) == (proof.FlagsBefore & 8), "Timer feedback17 stopped its timer before real VM END.");
            if (proof.Feedback.Contains("14:0") || proof.Feedback.Contains("15:0"))
                Need((shared.PackedState & 0xff00) == (proof.PackedBefore & 0xff00), "Alarm feedback14/15 committed response/day before real VM END.");
        }

        private static void Initialize(LovePlusPersistentSession persistent)
        {
            portraitTarget = new RenderTexture(720, 1592, 24);
            portraitHost = new GameObject("Lplus Time Tools Portrait Input", typeof(Camera));
            var camera = portraitHost.GetComponent<Camera>(); camera.enabled = false; camera.targetTexture = portraitTarget;
            camera.transform.position = new Vector3(0, 0, -10);
            var canvas = Get<Canvas>("canvas"); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            Call("StopOriginalScenario", true);
            //Explicit completed-relationship fixture only. L+ guide/settings/
            //timers/keywords/feedback are all produced by the live task.
            persistent.StartNewGame(); persistent.Progression.OpeningProfile.SetRoomStyle(1);
            persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            persistent.Progression.OpeningProfile.SetCharacter(girl); persistent.Progression.FriendMode.Complete(girl);
            persistent.Progression.LoverMode.CompleteConfession(girl, persistent.Progression.Relationship((uint)girl), persistent.Progression.Calendar.OriginalDate);
            persistent.StoryMode.CompleteFriendMode();
            persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(persistent.ScenarioState);
            LovePlusLoverActivityStatistics.InitializeNewRelationship(persistent.ScenarioState);
            LovePlusRenewalRomanticStatistics.InitializeNewRelationship(persistent.ScenarioState, girl);
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                LovePlusStoryModeDemoContent.Create()).InitializeLoverHome(observedTime: clock);
            persistent.Progression.LoverMode.ApplyClockFeeling(255);
            var document = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, 1, DateTimeOffset.UtcNow, persistent.StoryMode);
            document.progression.profile_confession_date = DateTime.SpecifyKind(clock.Date.AddDays(-7), DateTimeKind.Unspecified).ToString("O");
            new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(persistent.SlotName, document);
            Need(persistent.TryLoad(), "Completed-relationship fixture did not load.");
            Call("StartOrContinueStory", true, true);
        }
        private static void VerifyReload(LovePlusPersistentSession persistent)
        {
            Need(persistent.Progression.IsAtEventBoundary && !persistent.HasScheduledEventCheckpoint,
                "Actual L+ exit did not finish/commit its event checkpoint.");
            Need(Get<ScenarioRuntime>("lplusScriptRuntime") == null && Get<LovePlusLplusToolPanel>("lplusToolsPanel") == null,
                "Returned task retained its VM or tool UI.");
            var disk = new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Load(persistent.SlotName);
            Need(JsonConvert.SerializeObject(disk) != entryDisk, "Actual L+ completion never saved its changed shared owner.");
            var restored = LovePlusSaveCodec.Restore(disk);
            resultPayload = restored.ScenarioState.LplusShared.ToNativePayload();
            Need(resultPayload.SequenceEqual(persistent.ScenarioState.LplusShared.ToNativePayload()), "Saved L+ payload differs from actual returned shared state.");
            var before = Snapshot(persistent); Need(persistent.TryLoad(), "Actual L+ completion save could not be reloaded.");
            Need(Snapshot(persistent) == before && resultPayload.SequenceEqual(persistent.ScenarioState.LplusShared.ToNativePayload()),
                "Reload changed actual progress/RNG/L+ shared data.");
            using var tools = new LovePlusLplusTimeTools(persistent.ScenarioState.LplusShared, () => clock, () => (byte)clock.DayOfWeek);
            Need(!tools.TimerEnabled && tools.AlarmEnabled && tools.AlarmTime.TimeOfDay == selectedAlarm.TimeOfDay &&
                ((persistent.ScenarioState.LplusShared.PackedState >> 8) & 31) == clock.Day,
                "Timer stop/alarm setting/processed-day did not survive actual save/reload.");
            Need(guideClicks == 6 && scripts.Any(x => x.Keyword == 0x161 && x.CompletedEventObserved) &&
                scripts.Any(x => x.Keyword == 0x155 && x.CompletedEventObserved) &&
                scripts.Any(x => x.Feedback.Contains("17:0") && x.CompletedEventObserved) &&
                scripts.Any(x => x.Feedback.Contains("15:0") && x.CompletedEventObserved), "Required guide/request/response END coverage is incomplete.");
            events.Add(new { kind = "actual-exit-saved-and-reloaded", clock, frame = Time.frameCount, payload = Hex(resultPayload) });
        }
        private static string Snapshot(LovePlusPersistentSession persistent) => JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(
            persistent.Progression, persistent.ScenarioState, persistent.Revision, DateTimeOffset.UnixEpoch, persistent.StoryMode));
        private static Button[] Buttons() => Get<Canvas>("canvas").GetComponentsInChildren<Button>()
            .Where(button => button.IsActive() && button.IsInteractable()).ToArray();
        private static bool ClickName(string name)
        {
            var button = Buttons().FirstOrDefault(value => value.name == name);
            if (button == null || !Click(button)) return false;
            events.Add(new { kind = "raycast-click", name, phase, frame = Time.frameCount }); Delay(); return true;
        }
        private static bool Click(Button button)
        {
            if (button == null || !button.IsActive() || !button.IsInteractable()) return false;
            Canvas.ForceUpdateCanvases(); var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var rect = (RectTransform)button.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
            if (hits.Count == 0 || hits[0].gameObject.GetComponentInParent<Button>() != button) return false;
            pointer.pointerCurrentRaycast = hits[0]; ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler); return true;
        }
        private static void DriveDialogue()
        {
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            Need(runtime?.Status != ScenarioRuntimeStatus.Faulted, "Actual dialogue driver failed: " + runtime?.Error);
            if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) { Call("OnScenarioAdvance"); Delay(); }
            else if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Choice) ClickName("Scenario Choice 1");
            //Touch/gyro/held-Dpad waits are never fabricated here.
        }
        private static void Capture(string name)
        { foreach (var height in new[] { 1280, 1592 }) LovePlusScenarioCapture.Capture(demo, output, name + "-" + height, 720, height); }
        private static T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(demo);
        private static void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(demo, value);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethods(Private)
            .Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(demo, args);
        private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        private static void Delay() => nextInput = EditorApplication.timeSinceStartup + .15;
        private static void Need(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException(message); }
        private static void OnLog(string message, string stack, LogType type)
        { if (type is LogType.Error or LogType.Exception or LogType.Assert || message.StartsWith("LOVEPLUS_LPLUS_START_FAILED:")) failure ??= message + "\n" + stack; }
        private static void Finish()
        {
            if (stopping) return; stopping = true; EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
    }
}
