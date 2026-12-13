using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace LovePlus.Demo.Editor
{
    /// <summary>Real gallery navigation, independent VM, completion/cancel/fault and save isolation.</summary>
    public static class LovePlusDreamGalleryPlaybackSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int NavigationStage = 3;
        private const int ConfirmStage = 4;
        private static LovePlusEventGalleryUi launcherOwner;
        private static Action<LovePlusDreamGalleryEntry> originalLauncher;
        private static string oldSaveRoot, output, failure, beforeState;
        private static bool oldStartup, oldOptionsEnabled, stopping, expectedFault;
        private static EnterPlayModeOptions oldOptions;
        private static LovePlusDemoBootstrap host;
        private static LovePlusDreamGalleryPlayback playback;
        private static LovePlusDreamGalleryEntry entry;
        private static long beforeRevision;
        private static int stage, caseIndex, lines, inputReadyFrame, pausedSpeechPolls, textAttempt, swipeStep;
        private static double deadline, nextInput;
        private static bool completed, heardVoice, capturedSpeech;
        private static UnityScenarioPresentationSink nameSink;
        private static Func<uint, uint?> retiredNameResolver;
        private static uint? lastVoiceStart;
        private static readonly List<object> resolvedNames = new List<object>();
        private static readonly List<object> nameKindCalls = new List<object>();
        private static readonly HashSet<uint> namedVoices = new HashSet<uint>();
        private static readonly HashSet<uint> namedSamples = new HashSet<uint>();
        private static string[] caseEntries;
        private static DreamPlaybackInputFixture input;
        private static object observedChoice;
        private static int choiceReadyFrame;
        private static Camera portraitCamera;
        private static RenderTexture portraitTarget;
        private static bool capturedHint, capturedLandscapeSubtitle, capturedLandscapeChoice;
        private static bool landscapePreview;
        private const string DefaultSlotPreference = "LovePlus.FileSelect.LastSelectedSlot";
        private static int? previousDefaultSlot;
        private static bool capturedMultiline, capturedEffect;
        private static double touchReadyAt;
        private static float playbackStartedAt, firstDialogueSeconds, revealSeconds;
        private static int CaseMode => landscapePreview ? 0 : caseIndex % 3;
        private static readonly List<object> Results = new List<object>();

        // Do not pass -quit: exits after its PlayMode lifecycle.
        public static void RunFromCommandLine()
        {
            if (!File.Exists(Path.Combine(LovePlusExternalContentRoot.DefaultPath, "catalog.json")))
                throw new InvalidOperationException("Set LOVEPLUS_EXTERNAL_CONTENT_ROOT to complete staged content.");
            var previewOutput = Environment.GetEnvironmentVariable("LOVEPLUS_DREAM_LANDSCAPE_PREVIEW");
            landscapePreview = !string.IsNullOrEmpty(previewOutput);
            output = Path.GetFullPath(landscapePreview ? previewOutput :
                "build/dream-gallery-playback/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            oldStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            //Production preparation needs frame callbacks; synchronous Awake cannot drain it.
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            caseEntries = LovePlusDreamGalleryCatalog.LoadResource().AllEntries
                .SelectMany(item => Enumerable.Repeat(item.Id, landscapePreview ? 1 : 3)).ToArray();
            var filter = Environment.GetEnvironmentVariable("LOVEPLUS_DREAM_SMOKE_ENTRY");
            if (!string.IsNullOrEmpty(filter))
            {
                var requested = new HashSet<string>(filter.Split(',').Select(id => id.Trim()));
                Require(requested.All(id => caseEntries.Contains(id)), "every requested entry exists");
                caseEntries = caseEntries.Where(requested.Contains).ToArray();
            }
            Require(caseEntries.Length > 0, "requested entry exists");
            Results.Clear();
            if (landscapePreview)
            {
                previousDefaultSlot = PlayerPrefs.HasKey(DefaultSlotPreference) ? PlayerPrefs.GetInt(DefaultSlotPreference) : (int?)null;
                PlayerPrefs.SetInt(DefaultSlotPreference, 1);
            }
            portraitCamera = null; portraitTarget = null;
            host = null; stage = caseIndex = 0; stopping = false; failure = null;
            launcherOwner = null; originalLauncher = null;
            EditorApplication.playModeStateChanged += StateChanged;
            Application.logMessageReceived += ObserveLog;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            { deadline = EditorApplication.timeSinceStartup + 300; EditorApplication.update += Tick; }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                Application.logMessageReceived -= ObserveLog;
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldSaveRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = oldStartup;
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                if (landscapePreview)
                {
                    if (previousDefaultSlot.HasValue) PlayerPrefs.SetInt(DefaultSlotPreference, previousDefaultSlot.Value);
                    else PlayerPrefs.DeleteKey(DefaultSlotPreference);
                }
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(
                    new { passed = failure == null, failure, cases = Results }, Formatting.Indented));
                if (failure == null) Debug.Log("LOVEPLUS_DREAM_GALLERY_PLAYBACK_OK: " + output);
                else Debug.LogError("LOVEPLUS_DREAM_GALLERY_PLAYBACK_FAILED: " + failure);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                Require(failure == null, failure);
                Require(EditorApplication.timeSinceStartup < deadline, "timeout stage=" + stage + " case=" + caseIndex +
                    " ticket=" + playback?.Runtime?.PendingTicket);
                if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || !Get<bool>(host, "demoInitialized")) return;
                if (Get<bool>(host, "titleSettingsTransitionBusy")) return;
                if (stage == 0) { BeginCase(); return; }
                var ui = Get<LovePlusEventGalleryUi>(host, "eventGalleryUi");
                if (stage == NavigationStage) { ContinueNavigation(ui); return; }
                if (stage == ConfirmStage)
                    throw new InvalidOperationException("Title confirmation finished without launching the actual Dream player.");
                CheckSave();
                if (stage == 2)
                {
                    Require(ui.IsVisible && ui.CurrentPage == LovePlusEventGalleryUi.Page.DreamGrid &&
                        ui.DreamGirl == entry.Girl && ui.DreamPageIndex == entry.Index / 9 && ui.SelectedDreamEntry?.Id == entry.Id,
                        "return restores girl, page and selected entry");
                    Require(Get<LovePlusDreamGalleryPlayback>(host, "dreamGalleryPlayback") == null,
                        "host releases dream playback");
                    Results.Add(new { caseIndex, mode = CaseMode, entry.Id, entry.Title, lines, heardVoice, completed, firstDialogueSeconds, revealSeconds, saveUnchanged = true, names = resolvedNames.ToArray(), nameSamples = namedSamples.ToArray(), kindCalls = nameKindCalls.ToArray() });
                    File.WriteAllText(Path.Combine(output, "progress.json"), JsonConvert.SerializeObject(Results, Formatting.Indented));
                    Debug.Log("LOVEPLUS_DREAM_GALLERY_CASE_OK: " + entry.Id + " mode=" + CaseMode);
                    if (++caseIndex == caseEntries.Length) { Finish(); return; }
                    stage = 0; return;
                }
                if (playback == null || !playback.IsPlaying)
                {
                    Require(CaseMode != 0 || (completed && lines > 0 && heardVoice),
                        "complete dream displays original dialogue and plays voice: entry=" + entry.Id +
                        " completed=" + completed + " lines=" + lines + " heard=" + heardVoice +
                        " names=" + resolvedNames.Count + " samples=" + namedSamples.Count +
                        " outcome=" + playback?.Outcome + " error=" + playback?.Runtime?.Error);
                    if (CaseMode == 0)
                    {
                        input.AssertExpectedState(playback.Session);
                        //a042/8 issues its only name during Play, before this
                        //host can subscribe. Keep that startup case, and use
                        //a086/3's later authored cue for Nene's event receipt.
                        if (new[] { "dream:0:0", "dream:0:18", "dream:1:13", "dream:2:13" }.Contains(entry.Id))
                            Require(resolvedNames.Count > 0 && namedSamples.Count > 0, "Authored Dream name voice did not play samples.");
                        if (entry.Id == "dream:0:18") Require(nameKindCalls.Count == 2, "Authored Dream native104 switches were not executed.");
                    }
                    try { retiredNameResolver(0xffff0000); throw new Exception("Retired Dream name resolver remained active."); }
                    catch (InvalidOperationException) { }
                    if (CaseMode == 0 && entry.Id == "dream:0:0")
                        Require(capturedHint, "wedding displayed original nonblocking HINT");
                    if (landscapePreview && CaseMode == 0 && entry.Id == "dream:0:17")
                        Require(capturedHint, "halfwidth HINT stays in the gesture UI");
                    if (CaseMode == 2) Require(playback.Outcome == LovePlusDreamPlaybackOutcome.Faulted,
                        "actual VM fault reaches playback fault callback");
                    stage = 2; return;
                }
                if (Time.frameCount < inputReadyFrame) return;
                Require(!playback.GetComponentsInChildren<Button>(true).Any(button => button.name == "Dream Back"),
                    "fullscreen dream has no top Back button");
                if (firstDialogueSeconds < 0 && playback.Runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                    firstDialogueSeconds = Time.realtimeSinceStartup - playbackStartedAt;
                if (revealSeconds < 0 && playback.Presentation.FadeCoverAlpha < .99f)
                    revealSeconds = Time.realtimeSinceStartup - playbackStartedAt;
                if (!capturedHint && CaseMode == 0 && (landscapePreview || entry.Id == "dream:0:0") &&
                    Get<GameObject>(playback, "gestureControls").activeSelf)
                {
                    var text = Get<Text>(playback, "gestureStatus").text;
                    if (entry.Id == "dream:0:0")
                    {
                        Require(text.Contains("婚纱") || text.Contains("嘴唇"), "authored wedding HINT body");
                        Require(playback.Presentation.HintVisible, "original hand accompanies wedding HINT");
                    }
                    if (entry.Id == "dream:0:4" ? text.Contains("防身警报器") :
                        entry.Id != "dream:0:17" || text.Contains("脸") || text.Contains("蝴蝶结"))
                    {
                        Require(!Get<LovePlusDreamDialogueUi>(playback, "gameDialogue").IsVisible,
                            "HINT is not a blocking dialogue");
                        Capture("case-" + caseIndex + "-hint");
                        capturedHint = true;
                    }
                }
                if (landscapePreview && CaseMode == 0 && !capturedEffect && entry.Id == "dream:0:12" &&
                    playback.Presentation.FadeCoverAlpha < .01f && HasVisibleFirefly(playback.Presentation.NativeContent))
                {
                    Capture("case-" + caseIndex + "-fireflies");
                    capturedEffect = true;
                }
                Require(CaseMode == 2 || playback.Runtime.Status != ScenarioRuntimeStatus.Faulted, "dream VM fault: " + playback.Runtime.Error);
                Require(!ReferenceEquals(playback.Runtime.GameState,
                    Get<LovePlusPersistentSession>(host, "persistentSession").ScenarioState), "independent replay state");
                Require(!(bool)Call("TrySavePersistentSession", "dream-smoke"), "autosave blocked during replay");
                //The queue owns its playback sources; the serialized source is
                //only a template and need not be the currently sounding one.
                heardVoice |= nameSink.ActiveVoiceSource?.isPlaying == true;
                if (lastVoiceStart.HasValue && namedVoices.Contains(lastVoiceStart.Value) &&
                    nameSink.ActiveVoiceSource?.isPlaying == true && nameSink.ActiveVoiceSource.timeSamples > 0)
                    namedSamples.Add(lastVoiceStart.Value);
                if (CaseMode == 1 && playback.Runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                { playback.Cancel(); return; }
                if (EditorApplication.timeSinceStartup < nextInput) return;
                nextInput = EditorApplication.timeSinceStartup + .06;
                if (playback.Runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue &&
                    Get<Button>(playback, "advance").IsInteractable())
                {
                    var subtitle = Get<Text>(playback, "subtitle");
                    Require(!subtitle.text.Contains("▲主人公＊▲"), "dream dialogue resolves the saved player name");
                    var waitingForAdvance = false;
                    if (landscapePreview)
                    {
                        var presenter = Get<LovePlusDreamDialogueUi>(playback, "gameDialogue").Presenter;
                        waitingForAdvance = Get<bool>(presenter, "scenarioLineReadyForAdvance");
                        Require(Get<bool>(subtitle, "cursorVisible") == waitingForAdvance,
                            "the inline cursor appears after typing");
                        if (CaseMode == 0 && playback.Presentation.FadeCoverAlpha < .01f &&
                            waitingForAdvance)
                        {
                            Require(!subtitle.text.Contains("●"), "dream dialogue resolves its first-person marker");
                            if (!capturedLandscapeSubtitle && subtitle.cachedTextGenerator.characterCountVisible >= 16)
                            {
                                Capture("case-" + caseIndex + "-subtitle");
                                capturedLandscapeSubtitle = true;
                            }
                            if (!capturedMultiline && subtitle.cachedTextGenerator.lineCount > 1)
                            {
                                Capture("case-" + caseIndex + "-multiline");
                                capturedMultiline = true;
                            }
                        }
                    }
                    else if (lines == 1 && CaseMode == 0) Capture("case-" + caseIndex + "-dialogue");
                    lines++; ClickDream("Dream Dialogue");
                    if (waitingForAdvance)
                        Require(!Get<bool>(subtitle, "cursorVisible"),
                            "advancing clears the preceding subtitle and its cursor");
                }
                if (playback.Runtime.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                {
                    // Advancing dialogue can create choices in this very tick.
                    // Let Unity register and render their Graphics before the
                    // same strict screen-raycast assertion used for all buttons.
                    if (!ReferenceEquals(observedChoice, playback.Runtime.PendingTicket))
                    {
                        observedChoice = playback.Runtime.PendingTicket;
                        choiceReadyFrame = Time.frameCount + 2;
                    }
                    if (Time.frameCount < choiceReadyFrame) return;
                    if (landscapePreview && !capturedLandscapeChoice && CaseMode == 0)
                    {
                        Capture("case-" + caseIndex + "-choice");
                        capturedLandscapeChoice = true;
                    }
                    ClickDream("Scenario Choice 1");
                }
                if (playback.IsWaitingForText)
                {
                    if (textAttempt != playback.Session.TextInputAttempt)
                    {
                        textAttempt = playback.Session.TextInputAttempt;
                        if (!capturedSpeech) Capture("case-" + caseIndex + "-text");
                        capturedSpeech = true;
                        pausedSpeechPolls = playback.Session.SpeechPollsRemaining;
                        nextInput = EditorApplication.timeSinceStartup + .75;
                        return;
                    }
                    Require(playback.Session.SpeechPollsRemaining == pausedSpeechPolls,
                        "reading text choices does not consume native input polls");
                    var prompt = LovePlusDreamTextInput.GetPrompt(playback.Session);
                    var reply = input.GetPreferredReplyIndex(playback.Session, prompt);
                    var scroll = Get<LovePlusDreamDialogueUi>(playback, "gameDialogue").ChoiceScroll;
                    var button = scroll.content.GetComponentsInChildren<Button>().Single(item => item.name == "Scenario Choice " + (reply + 1));
                    var rect = (RectTransform)button.transform;
                    scroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(-rect.anchoredPosition.y,
                        0, Mathf.Max(0, scroll.content.rect.height - scroll.viewport.rect.height)));
                    ClickDream("Scenario Choice " + (reply + 1));
                    Require(!playback.IsWaitingForText, "pointer answer closes text controls");
                }
                if (playback.Presentation.NativeBeardRequested)
                {
                    if (swipeStep % 3 == 0) PointerStage("BeginPointer", new Vector2(168, -31));
                    else if (swipeStep % 3 == 1) PointerStage("MovePointer", new Vector2(285, -50));
                    else PointerStage("EndPointer", new Vector2(285, -50));
                    swipeStep++;
                }
                else if (playback.Presentation.NativeSwipeRequested)
                {
                    if (swipeStep % 3 == 0) PointerStage("BeginPointer", new Vector2(-80, 0));
                    else if (swipeStep % 3 == 1) PointerStage("MovePointer", new Vector2(80, 0));
                    else PointerStage("EndPointer", new Vector2(80, 0));
                    swipeStep++;
                }
                else swipeStep = 0;
                input.Tick(playback.Session, Time.frameCount);


            }
            catch (Exception exception) { failure = exception.ToString(); Finish(); }
        }

        private static void BeginCase()
        {
            if (portraitCamera == null)
            {
                if (landscapePreview)
                {
                    var session = Get<LovePlusPersistentSession>(host, "persistentSession");
                    var saved = LovePlusSaveCodec.Capture(session.Progression, session.ScenarioState,
                        session.Revision, storyMode: session.StoryMode);
                    saved.story_mode.profile.family_name = "北条";
                    saved.story_mode.profile.given_name = "新一";
                    new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save("save02", saved);
                }
                portraitTarget = new RenderTexture(720, 1592, 24);
                portraitCamera = new GameObject("Dream Portrait Viewport", typeof(Camera)).GetComponent<Camera>();
                portraitCamera.enabled = false;
                portraitCamera.targetTexture = portraitTarget;
                portraitCamera.transform.position = new Vector3(0, 0, -10);
                var canvas = Get<Canvas>(host, "canvas");
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = portraitCamera;
                canvas.planeDistance = 1;
                typeof(CanvasScaler).GetMethod("Handle", Private).Invoke(canvas.GetComponent<CanvasScaler>(), null);
                Canvas.ForceUpdateCanvases();
                portraitCamera.Render();
                Get<LovePlusGameSettingsState>(host, "gameSettings").DebugUnlockAllGallery = true;
            }
            capturedHint = capturedLandscapeSubtitle = capturedLandscapeChoice = false;
            capturedMultiline = capturedEffect = false;
            touchReadyAt = 0;
            entry = LovePlusDreamGalleryCatalog.LoadResource().RequireEntry(caseEntries[caseIndex]);
            expectedFault = CaseMode == 2;
            Call("DispatchTitleSelection", new LovePlusTitleDispatch(2, 0x16, false));
            playback = null;
            stage = NavigationStage;
        }

        private static void ContinueNavigation(LovePlusEventGalleryUi ui)
        {
            Require(ui != null && ui.IsVisible, "actual Title dispatch shows the Gallery overlay");
            var progress = Get<LovePlusDreamGalleryProgress>(host, "dreamGalleryProgress");
            switch (ui.CurrentPage)
            {
                case LovePlusEventGalleryUi.Page.Home:
                    if (CaseMode == 1) progress.ObserveHistoryId(entry.UnlockHistoryId);
                    Click(ui, "插画画廊");
                    return;
                case LovePlusEventGalleryUi.Page.Illustrations:
                    Click(ui, "梦境画廊");
                    return;
                case LovePlusEventGalleryUi.Page.DreamGirls:
                    Click(ui, "Gallery Girl " + entry.Girl);
                    return;
                case LovePlusEventGalleryUi.Page.DreamGrid:
                    Require(ui.DreamGirl == entry.Girl, "actual Gallery navigation keeps the selected heroine");
                    if (ui.DreamPageIndex != entry.Index / 9)
                    {
                        ui.ChangeDreamPage(entry.Index / 9 - ui.DreamPageIndex);
                        return;
                    }
                    break;
                default:
                    throw new InvalidOperationException("Unexpected Dream navigation page " + ui.CurrentPage);
            }
            Click(ui, "Dream Cell " + entry.Index % 9);
            Require(ui.SelectedDreamEntry?.Id == entry.Id, "actual grid selects the requested original Dream entry");
            Require(!LovePlusDreamSession.SupportsToken(ulong.MaxValue), "unknown dream is rejected");
            if (CaseMode == 1) Require(progress.IsNew(entry), "selection keeps NEW");
            var persistent = Get<LovePlusPersistentSession>(host, "persistentSession");
            beforeState = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                persistent.ScenarioState, persistent.Revision, DateTimeOffset.UnixEpoch, storyMode: persistent.StoryMode));
            beforeRevision = persistent.Revision;
            if (nameSink != null) { nameSink.NameVoiceResolved -= ObserveName; nameSink.VoiceStarted -= ObserveNameStart; }
            resolvedNames.Clear(); nameKindCalls.Clear(); namedVoices.Clear(); namedSamples.Clear(); lastVoiceStart = null;
            // Observe immediately after the real Bootstrap player callback,
            // before its next Update can execute commands. This is the same
            // observation boundary as the former synchronous confirmation.
            launcherOwner = ui;
            originalLauncher = Get<Action<LovePlusDreamGalleryEntry>>(ui, "playDream");
            var actualLauncher = originalLauncher;
            typeof(LovePlusEventGalleryUi).GetField("playDream", Private).SetValue(ui,
                (Action<LovePlusDreamGalleryEntry>)(chosen =>
                {
                    RestoreLauncher();
                    try
                    {
                        actualLauncher(chosen);
                        ObservePlaybackStarted(ui, progress);
                    }
                    catch (Exception error) { failure = error.ToString(); }
                }));
            stage = ConfirmStage;
            Click(ui, "Gallery OK");
            Require(!Get<bool>(host, "titleSettingsTransitionBusy") && playback != null,
                "Dream confirmation launches directly without a Title strip/list close");
        }

        private static void ObservePlaybackStarted(LovePlusEventGalleryUi ui, LovePlusDreamGalleryProgress progress)
        {
            playback = Get<LovePlusDreamGalleryPlayback>(host, "dreamGalleryPlayback");
            playbackStartedAt = Time.realtimeSinceStartup; firstDialogueSeconds = revealSeconds = -1;
            Require(playback != null && playback.IsPlaying && !ui.IsVisible, "gallery OK starts a real dream");
            if (landscapePreview)
            {
                var names = Get<LovePlusDialogueTextResolver>(playback, "textResolver");
                Require(names.Resolve("○○○○○○○○", false).Text == "北条" &&
                    names.Resolve("▲名前▲", false).Text == "新一", "replay names use the remembered slot");
                var pronoun = names.Resolve("●", false);
                Require(pronoun.IsFullyResolved && pronoun.Text == LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x201, 0),
                    "dream initializes its first-person slot from the original table");
            }
            var actualClosed = Get<Action<string>>(playback, "closed");
            typeof(LovePlusDreamGalleryPlayback).GetField("closed", Private).SetValue(playback, (Action<string>)(error =>
            {
                actualClosed(error);
                Require(!Get<bool>(host, "titleSettingsTransitionBusy") && ui.IsVisible &&
                    ui.CurrentPage == LovePlusEventGalleryUi.Page.DreamGrid,
                    "Dream completion/cancel/fault restores the grid in the close callback without Title scaling");
            }));
            nameSink = Get<UnityScenarioPresentationSink>(playback, "dialogue");
            retiredNameResolver = nameSink.SpecialVoiceResolver;
            nameSink.NameVoiceResolved += ObserveName; nameSink.VoiceStarted += ObserveNameStart;
            inputReadyFrame = Time.frameCount + 2;
            Require(!progress.IsNew(entry), "successful start clears NEW for an unlocked entry");
            if (caseIndex == 0) Require(!progress.IsUnlocked(entry), "debug playback never unlocks a dream");
            if (caseIndex == 0) VerifyFailedPreparation();
            completed = false; swipeStep = 0; textAttempt = -1; lines = 0; heardVoice = capturedSpeech = false;
            observedChoice = null;
            playback.Runtime.ExecutionCompleted += (_, __) => completed = true;
            input = new DreamPlaybackInputFixture(driveText: false);
            playback.Runtime.NativeCommandStarted += context =>
            {
                if (CaseMode == 2) throw new InvalidOperationException("Injected expected dream command failure");
                var waitingOnPreviewHint = landscapePreview && (entry.Id == "dream:0:4" || entry.Id == "dream:0:17") &&
                    Get<List<string>>(playback, "hints").Any(hint => entry.Id == "dream:0:4"
                        ? hint.Contains("防身警报器") : hint.Contains("脸") || hint.Contains("蝴蝶结"));
                if ((entry.Id == "dream:0:0" || waitingOnPreviewHint) && context.Operation.function_id == 448 && !capturedHint)
                {
                    if (touchReadyAt == 0) touchReadyAt = EditorApplication.timeSinceStartup + 1.4;
                    if (EditorApplication.timeSinceStartup < touchReadyAt) return;
                }
                input.OnNativeCommandStarting(context, playback.Session);
            };
            playback.Runtime.NativeCommandExecuted += (context, result) =>
            {
                input.OnNativeCommandExecuted(context, result);
                if (context.Operation.function_id == 104)
                    nameKindCalls.Add(new { arguments = context.Arguments.ToArray(),
                        processKind = context.Runtime.CallingNameVoice.ProcessKind });
            };
            deadline = EditorApplication.timeSinceStartup + 300;
            nextInput = 0;
            stage = 1;
        }

        private static void RestoreLauncher()
        {
            if (launcherOwner != null && originalLauncher != null)
                typeof(LovePlusEventGalleryUi).GetField("playDream", Private).SetValue(launcherOwner, originalLauncher);
            launcherOwner = null;
            originalLauncher = null;
        }

        private static void PointerStage(string method, Vector2 native)
        {
            var rect = playback.Presentation.NativeContent;
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var point = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(native));
            typeof(LovePlusDreamGalleryPlayback).GetMethod(method, Private).Invoke(playback,
                method == "BeginPointer" ? new object[] { point, -1 } : new object[] { point });
        }

        private static bool HasVisibleFirefly(RectTransform native)
        {
            foreach (var image in native.GetComponentsInChildren<Image>())
            {
                if (!image.name.StartsWith("Pic_Firefly", StringComparison.Ordinal) || image.color.a < .5f ||
                    !image.material.HasProperty("_UseTexturePalette") || image.material.GetFloat("_UseTexturePalette") < .5f) continue;
                var point = native.InverseTransformPoint(image.rectTransform.position);
                if (Mathf.Abs(point.x) < 290 && Mathf.Abs(point.y) < 125) return true;
            }
            return false;
        }

        private static Button RequireDreamHit(string name, out PointerEventData pointer)
        {
            Canvas.ForceUpdateCanvases();
            portraitCamera?.Render();
            // Captures temporarily resize the root Canvas. Restore the same
            // viewport fit that the playback Update applies before real input.
            playback.SendMessage("Fit");
            Canvas.ForceUpdateCanvases();
            var button = playback.GetComponentsInChildren<Button>().Single(candidate => candidate.name == name);
            var rect = (RectTransform)button.transform;
            var canvas = button.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
            pointer = new PointerEventData(EventSystem.current) { position = position, button = PointerEventData.InputButton.Left };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Require(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button,
                "screen pointer must hit " + name + "; actual=" + string.Join(",", hits.Select(hit => hit.gameObject.name)) +
                "; position=" + position + "; scale=" + rect.lossyScale + "; depth=" + button.targetGraphic.depth);
            pointer.pointerCurrentRaycast = hits[0];
            return button;
        }

        private static void ClickDream(string name)
        {
            var button = RequireDreamHit(name, out var pointer);
            Require(button.IsInteractable(), "pointer target is interactable: " + name);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }

        private static void ObserveName(uint selector, uint? resolved)
        {
            resolvedNames.Add(new { selector, resolved });
            if (resolved.HasValue) namedVoices.Add(resolved.Value);
            nextInput = Math.Max(nextInput, EditorApplication.timeSinceStartup + .4);
        }
        private static void ObserveNameStart(uint selector) => lastVoiceStart = selector;

        private static void VerifyFailedPreparation()
        {
            var probe = new GameObject("Missing Dream Voice Probe", typeof(RectTransform));
            try
            {
                var candidate = probe.AddComponent<LovePlusDreamGalleryPlayback>();
                var progress = new LovePlusDreamGalleryProgress(LovePlusDreamGalleryCatalog.LoadResource());
                progress.ObserveHistoryId(entry.UnlockHistoryId);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(
                    Get<LovePlusContentScanResult>(host, "scriptBankScan"),
                    Get<LovePlusScenarioPlayerCatalogDocument>(host, "scriptBankCatalog"), entry.Token);
                bool started = false, rejected = false;
                try
                {
                    candidate.Play(entry, loaded, null, null, _ => null, null,
                        () => { started = true; progress.MarkRead(entry); }, _ => { });
                }
                catch (InvalidOperationException error) { rejected = error.Message.Contains("voice"); }
                Require(rejected && !started && !candidate.IsPlaying && progress.IsNew(entry),
                    "missing required voice fails before startup and preserves NEW");
            }
            finally { UnityEngine.Object.DestroyImmediate(probe); }
        }

        private static void Capture(string name)
        {
            var canvas = Get<Canvas>(host, "canvas");
            var oldMode = canvas.renderMode;
            var oldCamera = canvas.worldCamera;
            var oldPlane = canvas.planeDistance;
            var oldTarget = RenderTexture.active;
            var width = landscapePreview ? 1592 : 720;
            var height = landscapePreview ? 720 : 1592;
            var target = new RenderTexture(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            var cameraHost = new GameObject("Dream Capture", typeof(Camera));
            var camera = cameraHost.GetComponent<Camera>();
            camera.enabled = false;
            camera.targetTexture = target;
            camera.transform.position = new Vector3(0, 0, -10);
            try
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                typeof(CanvasScaler).GetMethod("Handle", Private).Invoke(canvas.GetComponent<CanvasScaler>(), null);
                Canvas.ForceUpdateCanvases();
                playback.SendMessage("Fit");
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldPlane;
                typeof(CanvasScaler).GetMethod("Handle", Private).Invoke(canvas.GetComponent<CanvasScaler>(), null);
                Canvas.ForceUpdateCanvases();
                playback.SendMessage("Fit");
                Canvas.ForceUpdateCanvases();
                RenderTexture.active = oldTarget; camera.targetTexture = null; target.Release();
                UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static void CheckSave()
        {
            var persistent = Get<LovePlusPersistentSession>(host, "persistentSession");
            Require(persistent.Revision == beforeRevision, "no save revision changes");
            Require(JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                persistent.ScenarioState, persistent.Revision, DateTimeOffset.UnixEpoch, storyMode: persistent.StoryMode)) == beforeState,
                "all main save fields remain unchanged");
        }

        private static void ObserveLog(string message, string trace, LogType type)
        {
            if (!expectedFault && (message.StartsWith("LOVEPLUS_DREAM_GALLERY_PLAY_FAILED:", StringComparison.Ordinal) ||
                message.StartsWith("LOVEPLUS_DREAM_GALLERY_FAULT:", StringComparison.Ordinal))) failure = message + trace;
        }
        private static void Click(LovePlusEventGalleryUi ui, string name)
        {
            var button = ui.GetComponentsInChildren<Transform>().Single(node => node.name == name).GetComponentInChildren<Button>();
            Require(button != null && button.IsInteractable(), "clickable " + name);
            button.onClick.Invoke();
        }
        private static object Call(string method, params object[] args) =>
            typeof(LovePlusDemoBootstrap).GetMethod(method, Private).Invoke(host, args);
        private static T Get<T>(object value, string field) => (T)value.GetType().GetField(field, Private).GetValue(value);
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException("Dream gallery playback: " + message); }
        private static void Finish()
        {
            if (stopping) return;
            stopping = true;
            RestoreLauncher();
            EditorApplication.update -= Tick;
            if (portraitCamera != null) { portraitCamera.targetTexture = null; UnityEngine.Object.Destroy(portraitCamera.gameObject); }
            if (portraitTarget != null) { portraitTarget.Release(); UnityEngine.Object.Destroy(portraitTarget); }
            EditorApplication.isPlaying = false;
        }
    }
}
