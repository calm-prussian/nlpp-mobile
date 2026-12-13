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
    public static class LovePlusFriendProgressDebugSmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static string Evidence => Path.GetFullPath("build/friend-nene-route-investigation/evidence/day30-lock-save/save01.json");
        private static string RoomEvidence => FirstExisting(
            "build/friend-nene-route-investigation/evidence/day100-night-backup/save01.json",
            "build/cleanup-retained-20261121/ability-fix-install-20261022/saves-before/save01.json");
        private static string DialogueEvidence => FirstExisting(
            "build/friend-graduation-investigation/evidence/normal-scheduled-save.json");
        private static string LoverRoomEvidence => FirstExisting(
            "Builds/DevPipeline/1.0.387-code400/phone-saves-backup/save03.json",
            "build/calling-date-ui/20261025-104922/saves/save01.json");

        private static string FirstExisting(params string[] paths) =>
            paths.Select(Path.GetFullPath).FirstOrDefault(File.Exists);

        private static LovePlusLoadedSave LoadOrSynthesizeEvidence()
        {
            if (File.Exists(Evidence))
                return LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(Evidence)));
            var progression = new LovePlusProgressionState(day: 29);
            var state = new ScenarioGameState();
            state.WriteBitFlag(0x81000000u, 1);
            state.WriteBitFlag(0x81000008u, 1);
            progression.Relationship(2).SetNativeCandidateScores(60, 0);
            var story = new LovePlusStoryModeState();
            return LovePlusSaveCodec.Restore(
                LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UtcNow, story));
        }

        private static LovePlusSaveDocument LoadOrSynthesizeHostSave(bool forDialogue)
        {
            var source = forDialogue ? DialogueEvidence : RoomEvidence;
            if (!string.IsNullOrEmpty(source))
                return LovePlusSaveCodec.Deserialize(File.ReadAllText(source));
            var baseSave = !string.IsNullOrEmpty(RoomEvidence)
                ? LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(RoomEvidence)))
                : LoadOrSynthesizeEvidence();
            var save = LovePlusSaveCodec.Capture(baseSave.Progression, baseSave.ScenarioState,
                baseSave.Revision, DateTimeOffset.UtcNow, baseSave.StoryMode);
            if (!forDialogue && save.story_mode != null)
            {
                save.story_mode.phase = (int)LovePlusStoryModePhase.Planning;
                save.story_mode.opening_completed = true;
            }
            return save;
        }
        private static string Snapshot(LovePlusPersistentSession p) => JsonConvert.SerializeObject(new
        {
            progression = p.Progression.GetType().GetMethod("CaptureDiagnosticSnapshot", Private).Invoke(p.Progression, null),
            scenario = p.ScenarioState.CaptureSnapshot(),
            story = p.StoryMode.GetType().GetMethod("CaptureSnapshot", Private).Invoke(p.StoryMode, null),
            revision = p.Revision, active = p.Progression.ActiveEventId
        });
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException("Friend progress debug: " + message); }

        public static void RunFromCommandLine()
        {
            var loaded = LoadOrSynthesizeEvidence();
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            string Saved() => LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(loaded.Progression,
                loaded.ScenarioState, 0, DateTimeOffset.UnixEpoch, loaded.StoryMode));
            var before = Saved();
            for (var repeat = 0; repeat < 3; repeat++)
                for (var girl = 0; girl < 3; girl++)
                {
                    var report = new LovePlusFriendProgressDebug(loaded.Progression, loaded.ScenarioState, loaded.StoryMode, database, girl);
                    Need(report.Dreams.Count == 1, "unique dream route for each girl");
                    Need(report.Declarations.All(e => (e.Token & 0xffff) == 0), "ordinary declaration entries");
                    Need(report.Stages.Count == 18, "all 18 stages projected");
                    Need(report.Stages.All(s => s.Events.Count > 0), "every stage 1..18 has formal sbin/object provenance for girl " + girl);
                    Need(report.Stages.Any(s => s.HasDateInvitation), "date invitation stages tagged");
                    Need(report.Stages.Any(s => s.UnlocksEarlyMail) && report.Stages.Any(s => s.UnlocksLateMail), "mail unlock stages tagged");
                    var textReport = report.BuildBugReportText();
                    Need(textReport.Contains("玩家四维能力") && textReport.Contains("女主进度总览"), "plain-text bug report generated");
                    if (girl == 2)
                    {
                        Need(report.Relationship.native_candidate_score == 60 && report.Relationship.affection_cap == 60,
                            "real captured score/cap");
                        Need(report.Anomalies.Any(a => a.Severity == LovePlusFriendProgressSeverity.Warning && a.Title.Contains("上限")),
                            "cap-lock anomaly detected for locked Nene save");
                        Need(report.NextStage.Any(e => e.Token == 0x0100010032040000UL &&
                            e.MinimumScore == 60 && e.Alternatives.SelectMany(p => p).Any(c => c.Label.Contains("周日")) &&
                            e.Alternatives.SelectMany(p => p).Any(c => c.Label.Contains("外出"))), "actual missing stage producer and guards");
                        Need(report.Dates.Any(e => e.MinimumScore == 80) && report.Dates.Any(e => e.MinimumScore == 150),
                            "both invitation thresholds come from STAT");
                    }
                }
            Need(before == Saved(), "repeated diagnostics must preserve complete live save and RNG");
            var queries = new[] { "condition_001ang_adv_00", "condition_002ang_declaration_00", "condition_042ang_dream_friend",
                "condition_050ang_chara_type_event", "condition_001tkn_adv_00", "condition_001kby_adv_00" };
            foreach (var query in queries)
                Need(database.AllPossibleResults(query).Select(r => r.Index).ToHashSet().SetEquals(
                    database.DebugPaths(query).Select(p => p.Result.Index)), "complete roots/alternatives: " + query);
            foreach (var score in new[] { 249, 250 })
            {
                var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(before));
                copy.Progression.Relationship(2).SetNativeCandidateScores(score, 0);
                var report = new LovePlusFriendProgressDebug(copy.Progression, copy.ScenarioState, copy.StoryMode, database, 2);
                Need(report.Dreams.Single().MinimumScore == 250 && report.Dreams.Single().Qualified == (score == 250),
                    "dream boundary uses actual score, not Feeling");
                Need(!report.Declarations.Single().Qualified, "score alone does not bypass after-dream flag");
            }
            Debug.Log("LOVEPLUS_FRIEND_PROGRESS_STATE_OK snapshots=9 closure=6 dream-boundaries=2 live-save-unchanged=1");
        }

        private static LovePlusDemoBootstrap host;
        private static string output, oldRoot, beforeModal, failure;
        private static bool stopping, oldOptionsEnabled;
        private static EnterPlayModeOptions oldOptions;
        private static int stage, caseIndex, frame;
        private static double deadline;
        private static ScenarioRuntimeDriver driver;
        private static ScenarioAsyncTicket ticket;
        private static bool pausedBefore;
        private static readonly List<object> Results = new();

        // Metal graphics, no -quit. Uses only this run's private save store.
        public static void RunHostFromCommandLine()
        {
            RunFromCommandLine();
            output = Path.GetFullPath("build/friend-progress-debug/host-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled; oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            stage = caseIndex = frame = 0; stopping = false; failure = null; host = null; Results.Clear();
            Application.logMessageReceived += Log;
            EditorApplication.playModeStateChanged += PlayState;
            EditorApplication.isPlaying = true;
        }

        private static void PlayState(PlayModeStateChange value)
        {
            if (value == PlayModeStateChange.EnteredPlayMode)
            { deadline = EditorApplication.timeSinceStartup + 300; EditorApplication.update += Tick; }
            if (value != PlayModeStateChange.EnteredEditMode || !stopping) return;
            EditorApplication.playModeStateChanged -= PlayState; Application.logMessageReceived -= Log;
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldRoot);
            EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled; EditorSettings.enterPlayModeOptions = oldOptions;
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            { passed = failure == null, failure, cases = Results, scope = "Real HUD click, modal input, three girls/pages, scroll, live state/RNG and existing VM pause restoration" }, Formatting.Indented));
            Debug.Log("LOVEPLUS_FRIEND_PROGRESS_HOST_" + (failure == null ? "OK" : "FAILED") + ": " + output);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        private static void Tick()
        {
            try
            {
                if (failure != null) { Finish(); return; }
                Need(EditorApplication.timeSinceStartup < deadline, "host timeout stage " + stage);
                if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || !Get<bool>(host, "demoInitialized")) return;
                var persistent = Get<LovePlusPersistentSession>(host, "persistentSession");
                if (stage == 0)
                {
                    Call("StopOriginalScenario", true);
                    var saveFile = LoadOrSynthesizeHostSave(caseIndex == 1);
                    if (caseIndex == 1 && string.IsNullOrEmpty(DialogueEvidence) && saveFile.story_mode != null)
                    {
                        saveFile.story_mode.phase = (int)LovePlusStoryModePhase.Opening;
                        saveFile.story_mode.opening_completed = false;
                    }
                    Get<LovePlusJsonSaveStore>(host, "saveStore").Save(persistent.SlotName, saveFile);
                    Need(persistent.TryLoad(), "captured input loads"); Call("RecreateStoryModeSession");
                    Call("StartOrContinueStory", true, false); stage = 1; return;
                }
                if (stage == 1)
                {
                    var surface = Get<GameObject>(host, caseIndex == 0 ? "roomRoot" : "dialogueRoot");
                    if (!surface.activeInHierarchy || Get<LovePlusStartupSequenceController>(host, "startupSequence").IsLoading) return;
                    driver = Get<ScenarioRuntimeDriver>(host, "scenarioDriver");
                    if (caseIndex == 1 && driver?.Runtime?.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return;
                    var badge = surface.GetComponentsInChildren<LovePlusHudBadgeGraphic>().FirstOrDefault(b => b.GetComponent<Button>() != null);
                    Need(badge != null && badge.GetComponent<Button>().IsInteractable(), "real HUD badge wired");
                    pausedBefore = driver?.IsPaused == true; ticket = driver?.Runtime?.PendingTicket;
                    var point = RectTransformUtility.WorldToScreenPoint(null, badge.rectTransform.position);
                    var hits = new List<RaycastResult>(); var pointer = new PointerEventData(EventSystem.current) { position = point };
                    EventSystem.current.RaycastAll(pointer, hits);
                    Need(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == badge.GetComponent<Button>(), "badge raycast order");
                    ExecuteEvents.Execute(badge.gameObject, pointer, ExecuteEvents.pointerClickHandler);
                    var panel = Get<LovePlusFriendProgressPanel>(host, "friendProgressPanel");
                    Need(panel != null && panel.IsVisible, "click opens actual window");
                    beforeModal = Snapshot(persistent); frame = Time.frameCount; stage = 2; return;
                }
                var view = Get<LovePlusFriendProgressPanel>(host, "friendProgressPanel");
                if (stage == 2)
                {
                    if (Time.frameCount < frame + 15) return;
                    Need(beforeModal == Snapshot(persistent), "opening/idle modal does not change state/RNG/revision");
                    Need(driver == null || driver.IsPaused, "actual VM paused");
                    Need(driver == null || driver.Runtime?.PendingTicket == ticket, "same pending ticket held");
                    if (caseIndex == 1)
                    {
                        var rejected = false;
                        try { LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, persistent.Revision); }
                        catch (InvalidOperationException) { rejected = true; }
                        Need(rejected, "debug inspection must not weaken suspended VM disk-save guard");
                    }
                    var rootCanvas = Get<Canvas>(host, "canvas");
                    var panelRect = (RectTransform)view.transform;
                    Need(view.transform.parent == rootCanvas.transform, "shadow backdrop parented to full-screen canvas, not safeAreaRoot");
                    Need(panelRect.anchorMin == Vector2.zero && panelRect.anchorMax == Vector2.one, "shadow backdrop stretches full screen");
                    Need(view.GetComponent<Canvas>().sortingOrder > rootCanvas.sortingOrder, "overlay sorts above HUD/status bar");
                    Need(view.GetComponent<Image>().color.a >= 0.5f, "shadow backdrop has dim alpha");
                    if (caseIndex == 1)
                    {
                        Need(view.ScriptBannerText.Contains("▶") && view.ScriptBannerText.Contains("/object"),
                            "active scenario banner displays sbin/object: " + view.ScriptBannerText);
                        Need(view.FastForwardVisible && view.FastForwardInteractable,
                            "fast-forward button visible and enabled during scenario dialogue");
                    }
                    else
                    {
                        Need(view.ScriptBannerText.Contains("当前画面"), "non-scenario screen banner shown: " + view.ScriptBannerText);
                        Need(!view.FastForwardVisible, "fast-forward button hidden outside scenario");
                    }
                    Click(view, "Progress Girl 2");
                    Need(view.VisibleBody.Contains("完整攻略路线") && view.VisibleBody.Contains("阶段 1") &&
                        view.VisibleBody.Contains("阶段 18") && view.VisibleBody.Contains("梦境") &&
                        view.VisibleBody.Contains("告白结局") && view.VisibleBody.Contains("/object"),
                        "merged progression route visible with stages, dream, declaration and sbin/object");
                    Need(view.VisibleBody.Contains("阶段"), "route details visible");
                    LovePlusScenarioCapture.Capture(host, output, caseIndex + "-route", 540, 960);
                    Click(view, "Progress Page 1");
                    Need(view.VisibleBody.Contains("玩家四维能力") && view.VisibleBody.Contains("今日日程候选"),
                        "runtime status tab shows abilities and schedule");
                    if (caseIndex == 1) Need(view.VisibleBody.Contains("/object"), "runtime status tab shows active script");
                    LovePlusScenarioCapture.Capture(host, output, caseIndex + "-status", 540, 960);
                    Click(view, "Progress Page 2");
                    LovePlusScenarioCapture.Capture(host, output, caseIndex + "-edit", 540, 960);
                    Click(view, "Progress Page 3");
                    Need(view.VisibleBody.Contains("朋友模式自动体检") && view.VisibleBody.Contains("上报摘要预览"),
                        "diagnostics and report tab visible");
                    Click(view, "Copy Report");
                    Need(GUIUtility.systemCopyBuffer.Contains("LovePlus 朋友模式 Debug 诊断报告"), "bug report copied to clipboard");
                    if (caseIndex == 1) Need(GUIUtility.systemCopyBuffer.Contains("/object"), "copied bug report includes active sbin/object");
                    Need(!view.GetComponentsInChildren<Button>(true).Any(b => b.name == "Export Snapshot"),
                        "JSON export button must be removed");
                    LovePlusScenarioCapture.Capture(host, output, caseIndex + "-report", 540, 960);
                    foreach (var girl in new[] { 0, 1, 2 }) Click(view, "Progress Girl " + girl);
                    foreach (var scroll in view.GetComponentsInChildren<ScrollRect>()) scroll.verticalNormalizedPosition = 0;
                    Need(beforeModal == Snapshot(persistent), "tabs/copy/scroll preserve actual save");
                    Click(view, "Close Progress");
                    Need(!view.IsVisible && (driver == null || driver.IsPaused == pausedBefore), "close restores previous pause");
                    Need(beforeModal == Snapshot(persistent), "close preserves actual save");
                    Results.Add(new
                    {
                        surface = caseIndex == 0 ? "room" : "dialogue",
                        banner = view.ScriptBannerText,
                        fullScreenMask = true,
                        jsonExportRemoved = true,
                        stateUnchanged = true,
                        sameTicket = true
                    });
                    if (++caseIndex == 2) { Finish(); return; }
                    stage = 0;
                }
            }
            catch (Exception error) { failure = error.ToString(); Finish(); }
        }
        private static void Click(LovePlusFriendProgressPanel panel, string name) =>
            panel.GetComponentsInChildren<Button>().Single(b => b.name == name).onClick.Invoke();
        private static T Get<T>(object obj, string name) => (T)obj.GetType().GetField(name, Private).GetValue(obj);
        private static object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, args);
        private static void Log(string message, string stack, LogType type)
        { if (type is LogType.Exception or LogType.Assert) failure ??= message + "\n" + stack; }
        private static void Finish()
        { if (stopping) return; stopping = true; EditorApplication.update -= Tick; EditorApplication.isPlaying = false; }

        // Captures full visual previews for Friend Room/Dialogue/Fast-Forward, Lover RT/SKIP Debug,
        // Room parameter editing, and beautified Settings Debug Menu + Clock UI.
        private static int previewCase;
        private static int previewSubstep;
        private static int previewWaitFrame;

        public static void RunVisualPreviewFromCommandLine()
        {
            RunFromCommandLine();
            output = Path.GetFullPath("build/friend-progress-debug/preview-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled; oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            previewCase = previewSubstep = previewWaitFrame = 0;
            stopping = false; failure = null; host = null; Results.Clear();
            Application.logMessageReceived += Log;
            EditorApplication.playModeStateChanged += PreviewPlayState;
            EditorApplication.isPlaying = true;
        }

        private static void PreviewPlayState(PlayModeStateChange value)
        {
            if (value == PlayModeStateChange.EnteredPlayMode)
            { deadline = EditorApplication.timeSinceStartup + 300; EditorApplication.update += TickPreview; }
            if (value != PlayModeStateChange.EnteredEditMode || !stopping) return;
            EditorApplication.playModeStateChanged -= PreviewPlayState; Application.logMessageReceived -= Log;
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldRoot);
            EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled; EditorSettings.enterPlayModeOptions = oldOptions;
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            { passed = failure == null, failure, cases = Results }, Formatting.Indented));
            Debug.Log("LOVEPLUS_DEBUG_VISUAL_PREVIEW_" + (failure == null ? "OK" : "FAILED") + ": " + output);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        private static void FinishPreview()
        { if (stopping) return; stopping = true; EditorApplication.update -= TickPreview; EditorApplication.isPlaying = false; }

        private static void TickPreview()
        {
            try
            {
                if (failure != null) { FinishPreview(); return; }
                Need(EditorApplication.timeSinceStartup < deadline, $"preview timeout case={previewCase} sub={previewSubstep}");
                if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || !Get<bool>(host, "demoInitialized")) return;
                if (Time.frameCount < previewWaitFrame) return;
                var persistent = Get<LovePlusPersistentSession>(host, "persistentSession");
                var loading = Get<LovePlusStartupSequenceController>(host, "startupSequence").IsLoading;
                if (loading) return;

                // Case 0: Friend Room Debug (Night DayComplete room MUST be editable! No date/money edits in Friend Mode)
                if (previewCase == 0)
                {
                    if (previewSubstep == 0)
                    {
                        Call("StopOriginalScenario", true);
                        var saveFile = LoadOrSynthesizeHostSave(false);
                        // Force DayComplete phase to verify night room editing bug is fixed!
                        if (saveFile.story_mode != null)
                        {
                            saveFile.story_mode.phase = (int)LovePlusStoryModePhase.DayComplete;
                            saveFile.story_mode.opening_completed = true;
                        }
                        Get<LovePlusJsonSaveStore>(host, "saveStore").Save(persistent.SlotName, saveFile);
                        Need(persistent.TryLoad(), "friend room save loads");
                        Call("RecreateStoryModeSession");
                        Call("StartOrContinueStory", true, false);
                        previewSubstep = 1; previewWaitFrame = Time.frameCount + 10; return;
                    }
                    if (previewSubstep == 1)
                    {
                        if (!Get<GameObject>(host, "roomRoot").activeInHierarchy) return;
                        Call("OpenFriendProgress");
                        previewSubstep = 2; previewWaitFrame = Time.frameCount + 8; return;
                    }
                    var view = Get<LovePlusFriendProgressPanel>(host, "friendProgressPanel");
                    Need(view != null && view.IsVisible, "friend debug modal visible");
                    if (previewSubstep == 2)
                    {
                        Click(view, "Progress Page 2");
                        previewSubstep = 3; previewWaitFrame = Time.frameCount + 8; return;
                    }
                    if (previewSubstep == 3)
                    {
                        Need(!view.GetComponentsInChildren<Button>(true).Any(b => b.name == "Open Precision Clock Dialog"),
                            "Friend Mode must NOT expose date/time editor");
                        Need(!view.GetComponentsInChildren<Button>(true).Any(b => b.name.StartsWith("Edit Money")),
                            "Friend Mode must NOT expose money editor");
                        Need(!view.GetComponentsInChildren<Button>(true).Any(b => b.name == "Export Snapshot"),
                            "Export Snapshot must be removed");
                        var applyBtn = view.GetComponentsInChildren<Button>().Single(b => b.name == "Apply Room Debug Edits");
                        Need(applyBtn.interactable, "Friend Room in DayComplete (night) phase must be editable");
                        LovePlusScenarioCapture.Capture(host, output, "01-friend-room-edit", 540, 960);

                        var oldDay = persistent.Progression.Calendar.Day;
                        var oldAbil = new LovePlusPlayerAbilityState(persistent.ScenarioState).Get(0);
                        Click(view, "Edit Abil All+50");
                        Click(view, "Edit Type 1");
                        Click(view, "Edit Feel 255");
                        Click(view, "Apply Room Debug Edits");
                        Need(!view.IsVisible, "apply closes modal");
                        Need(persistent.Progression.Calendar.Day == oldDay, "Friend Mode edit must not mutate calendar");
                        Need(new LovePlusPlayerAbilityState(persistent.ScenarioState).Get(0) == Mathf.Clamp(oldAbil + 50, 0, 255),
                            "Friend Mode ability edited");
                        Need(Get<GameObject>(host, "roomRoot").activeInHierarchy, "friend room reloaded");
                        Results.Add(new { name = "friend-room-edit-night", abilAfter = new LovePlusPlayerAbilityState(persistent.ScenarioState).Get(0) });
                        previewCase = 1; previewSubstep = 0; previewWaitFrame = Time.frameCount + 6; return;
                    }
                }

                // Case 1: Friend Dialogue Debug (Active sbin/object + Fast Forward)
                if (previewCase == 1)
                {
                    if (previewSubstep == 0)
                    {
                        Call("StopOriginalScenario", true);
                        var saveFile = LoadOrSynthesizeHostSave(true);
                        if (string.IsNullOrEmpty(DialogueEvidence) && saveFile.story_mode != null)
                        {
                            saveFile.story_mode.phase = (int)LovePlusStoryModePhase.Opening;
                            saveFile.story_mode.opening_completed = false;
                        }
                        Get<LovePlusJsonSaveStore>(host, "saveStore").Save(persistent.SlotName, saveFile);
                        Need(persistent.TryLoad(), "dialogue save loads");
                        Call("RecreateStoryModeSession");
                        Call("StartOrContinueStory", true, false);
                        previewSubstep = 1; previewWaitFrame = Time.frameCount + 10; return;
                    }
                    if (previewSubstep == 1)
                    {
                        driver = Get<ScenarioRuntimeDriver>(host, "scenarioDriver");
                        if (!Get<GameObject>(host, "dialogueRoot").activeInHierarchy ||
                            driver?.Runtime?.PendingTicket?.Kind != ScenarioTicketKind.Dialogue) return;
                        Call("OpenFriendProgress");
                        previewSubstep = 2; previewWaitFrame = Time.frameCount + 8; return;
                    }
                    if (previewSubstep == 2)
                    {
                        var view = Get<LovePlusFriendProgressPanel>(host, "friendProgressPanel");
                        Need(view != null && view.IsVisible && view.FastForwardVisible && view.FastForwardInteractable,
                            "dialogue debug shows fast-forward");
                        LovePlusScenarioCapture.Capture(host, output, "02-friend-dialogue-fastforward", 540, 960);
                        var stepsBefore = driver.Runtime.ExecutedSteps;
                        Click(view, "Fast Forward Scenario");
                        Need(!view.IsVisible, "fast-forward closes modal");
                        previewSubstep = 3; previewWaitFrame = Time.frameCount + 25;
                        Results.Add(new { name = "friend-dialogue-ff-start", stepsBefore, banner = view.ScriptBannerText });
                        return;
                    }
                    if (previewSubstep == 3)
                    {
                        var rt = Get<ScenarioRuntimeDriver>(host, "scenarioDriver")?.Runtime;
                        Need(rt == null || rt.ExecutedSteps > 13 || rt.PendingTicket?.Kind == ScenarioTicketKind.Choice ||
                            rt.Status == ScenarioRuntimeStatus.Completed,
                            "fast-forward advanced scenario");
                        Results.Add(new { name = "friend-dialogue-ff-done", status = rt?.Status.ToString(), ticket = rt?.PendingTicket?.Kind.ToString(), steps = rt?.ExecutedSteps ?? -1 });
                        previewCase = 2; previewSubstep = 0; previewWaitFrame = Time.frameCount + 6; return;
                    }
                }

                // Case 2: Lover RT Home Debug (Overview + Edit + Quick Tools) + Settings Debug Menu + Clock
                if (previewCase == 2)
                {
                    if (previewSubstep == 0)
                    {
                        Need(!string.IsNullOrEmpty(LoverRoomEvidence), "lover room save fixture exists");
                        Call("StopOriginalScenario", true);
                        var saveFile = LovePlusSaveCodec.Deserialize(File.ReadAllText(LoverRoomEvidence));
                        Get<LovePlusJsonSaveStore>(host, "saveStore").Save(persistent.SlotName, saveFile);
                        Need(persistent.TryLoad(), "lover save loads");
                        var observed = persistent.StoryMode.LoverCurrentDay?.ObservedAt ?? new DateTime(2026, 12, 6, 14, 30, 0);
                        typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private)
                            ?.SetValue(host, (Func<DateTime>)(() => observed));
                        Call("RecreateStoryModeSession");
                        Call("ShowLoverHome");
                        previewSubstep = 1; previewWaitFrame = Time.frameCount + 15; return;
                    }
                    if (previewSubstep == 1)
                    {
                        var home = Get<GameObject>(host, "loverHomeRoot");
                        if (home == null || !home.activeInHierarchy) return;
                        var badge = home.GetComponentsInChildren<Button>().Single(b => b.name == "Mode Friend Icon");
                        badge.onClick.Invoke();
                        previewSubstep = 2; previewWaitFrame = Time.frameCount + 8; return;
                    }
                    var view = Get<LovePlusFriendProgressPanel>(host, "friendProgressPanel");
                    if (previewSubstep == 2)
                    {
                        Need(view != null && view.IsVisible && view.IsLoverMode, "lover RT debug modal opens from REAL badge");
                        LovePlusScenarioCapture.Capture(host, output, "03-lover-rt-overview", 540, 960);
                        Click(view, "Progress Page 1");
                        previewSubstep = 3; previewWaitFrame = Time.frameCount + 8; return;
                    }
                    if (previewSubstep == 3)
                    {
                        LovePlusScenarioCapture.Capture(host, output, "04-lover-rt-edit", 540, 960);
                        Need(!view.GetComponentsInChildren<Button>(true).Any(b => b.name == "Open Precision Clock Dialog"),
                            "clock picker must be removed from debug modal");
                        var oldWallet = persistent.Progression.LoverMode.Wallet.balance;
                        Click(view, "Edit Money +10k");
                        Click(view, "Apply Room Debug Edits");
                        Need(!view.IsVisible, "lover edit closes modal");
                        Need(persistent.Progression.LoverMode.Wallet.balance == oldWallet + 10000, "lover wallet updated");
                        // Open Precision Clock Dialog directly from top-left month ring badge
                        var home = Get<GameObject>(host, "loverHomeRoot");
                        home.GetComponentsInChildren<Button>().Single(b => b.name == "Season Badge").onClick.Invoke();
                        previewSubstep = 4; previewWaitFrame = Time.frameCount + 8; return;
                    }
                    if (previewSubstep == 4)
                    {
                        var clockDlg = Get<LovePlusDebugClockDialog>(host, "debugClockDialog");
                        Need(clockDlg != null && clockDlg.IsVisible, "precision clock modal opened from month badge");
                        // Test arrow buttons & direct numeric input; confirm applies immediately
                        clockDlg.GetComponentsInChildren<Button>().Single(b => b.name == "Clock Day Next").onClick.Invoke();
                        var hourInput = clockDlg.GetComponentsInChildren<InputField>().Single(i => i.name == "Clock Hour Input");
                        hourInput.text = "20";
                        hourInput.onEndEdit.Invoke("20");
                        var minInput = clockDlg.GetComponentsInChildren<InputField>().Single(i => i.name == "Clock Minute Input");
                        minInput.text = "15";
                        minInput.onEndEdit.Invoke("15");
                        LovePlusScenarioCapture.Capture(host, output, "05-precision-clock-dialog", 540, 960);
                        clockDlg.GetComponentsInChildren<Button>().Single(b => b.name == "Debug Apply Clock").onClick.Invoke();
                        Need(!clockDlg.IsVisible, "precision clock modal closed after apply");
                        previewSubstep = 5; previewWaitFrame = Time.frameCount + 6; return;
                    }
                    if (previewSubstep == 5)
                    {
                        var observedAfter = persistent.StoryMode.LoverCurrentDay?.ObservedAt;
                        Need(observedAfter.HasValue && observedAfter.Value.Hour == 20 &&
                            observedAfter.Value.Minute == 15, "precision clock applied immediately from month badge");
                        Need(Get<GameObject>(host, "loverHomeRoot").activeInHierarchy, "lover home reloaded");
                        Results.Add(new
                        {
                            name = "lover-rt-edit",
                            walletAfter = persistent.Progression.LoverMode.Wallet.balance,
                            clockAfter = observedAfter.Value.ToString("yyyy-MM-dd HH:mm")
                        });
                        // Open Settings Debug Menu
                        Call("ShowLoverSettingsMenu", false);
                        Call("ShowLoverRoomDebugMenu");
                        previewSubstep = 6; previewWaitFrame = Time.frameCount + 10; return;
                    }
                    if (previewSubstep == 6)
                    {
                        var canvas = Get<Canvas>(host, "canvas");
                        Need(!canvas.GetComponentsInChildren<Button>(true).Any(b => b.name == "Debug Camera Accessories"),
                            "Debug Camera Accessories entry must be removed from Debug Menu");
                        LovePlusScenarioCapture.Capture(host, output, "06-settings-debug-menu", 540, 960);
                        canvas.GetComponentsInChildren<Button>().Single(b => b.name == "Debug UI Components").onClick.Invoke();
                        previewSubstep = 7; previewWaitFrame = Time.frameCount + 10; return;
                    }
                    if (previewSubstep == 7)
                    {
                        LovePlusScenarioCapture.Capture(host, output, "07-ui-components-submenu", 540, 960);
                        var canvas = Get<Canvas>(host, "canvas");
                        canvas.GetComponentsInChildren<Button>().Single(b => b.name == "Standard Button Preview Tab").onClick.Invoke();
                        previewSubstep = 8; previewWaitFrame = Time.frameCount + 10; return;
                    }
                    if (previewSubstep == 8)
                    {
                        LovePlusScenarioCapture.Capture(host, output, "08-ui-components-detail", 540, 960);
                        var overlay = Get<LovePlusGameSettingsOverlay>(host, "settingsOverlay");
                        overlay.Back(); // Detail -> Submenu
                        overlay.Back(); // Submenu -> Debug Menu
                        previewSubstep = 9; previewWaitFrame = Time.frameCount + 8; return;
                    }
                    if (previewSubstep == 9)
                    {
                        var canvas = Get<Canvas>(host, "canvas");
                        canvas.GetComponentsInChildren<Button>().Single(b => b.name == "Debug Lover Clock").onClick.Invoke();
                        previewSubstep = 10; previewWaitFrame = Time.frameCount + 8; return;
                    }
                    if (previewSubstep == 10)
                    {
                        var clockDlg = Get<LovePlusDebugClockDialog>(host, "debugClockDialog");
                        Need(clockDlg != null && clockDlg.IsVisible, "Settings Debug Clock reuses LovePlusDebugClockDialog");
                        clockDlg.GetComponentsInChildren<Button>().Single(b => b.name == "Debug Cancel Clock").onClick.Invoke();
                        var canvas = Get<Canvas>(host, "canvas");
                        canvas.GetComponentsInChildren<Button>().Single(b => b.name == "Debug Lover Player").onClick.Invoke();
                        previewSubstep = 11; previewWaitFrame = Time.frameCount + 10; return;
                    }
                    if (previewSubstep == 11)
                    {
                        var canvas = Get<Canvas>(host, "canvas");
                        Need(!canvas.GetComponentsInChildren<Text>().Any(t => t.text != null && t.text.Contains("0–255")),
                            "Player Data page must not show 0-max range labels");
                        LovePlusScenarioCapture.Capture(host, output, "09-settings-player-data", 540, 960);
                        // Test Grant All Items button
                        canvas.GetComponentsInChildren<Button>().Single(b => b.name == "Debug Grant All Items").onClick.Invoke();
                        previewSubstep = 12; previewWaitFrame = Time.frameCount + 8; return;
                    }
                    if (previewSubstep == 12)
                    {
                        // Dismiss acknowledgement popup from Grant All Items
                        var popup = (LovePlusMyroomSaveDialog)Call("SettingsPopup");
                        if (popup != null && popup.IsVisible)
                            popup.HideImmediately();
                        var canvas = Get<Canvas>(host, "canvas");
                        var feelingInput = canvas.GetComponentsInChildren<InputField>().Single(i => i.name == "女友心情 Input");
                        feelingInput.text = "999999";
                        canvas.GetComponentsInChildren<Button>().Single(b => b.name == "Debug Apply Player").onClick.Invoke();
                        previewSubstep = 13; previewWaitFrame = Time.frameCount + 10; return;
                    }
                    if (previewSubstep == 13)
                    {
                        Need(persistent.Progression.LoverMode.Feeling == 255, "Out-of-range player data auto-clamped to max (255)");
                        Need(Get<GameObject>(host, "loverHomeRoot").activeInHierarchy, "player data save reopened lover home");
                        Results.Add(new { name = "settings-player-clamp-and-grant", feeling = persistent.Progression.LoverMode.Feeling });
                        previewCase = 3; previewSubstep = 0; previewWaitFrame = Time.frameCount + 8; return;
                    }
                }

                // Case 3: Lover SKIP Home Debug
                if (previewCase == 3)
                {
                    if (previewSubstep == 0)
                    {
                        Call("ShowLoverSkip");
                        previewSubstep = 1; previewWaitFrame = Time.frameCount + 15; return;
                    }
                    if (previewSubstep == 1)
                    {
                        var home = Get<GameObject>(host, "loverHomeRoot");
                        if (home == null || !home.activeInHierarchy) return;
                        var badge = home.GetComponentsInChildren<Button>().Single(b => b.name == "Mode Friend Icon");
                        Need(badge.interactable, "SKIP badge is interactable");
                        badge.onClick.Invoke();
                        previewSubstep = 2; previewWaitFrame = Time.frameCount + 8; return;
                    }
                    if (previewSubstep == 2)
                    {
                        var view = Get<LovePlusFriendProgressPanel>(host, "friendProgressPanel");
                        Need(view != null && view.IsVisible && view.IsLoverMode && view.ScriptBannerText.Contains("SKIP"),
                            "SKIP badge opens Lover Debug modal in SKIP mode: " + view?.ScriptBannerText);
                        LovePlusScenarioCapture.Capture(host, output, "10-lover-skip-overview", 540, 960);
                        Click(view, "Close Progress");
                        Results.Add(new { name = "lover-skip-debug", banner = view.ScriptBannerText });
                        FinishPreview();
                        return;
                    }
                }
            }
            catch (Exception error) { failure = error.ToString(); FinishPreview(); }
        }
    }
}
