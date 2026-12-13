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
    // Run with graphics and without -quit. This selects one explicit original
    // event through the real schedule/checkpoint path; it is not picker coverage.
    public static partial class LovePlusScheduledShortKissUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static ulong Token => homeVisit ? HomeVisitToken : new[] { 0x1400400078010000UL, 0x0b00400078010000UL, 0x0100400078010000UL }[girl];
        private static int girl, characterType, qualitySwitches, nameOwnerBindings;
        private static readonly DateTime Clock = new DateTime(2026, 10, 25, 9, 0, 0);
        private static readonly List<object> commands = new List<object>();
        private static readonly Dictionary<byte, List<Vector2>> positions = new Dictionary<byte, List<Vector2>>();
        private static LovePlusDemoBootstrap demo;
        private static ScenarioRuntime observedRuntime;
        private static LovePlusRenewalTutorialKissSession kiss;
        private static LovePlusEventState selected;
        private static LovePlusSaveDocument checkpoint;
        private static string output, previousRoot, failure, readyState, readyProgression;
        private static bool previousStartup, previousOptionsEnabled, stopping, cancelled, held, heardVoice;
        private static bool acquired, disabled, released, started, kindSet;
        private static EnterPlayModeOptions previousOptions;
        private static int phase, lastFrame, lastKissState, acceptedInputs, pointerWaits, attempts, background;
        private static ushort beforeArea, beforeKind;
        private static int beforeDailyBonus;
        private static uint beforeDailyFlags;
        private static double deadline, kissSeconds;
        private static Vector2 lastPoint;

        public static void RunFromCommandLine() => Run(0, 0);

        public static void RunConfiguredFromCommandLine()
        {
            if (!int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_QA_GIRL"), out var selectedGirl) ||
                !int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_QA_CHARACTER_TYPE"), out var selectedType))
                throw new ArgumentException("Set explicit LOVEPLUS_QA_GIRL and LOVEPLUS_QA_CHARACTER_TYPE for this isolated route.");
            Run(selectedGirl, selectedType);
        }

        private static void Run(int selectedGirl, int selectedType, bool completeHomeVisit = false)
        {
            if (selectedGirl < 0 || selectedGirl > 2 ||
                !LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)selectedGirl, selectedType))
                throw new ArgumentOutOfRangeException("Invalid original heroine/personality pair.");
            girl = selectedGirl; characterType = selectedType; qualitySwitches = nameOwnerBindings = 0;
            homeVisit = completeHomeVisit; ResetHomeVisitInput();
            LovePlus.Scenario.Editor.ScheduledSkinshipSessionSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.KissDontCountSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.PlayerActiveSessionSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.LoverMeetingCoordinateSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.RetrospectSessionSmokeTest.RunFromCommandLine();
            output = Path.GetFullPath((homeVisit ? "build/scheduled-home-visit-ui/g" : "build/scheduled-short-ui/g") + girl + "-c" + characterType + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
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
            demo = null; observedRuntime = null; kiss = null; failure = null;
            stopping = cancelled = held = heardVoice = false;
            acquired = disabled = released = started = kindSet = false;
            phase = 0; lastFrame = lastKissState = -1; acceptedInputs = pointerWaits = attempts = 0;
            commands.Clear(); positions.Clear();
            AssetDatabase.DisallowAutoRefresh(); EditorApplication.LockReloadAssemblies();
            Application.logMessageReceived += OnLog;
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            { deadline = EditorApplication.timeSinceStartup + 1800; EditorApplication.update += Tick; }
            else if (change == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                Application.logMessageReceived -= OnLog;
                EditorApplication.UnlockReloadAssemblies(); AssetDatabase.AllowAutoRefresh();
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", previousRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = previousStartup;
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                {
                    passed = failure == null, failure, girl, characterType, homeVisit, homeStarCount, homeVisibleStars, homeTouchStages, homeRomanticStages, homeProducedHearts, qualitySwitches, token = "0x" + Token.ToString("x16"), clock = Clock,
                    cancelled, acceptedInputs, pointerWaits, heardVoice, attempts, background, nameOwnerBindings,
                    acquired, disabled, released, started, kindSet, commands,
                    scope = homeVisit ? "Explicit mature relationship, ability255, original preference script and t/k/a031 selector fixture. Actual schedule checkpoint, original star, live touch/romantic/kiss, cancellation/retry, audio wait, quality refresh, return and formal save. No natural picker/new-game/phone claim." : "Explicit heroine/personality and original schedule selector fixture; real LoverAction checkpoint and complete t/k/a064/42 -> t/k/a913/35. Fixed clock supplied through normal LoverActionTime owner; first-time tutorial explicitly skipped. Real animated screen hits and voice; no DatePlay, warmup replay or injected result. Cancellation/retry, quality refresh and publication covered. Does not claim natural picker selection, phone, long interruption, unexecuted pairs or kind3."
                }, Formatting.Indented));
                Debug.Log((failure == null ? "LOVEPLUS_SCHEDULED_SHORT_UI_OK: " : "LOVEPLUS_SCHEDULED_SHORT_UI_FAILED: ") + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                if (failure != null) throw new InvalidOperationException(failure);
                if (lastFrame == Time.frameCount) return;
                lastFrame = Time.frameCount;
                Require(EditorApplication.timeSinceStartup < deadline, "Scheduled short kiss timed out at phase " + phase);
                if (demo == null) demo = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (demo == null || !Get<bool>("demoInitialized")) return;
                var persistent = Get<LovePlusPersistentSession>("persistentSession");
                if (phase == 0) { Prepare(persistent); phase = 1; return; }
                if (homeVisit) CaptureHomeVisitStarIfReady();
                Require(Get<LovePlusLoverDateSession>("loverDateSession") == null, "Scheduled event created a DatePlay owner.");
                var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                Require(runtime?.Status != ScenarioRuntimeStatus.Faulted, runtime?.Error?.ToString() ?? "VM faulted.");
                if (runtime != null && !ReferenceEquals(runtime, observedRuntime))
                {
                    observedRuntime = runtime;
                    if (Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction") != null)
                    {
                        LovePlus.Scenario.Editor.NativeNameVoiceSmokeTest.VerifyBoundSceneNameOwner(
                            Get<UnityScenarioPresentationSink>("scenarioPresentation"), runtime.GameState,
                            persistent.Progression.LoverMode, persistent.StoryMode.Profile);
                        nameOwnerBindings++;
                    }
                    runtime.RejectGenericPortableCommands = true;
                    runtime.NativeCommandExecuted += (context, result) =>
                    {
                        var id = context.Operation.function_id;
                        if (id == 279 || id == 875 || id == 876 || id == 1138 || id == 1139 || id == 1161 || homeVisit && (id == 1163 || id == 1134 || id == 1136))
                            commands.Add(new { phase, id, args = context.Arguments.ToArray() });
                        if (homeVisit && id == 1163) ObserveHomeVisitStar(context);
                        if (id == 279) { Require(context.Arguments[0] == 0, "Original caller did not select kind0."); kindSet = true; }
                        if (id == 875) acquired = true;
                        if (id == 876) released = true;
                        if (id == 1138) started = true;
                        if (id == 1161 && context.Arguments[0] == 0)
                        {
                            disabled = true;
                            Require(!Get<LovePlusLoverSkinshipHost>("loverRenewalHost").ShortKiss.Enabled,
                                "Original 1161 disable did not restore the regular controller.");
                        }
                    };
                }
                var owner = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction");
                if (owner != null)
                    Require(owner.Clock == Clock && owner.Control.ReadKissBootMode() == 1,
                        "Scheduled short kiss lost its original clock or non-Date boot mode.");
                if (Get<ScenarioRuntimeDriver>("loverRenewalVoiceDriver") != null &&
                    Get<UnityScenarioPresentationSink>("scenarioPresentation").IsVoiceSequencePlaying) heardVoice = true;
                var currentKiss = Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss");
                if (currentKiss != null && !ReferenceEquals(kiss, currentKiss))
                {
                    kiss = currentKiss;
                    Require(homeVisit ? owner != null && !kiss.IsShort && !kiss.IsTutorial && kiss.Budget > 0 && owner.Control.KissEventKind == 0 :
                        owner != null && kiss.IsShort && !kiss.IsTutorial && kiss.Budget == 1 && kiss.ShortSceneKind == 0 && owner.Control.KissEventKind == 0,
                        "Real 279/1161/1138 did not create the original one-heart scheduled short kiss.");
                    background = Get<LovePlusBackgroundPresentationController>("backgroundPresentation").CurrentScriptBackground;
                    VerifyQualityRefresh(persistent, currentKiss);
                    Capture(cancelled ? "retry-short-input" : "before-cancel");
                    if (!cancelled)
                    {
                        var resources = owner.Control.Resources;
                        Require(homeVisit || resources != null, "Short-kiss cancellation requires its actual875 resource owner.");
                        Call("StopOriginalScenario", false);
                        Require(Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction") == null &&
                            Get<LovePlusLoverPlayerNameSession>("scheduledVoiceNames") == null &&
                            Get<UnityScenarioPresentationSink>("scenarioPresentation").SpecialVoiceResolver == null &&
                            Get<ScenarioRuntimeDriver>("loverRenewalVoiceDriver") == null &&
                            owner.Control.Resources == null && (resources == null || resources.ReferenceCount == 0),
                            "Cancelled scene retained its interaction or resource owners.");
                        Require(JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) == readyState &&
                            JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                                persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression) == readyProgression,
                            "Cancelling the original scheduled scene leaked partial player state.");
                        Require(!persistent.HasScheduledEventCheckpoint, "Cancellation retained a partial checkpoint.");
                        // Reopen a copy of the checkpoint saved before cancellation, so
                        // retry uses exactly the same original token and original state.
                        new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(persistent.SlotName, checkpoint);
                        Require(persistent.TryLoad(), "Selected original checkpoint failed to reload.");
                        Call("RecreateStoryModeSession");
                        cancelled = true; phase = 2; kiss = null; held = false; kissSeconds = 0;
                        positions.Clear(); lastKissState = -1; ResetHomeVisitInput(false);
                        acquired = disabled = released = started = kindSet = false;
                        Call("StartScheduledStoryEvent", selected);
                        return;
                    }
                    kiss.AcceptedInput += () => acceptedInputs++;
                    kiss.Finished += result => attempts = kiss.AttemptCount;
                    Get<UnityRenewalSkinshipInput>("loverRenewalInput").SetEditorSamples(true);
                }
                if (homeVisit) DriveHomeVisitInput(persistent);
                else if (currentKiss != null && cancelled)
                    DriveKiss(Get<UnityRenewalSkinshipInput>("loverRenewalInput"), currentKiss);
                if (cancelled && !persistent.HasScheduledEventCheckpoint && persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                    Get<GameObject>("loverHomeRoot")?.activeInHierarchy == true)
                {
                    Require(nameOwnerBindings >= 2 && Get<LovePlusLoverPlayerNameSession>("scheduledVoiceNames") == null,
                        "Scheduled name owner did not bind both attempts or survived parent return.");
                    Verify(persistent); Capture("published-home"); Finish(); return;
                }
                if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Touch && !ReferenceEquals(runtime.PendingTicket, owner?.Host.ResultTicket))
                { if (ScenarioTouchUiDriver.TryPressBody(Get<UnityScenarioTouchSink>("touchPresentation"))) pointerWaits++; return; }
                if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue || runtime?.Status == ScenarioRuntimeStatus.Completed)
                    Call("OnScenarioAdvance");
                else if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                {
                    var button = Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                        .FirstOrDefault(value => value.name == "Scenario Choice 1" && value.IsActive() && value.IsInteractable());
                    if (button != null) ClickVisibleChoice(button);
                }
            }
            catch (Exception error)
            {
                if (failure == null) failure = error.ToString();
                File.WriteAllText(Path.Combine(output, "first-failure.txt"), failure);
                Debug.LogError("LOVEPLUS_SCHEDULED_SHORT_UI_FAILURE: " + failure);
                Finish();
            }
        }

        private static void Prepare(LovePlusPersistentSession persistent)
        {
            Call("StopOriginalScenario", true);
            Set("loverEditorClock", new Func<DateTime>(() => Clock));
            persistent.StartNewGame();
            persistent.Progression.OpeningProfile.SetRoomStyle(2);
            persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
            persistent.Progression.FriendMode.Complete(girl);
            var relationship = persistent.Progression.Relationship((uint)girl);
            var source = LovePlusLoverTransitionSource.FromFriend(relationship);
            source.character_type = characterType;
            persistent.Progression.LoverMode.CompleteConfession(girl, relationship, persistent.Progression.Calendar.OriginalDate, source);
            LovePlusLoverActivityStatistics.InitializeNewRelationship(persistent.ScenarioState);
            LovePlusRenewalRomanticStatistics.InitializeNewRelationship(persistent.ScenarioState, girl);
            persistent.StoryMode.CompleteFriendMode();
            //This fixture starts after the first-time tutorial. It does not
            //claim a played tutorial clear or change production interrupt rules.
            persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(persistent.ScenarioState);
            Call("RecreateStoryModeSession");
            var host = Get<LovePlusStoryModeSession>("storyModeSession");
            host.InitializeLoverHome(observedTime: Clock);
            if (homeVisit) PrepareHomeVisitConditions(persistent);
            var planning = new LovePlusLoverSchedulePlanningSession(persistent.Progression, persistent.ScenarioState,
                host.LoverCurrentDay, (state, plan) =>
                {
                    var rows = new IReadOnlyList<LovePlusLoverScheduleCandidate>[4];
                    for (var slot = 0; slot < 4; slot++) rows[slot] = new[] { new LovePlusLoverScheduleCandidate(homeVisit ? (byte)7 : (byte)(3 + slot)) };
                    return rows;
                });
            Require(planning.TryCommit(null, null, out _), "Explicit schedule fixture failed.");
            Require(host.TryBeginDueLoverAction(Clock, (state, day, slot, time) =>
                new LovePlusLoverScheduleEvent(3, 10, Token, time), out selected, out _) && host.IsExecutingLoverAction,
                "Original selected token did not acquire a real LoverAction boundary.");
            beforeDailyBonus = persistent.Progression.PlayerActive.DailyBonus;
            beforeDailyFlags = persistent.Progression.PlayerActive.DailyFlags;
            readyState = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
            readyProgression = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression);
            Require(LovePlusCallingNameKissCounters.TryRead(persistent.ScenarioState, out beforeArea, out beforeKind),
                "New-player calling-name counters unavailable.");
            Call("StartScheduledStoryEvent", selected);
            Require(persistent.HasScheduledEventCheckpoint, "Real scheduled entry failed to persist a checkpoint.");
            checkpoint = new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Load(persistent.SlotName);
            File.WriteAllText(Path.Combine(output, "selected-checkpoint.json"), JsonConvert.SerializeObject(checkpoint, Formatting.Indented));
        }

        private static void Verify(LovePlusPersistentSession persistent)
        {
            if (homeVisit) { VerifyHomeVisit(persistent); return; }
            Require(qualitySwitches == 4 && persistent.Progression.LoverMode.GirlId == girl &&
                persistent.Progression.LoverMode.CharacterType == characterType, "Selected heroine/personality or live quality coverage was lost.");
            Require(cancelled && kiss != null && kiss.Completed && kiss.GoodCount == 3 && kiss.BadCount == 0 && attempts == 1,
                "Original schedule did not complete exactly one physically successful short kiss.");
            Require(acquired && released && started && disabled && kindSet && heardVoice && acceptedInputs > 0 && pointerWaits > 0,
                "Native resource/short-mode/voice/touch coverage incomplete.");
            Require(LovePlusRenewalKissStatistics.TryReadTotal(persistent.ScenarioState, out var total) && total == 1,
                "Completed scheduled kiss was not published exactly once.");
            var archive = new LovePlusLoverDateArchiveHistory(persistent.ScenarioState);
            Require(archive.IsAvailable && archive.CountRecent(1, Clock, 10) == 1,
                "Original scheduled kiss completion history missing or duplicated.");
            Require(LovePlusCallingNameKissCounters.TryRead(persistent.ScenarioState, out var area, out var kind) &&
                area == (LovePlusSpotAreaRules.Area((uint)background) == 5 ? LovePlusCallingNameKissCounters.Increment(beforeArea) : beforeArea) && kind == beforeKind,
                "Scheduled kind0 kiss did not publish the original ordered name counters.");
            Require(persistent.Progression.PlayerActive.DailyFlags == (beforeDailyFlags | 1u) &&
                persistent.Progression.PlayerActive.DailyBonus == ((beforeDailyFlags & 1u) == 0 ?
                    Math.Min(20, beforeDailyBonus + 5) : beforeDailyBonus),
                "Kiss daily reward was lost, duplicated or published outside the Active transaction.");
            var savedProgression = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression);
            var saved = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
            Require(persistent.TryLoad() && saved == JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) &&
                !persistent.HasScheduledEventCheckpoint && persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                "Published scheduled state changed on readback.");
            Require(savedProgression == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                persistent.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression),
                "Published Active or appearance progression changed on readback.");
            Call("RecreateStoryModeSession");
            Require(!Get<LovePlusStoryModeSession>("storyModeSession").TryBeginDueLoverAction(Clock,
                (state, day, slot, time) => throw new InvalidOperationException("Completed action rerolled."), out _, out _),
                "Completed original scheduled action replayed.");
        }

        private static void VerifyQualityRefresh(LovePlusPersistentSession persistent, LovePlusRenewalTutorialKissSession current)
        {
            var settings = Get<LovePlusGameSettingsState>("gameSettings");
            var original = (settings.UseHighDefinitionBackgrounds, settings.UseHighDefinitionCg);
            var snapshot = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
            var kissSnapshot = JsonConvert.SerializeObject(current);
            var backdrop = Get<LovePlusBackgroundPresentationController>("backgroundPresentation").Current;
            try
            {
                foreach (var enabled in new[] { false, true })
                {
                    settings.UseHighDefinitionBackgrounds = settings.UseHighDefinitionCg = enabled;
                    Call("ApplyGameSettings");
                    Require(ReferenceEquals(Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss"), current) &&
                        JsonConvert.SerializeObject(current) == kissSnapshot &&
                        JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) == snapshot &&
                        ReferenceEquals(Get<LovePlusBackgroundPresentationController>("backgroundPresentation").Current, backdrop),
                        "Live quality refresh changed the scene owner, player state, background or kiss result.");
                    qualitySwitches++;
                }
            }
            finally
            {
                settings.UseHighDefinitionBackgrounds = original.Item1;
                settings.UseHighDefinitionCg = original.Item2;
                Call("ApplyGameSettings");
            }
        }

        private static void DriveKiss(UnityRenewalSkinshipInput input, LovePlusRenewalTutorialKissSession value)
        {
            if (input == null || !input.Active) return;
            input.SetEditorSamples(true);
            if (value.NativeState == 1 && lastKissState != 1) kissSeconds = 0;
            lastKissState = value.NativeState;
            if (value.AcceptingInput && !(bool)typeof(LovePlusDemoBootstrap).GetProperty("LoverRenewalVoiceBusy", Private).GetValue(demo))
                kissSeconds += Time.unscaledDeltaTime;
            byte region = new byte[] { 1, 10, 11, 3, 3 }[value.Cue];
            var press = value.AcceptingInput && kissSeconds >= (value.Cue == 4 ? 2.6 : 4.6) && (value.Cue == 4 || !held);
            var point = lastPoint;
            if (press && !TryFindPoint(input, region, out point))
                press = TryFindPoint(input, region == 1 ? (byte)2 : region == 10 ? (byte)12 : region == 11 ? (byte)13 : (byte)4, out point);
            input.FeedEditorSample(press, !press && held, point);
            held = press; lastPoint = point;
        }

        private static bool TryFindPoint(UnityRenewalSkinshipInput input, byte region, out Vector2 result)
        {
            if (!positions.TryGetValue(region, out var cached)) positions[region] = cached = new List<Vector2>();
            foreach (var point in cached) if (input.ResolveEditorRegion(point) == region) { result = point; return true; }
            var rect = Get<Camera>("worldCamera").pixelRect;
            for (var y = rect.yMin + 4; y < rect.yMax; y += 8)
            for (var x = rect.xMin + 4; x < rect.xMax; x += 8)
            {
                var point = new Vector2(x, y);
                if (input.ResolveEditorRegion(point) != region) continue;
                if (cached.Count == 32) cached.RemoveAt(0);
                cached.Add(point); result = point; return true;
            }
            result = lastPoint; return false;
        }

        private static void OnLog(string message, string stack, LogType kind)
        { if (failure == null && (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert)) failure = message + "\n" + stack; }
        private static T Get<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, Private).GetValue(demo);
        private static void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(demo, value);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethods(Private)
            .Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(demo, args);
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static void Finish()
        { if (stopping) return; stopping = true; EditorApplication.update -= Tick; EditorApplication.isPlaying = false; }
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
