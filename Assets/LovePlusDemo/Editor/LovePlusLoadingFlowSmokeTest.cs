using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    // Real asynchronous startup/title/SD paths, with an isolated save directory.
    public static class LovePlusLoadingFlowSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static string oldSaveRoot;
        private static bool oldPlayModeOptionsEnabled;
        private static EnterPlayModeOptions oldPlayModeOptions;
        private static string output;
        private static string failure;
        private static int stage;
        private static int heroine;
        private static int results;
        private static int resultLoadingCount;
        private static double deadline;
        private static double lastFrame;
        private static double longestFrame;
        private static GameObject previousSd;
        private static bool stopping;
        private static double startupStarted;
        private static double loadingStarted;
        private static string timingOutput;
        private static bool captureProfile;
        private static double loadingFinished;
        private static double resultStarted;
        private static LovePlusDemoBootstrap timedBootstrap;
        private static bool saveSelectOnly;
        private static bool verifyMailSwitch;
        private static bool verifyHomeUi;
        private static bool homeMenuCaptured;
        private static double homeUiCaptureAfter;
        private static int saveSelectCase;
        private static int saveSelectLoadingCount;
        private static double saveSelectConfirmedAt;
        private static readonly List<object> Timings = new List<object>();
        private static readonly List<LovePlusStartupPhase> StartupPhases = new List<LovePlusStartupPhase>();
        private static readonly HashSet<int> HeartFrames = new HashSet<int>();

        public static void RunSaveSelectFromCommandLine()
        {
            saveSelectOnly = true;
            RunFromCommandLine();
        }

        public static void RunMailSlotSwitchFromCommandLine()
        {
            verifyMailSwitch = true;
            RunSaveSelectFromCommandLine();
        }

        public static void RunHomeUiFromCommandLine()
        {
            verifyHomeUi = true;
            homeMenuCaptured = false;
            RunSaveSelectFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            LovePlusLoadingLifecycleSmokeTest.RunFromCommandLine();
            timingOutput = Environment.GetEnvironmentVariable("LOVEPLUS_STARTUP_TIMING_OUTPUT");
            captureProfile = Environment.GetEnvironmentVariable("LOVEPLUS_STARTUP_PROFILE") == "1";
            if (!string.IsNullOrEmpty(timingOutput)) Directory.CreateDirectory(timingOutput);
            output = Path.GetFullPath("build/loading-flow/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            oldPlayModeOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldPlayModeOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                stage = heroine = results = 0;
                saveSelectCase = 0;
                stopping = false;
                failure = null;
                HeartFrames.Clear();
                lastFrame = EditorApplication.timeSinceStartup;
                startupStarted = lastFrame;
                loadingStarted = 0;
                loadingFinished = 0;
                timedBootstrap = null;
                Timings.Clear();
                StartupPhases.Clear();
                LovePlus.Models.LovePlusModelLoadTiming.Sampled += RecordTiming;
                if (captureProfile && !string.IsNullOrEmpty(timingOutput))
                {
                    UnityEngine.Profiling.Profiler.logFile = Path.Combine(timingOutput, "startup.raw");
                    UnityEngine.Profiling.Profiler.enableBinaryLog = true;
                    UnityEngine.Profiling.Profiler.enabled = true;
                }
                deadline = lastFrame + 180;
                longestFrame = 0;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                LovePlus.Models.LovePlusModelLoadTiming.Sampled -= RecordTiming;
                if (captureProfile)
                {
                    UnityEngine.Profiling.Profiler.enabled = false;
                    UnityEngine.Profiling.Profiler.enableBinaryLog = false;
                }
                if (!string.IsNullOrEmpty(timingOutput))
                    File.WriteAllText(Path.Combine(timingOutput, "phases.json"),
                        Newtonsoft.Json.JsonConvert.SerializeObject(Timings, Newtonsoft.Json.Formatting.Indented));
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldSaveRoot);
                EditorSettings.enterPlayModeOptionsEnabled = oldPlayModeOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldPlayModeOptions;
                if (failure != null) Debug.LogError("LOVEPLUS_LOADING_FLOW_FAILED: " + failure);
                else if (saveSelectOnly) Debug.Log("LOVEPLUS_SAVE_SELECT_LOADING_OK: immediate white before restore, cold/warm/alternate room and empty slot; balanced ownership");
                else Debug.Log($"LOVEPLUS_LOADING_FLOW_OK: three titles, six SD results, reuse, heartFrames={HeartFrames.Count}, maxEditorUpdateMs={longestFrame:F1}");
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            var now = EditorApplication.timeSinceStartup;
            longestFrame = Math.Max(longestFrame, (now - lastFrame) * 1000);
            lastFrame = now;
            try
            {
                Require(now < deadline, "Loading flow timed out at stage " + stage);
                var bootstrap = timedBootstrap ?? (timedBootstrap = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>());
                if (bootstrap == null) return;
                var loading = bootstrap.GetComponent<LovePlusStartupSequenceController>();
                if (stage == 0 && loading != null &&
                    (StartupPhases.Count == 0 || StartupPhases[StartupPhases.Count - 1] != loading.Phase))
                    StartupPhases.Add(loading.Phase);
                if (loading != null && loading.Phase == LovePlusStartupPhase.Loading)
                {
                    if (loadingStarted == 0) loadingStarted = now;
                    HeartFrames.Add(loading.LoadingFrameIndex);
                }
                else if (stage == 0 && loadingStarted != 0 && loadingFinished == 0)
                    loadingFinished = now;
                if (!Get<bool>(bootstrap, "demoInitialized")) return;
                var title = Get<LovePlusTitlePresentationController>(bootstrap, "titlePresentation");
                if (saveSelectOnly)
                {
                    TickSaveSelect(bootstrap, title, loading, now);
                    return;
                }
                if (stage == 0)
                {
                    if (title.Phase != LovePlusTitlePhase.TouchStart) return;
                    if (!string.IsNullOrEmpty(timingOutput))
                    {
                        UnityEngine.Profiling.Profiler.enabled = false;
                        UnityEngine.Profiling.Profiler.enableBinaryLog = false;
                        File.WriteAllText(Path.Combine(timingOutput, "startup.json"),
                            Newtonsoft.Json.JsonConvert.SerializeObject(new
                            {
                                startupSeconds = now - startupStarted,
                                loadingSeconds = loadingFinished - loadingStarted,
                                longestEditorUpdateMs = longestFrame,
                                heartFrames = HeartFrames.Count
                            }, Newtonsoft.Json.Formatting.Indented));
                    }
                    Require(HeartFrames.Count >= 2, "Startup never animated the loading heart.");
                    Require(StartupPhases.IndexOf(LovePlusStartupPhase.Konami) >= 0 &&
                        StartupPhases.IndexOf(LovePlusStartupPhase.Production) > StartupPhases.IndexOf(LovePlusStartupPhase.Konami) &&
                        StartupPhases.IndexOf(LovePlusStartupPhase.Loading) > StartupPhases.IndexOf(LovePlusStartupPhase.Production),
                        "Background preparation changed copyright/loading order.");
                    var scanTask = Get<System.Threading.Tasks.Task<LovePlus.Content.LovePlusContentScanResult>>(
                        bootstrap, "startupContentScan");
                    var appearanceSession = Get<LovePlusExternalModelCommandSession>(bootstrap, "scenarioFashionSession");
                    Require(scanTask.IsCompletedSuccessfully &&
                        ReferenceEquals(scanTask.Result, Get<LovePlus.Content.LovePlusContentScanResult>(bootstrap, "scriptBankScan")) &&
                        ReferenceEquals(scanTask.Result, Get<LovePlus.Content.LovePlusContentScanResult>(appearanceSession, "preparedStartupScan")),
                        "Startup consumers did not reuse the same validated content snapshot.");
                    var performance = Get<LovePlus.Models.LovePlusPerformanceLibrary>(bootstrap, "startupPerformanceLibrary");
                    Require(ReferenceEquals(performance.Presentation,
                        Get<LovePlusPresentationDocument>(bootstrap, "presentationDatabase")),
                        "Identical startup presentation catalogs were parsed independently.");
                    CheckMailClockDuringLoading(bootstrap, loading);
                    CheckShortTransition(bootstrap, loading);
                    CheckScenarioLoadingHandoff(bootstrap, loading);
                    ShowTitle(bootstrap, title);
                    stage = 1;
                }
                else if (stage == 1)
                {
                    if (Get<bool>(bootstrap, "titleLoading"))
                    {
                        Require(loading.IsLoading, "Title preparation lacks a loading hold.");
                        return;
                    }
                    if (title.GirlPhase != LovePlusTitleGirlPhase.Looping) return;
                    var playback = Get<LovePlusTitleGirlPlayback>(bootstrap, "titleGirlPlayback");
                    Require(playback.Failure == null, "Title script failed: " + playback.Failure);
                    Require(loading.Phase == LovePlusStartupPhase.Hidden, "Ready title retains loading page.");
                    title.Hide();
                    PresentResult(bootstrap);
                    stage = 2;
                }
                else if (stage == 2)
                {
                    var presenter = Get<LovePlusNormalActionResultPresenter>(bootstrap, "normalResultPresenter");
                    if (!Get<bool>(presenter, "presentationStarted"))
                    {
                        Require(loading.IsLoading, "SD preparation lacks a loading hold.");
                        return;
                    }
                    if (resultStarted != 0)
                    {
                        RecordTiming("result/" + heroine + "/" + results, (now - resultStarted) * 1000);
                        resultStarted = 0;
                    }
                    Require(loading.Phase == LovePlusStartupPhase.Hidden, "Ready SD result retains loading page.");
                    if (!presenter.PresentationComplete) return;
                    var model = Get<GameObject>(presenter, "sdModelRoot");
                    Require(model != null, "SD model is absent.");
                    if (results % 2 == 1)
                    {
                        Require(model == previousSd, "Same heroine/model was re-imported for the next result.");
                        Require(loading.LoadingPresentationCount == resultLoadingCount,
                            "A cached SD result still flashes the white loading page.");
                    }
                    previousSd = model;
                    presenter.StopPresentation();
                    results++;
                    if (results % 2 == 1) PresentResult(bootstrap);
                    else if (++heroine < 3)
                    {
                        Get<GameObject>(bootstrap, "normalResultRoot").SetActive(false);
                        ShowTitle(bootstrap, title);
                        stage = 1;
                    }
                    else Finish();
                }
            }
            catch (Exception exception) { failure = exception.ToString(); Finish(); }
        }

        private static void RecordTiming(string phase, double milliseconds)
        {
            lock (Timings) Timings.Add(new { phase, milliseconds });
        }

        private static void CheckScenarioLoadingHandoff(LovePlusDemoBootstrap bootstrap,
            LovePlusStartupSequenceController loading)
        {
            var appearance = Get<LovePlusExternalModelCommandSession>(bootstrap, "scenarioFashionSession");
            var pending = Get<int>(appearance, "appearancePendingCount");
            try
            {
                Invoke(bootstrap, "BeginScenarioLoadingPresentation");
                loading.ShowLoading();
                loading.HideLoading();
                // StartScenario can queue model work and release its own hold in
                // the same coroutine frame, before Bootstrap.Update polls it.
                Set(appearance, "appearancePendingCount", pending + 1);
                Invoke(bootstrap, "EndScenarioLoadingPresentation");
                Require(loading.Phase == LovePlusStartupPhase.Loading && loading.IsLoading,
                    "Script completion uncovers an unfinished model before Update acquires its hold.");
            }
            finally
            {
                Set(appearance, "appearancePendingCount", pending);
                Invoke(bootstrap, "Update");
                Invoke(bootstrap, "EndScenarioLoadingPresentation");
                loading.HideLoading();
            }
        }

        private static void CheckShortTransition(LovePlusDemoBootstrap bootstrap,
            LovePlusStartupSequenceController loading)
        {
            var before = loading.LoadingPresentationCount;
            var transition = (IEnumerator)typeof(LovePlusDemoBootstrap).GetMethod("RunLoadingTransition", Private)
                .Invoke(bootstrap, new object[] { CompletedOperation() });
            Require(!transition.MoveNext(), "An already-ready operation unnecessarily waits a frame.");
            Require(!loading.IsLoading && loading.LoadingPresentationCount == before,
                "An already-ready operation opens a loading page.");
        }

        private static IEnumerator CompletedOperation() { yield break; }

        private static void CheckMailClockDuringLoading(LovePlusDemoBootstrap bootstrap,
            LovePlusStartupSequenceController loading)
        {
            var session = Get<LovePlusPersistentSession>(bootstrap, "persistentSession");
            var pending = session.Progression.FriendMode.Communications.PendingMail;
            pending.Enqueue(594, 0, session.ScenarioState);
            var room = Get<GameObject>(bootstrap, "roomRoot");
            var wasActive = room.activeSelf;
            room.SetActive(true);
            try
            {
                var before = pending.ElapsedUnits;
                using (loading.HoldLoading())
                {
                    Invoke(bootstrap, "Update");
                    Require(pending.ElapsedUnits == before,
                        "Resource loading advances the pending-mail gameplay clock.");
                }
                Invoke(bootstrap, "Update");
                Require(pending.ElapsedUnits == before + 30000000L,
                    "Pending-mail clock did not resume after loading.");
            }
            finally { room.SetActive(wasActive); }
        }

        private static void TickSaveSelect(LovePlusDemoBootstrap bootstrap,
            LovePlusTitlePresentationController title, LovePlusStartupSequenceController loading, double now)
        {
            if (stage == 3)
            {
                if (!Get<GameObject>(bootstrap, "friendMailRoot").activeInHierarchy) return;
                VerifyLoadedMailbox(bootstrap, saveSelectCase == 1 ? 0 : 12);
                AdvanceSaveSelectCase(bootstrap, now);
                return;
            }
            if (stage == 0)
            {
                if (loading.IsLoading) return;
                if (verifyHomeUi && !homeMenuCaptured)
                {
                    if (title.Phase == LovePlusTitlePhase.TouchStart)
                    {
                        title.OnTouchStart();
                        homeUiCaptureAfter = now + 1.5;
                        return;
                    }
                    if (title.Phase != LovePlusTitlePhase.Menu) return;
                    if (now < homeUiCaptureAfter) return;
                    LovePlusHomeUiSmokeTest.VerifyTitle(bootstrap, output);
                    homeMenuCaptured = true;
                }
                else if (!verifyHomeUi && title.Phase != LovePlusTitlePhase.TouchStart) return;
                var store = Get<LovePlusJsonSaveStore>(bootstrap, "saveStore");
                for (var index = 0; index < 2; index++)
                {
                    var session = new LovePlusPersistentSession(store, $"save{index + 1:00}");
                    session.Progression.OpeningProfile.SetRoomStyle((uint)(index * 2));
                    session.StoryMode.BeginOpening();
                    session.StoryMode.CompleteOpening();
                    if (verifyMailSwitch && index == 0)
                    {
                        var box = session.Progression.FriendMode.Communications;
                        for (var girl = 0; girl < 3; girl++)
                            foreach (var id in new[] { 250, 261, 283, 292 })
                            {
                                var mail = box.ReceiveNative(girl, id, 0, 0);
                                box.MarkRead(mail.Id);
                            }
                    }
                    session.Save();
                }
                // Title may have prefetched summaries before these isolated slots were created.
                Invoke(bootstrap, "InvalidateTitleSaveSummaries", -1);
                Invoke(bootstrap, "ShowSaveSelect");
                SelectSaveLoadingFixture(bootstrap, 0);
                homeUiCaptureAfter = now + 1;
                stage = 1;
                return;
            }
            if (stage == 1)
            {
                if (!Get<LovePlusFileSelectTransition>(bootstrap, "saveSelectTransition").IsOpen) return;
                if ((verifyHomeUi || verifyMailSwitch) && now < homeUiCaptureAfter) return;
                if (verifyHomeUi) LovePlusHomeUiSmokeTest.VerifySaveSelect(bootstrap, output, saveSelectCase);
                var button = Get<GameObject>(bootstrap, "saveSelectRoot").GetComponentsInChildren<Button>()
                    .Single(value => value.name == "Confirm Selected Slot");
                saveSelectLoadingCount = loading.LoadingPresentationCount;
                saveSelectConfirmedAt = now;
                var previousSession=Get<LovePlusPersistentSession>(bootstrap,"persistentSession");
                button.onClick.Invoke();
                var operation = Get<Coroutine>(bootstrap, "saveSlotLoadCoroutine");
                Require(operation != null && loading.IsLoading, "Save restoration must block repeated input.");
                Require(loading.Phase==LovePlusStartupPhase.Loading && Get<Image>(loading,"background").color==Color.white,
                    "FileSelect confirmation still blocks input transparently instead of showing white loading before restore.");
                Require(Get<RawImage>(loading, "loadingHeart").gameObject.activeInHierarchy == (saveSelectCase != 3),
                    "Only existing save restoration should display the loading heart.");
                Require(ReferenceEquals(previousSession,Get<LovePlusPersistentSession>(bootstrap,"persistentSession")),
                    "Save parsing replaced its session before loading could render.");
                Require(loading.LoadingPresentationCount==saveSelectLoadingCount+1,"Save confirmation did not show exactly one immediate loading page.");
                LovePlusScenarioCapture.Capture(bootstrap,output,"save-loading-"+saveSelectCase,720,1600);
                button.onClick.Invoke();
                Require(ReferenceEquals(operation, Get<Coroutine>(bootstrap, "saveSlotLoadCoroutine")),
                    "Double tap started another save restoration.");
                stage = 2;
                return;
            }
            var ready = Get<GameObject>(bootstrap, saveSelectCase == 3 ? "newGameWelcomeRoot" : "roomRoot").activeInHierarchy;
            if (ready && !loading.IsLoading)
            {
                Require(now - saveSelectConfirmedAt >= .22,
                    "White loading was too brief to be visible on a fast restore.");
                Require(Get<UnityScenarioScreenSink>(bootstrap, "screenPresentation").OverlayAlpha == 0f,
                    "A previous scenario fade still covers the restored room.");
                if (saveSelectCase != 3)
                {
                    var background = Get<Image>(bootstrap, "loverRoomBackdrop");
                    Require(background.sprite != null && background.enabled,
                        "The room is visible before its background is ready.");
                }
            }
            if (now - saveSelectConfirmedAt < 1.0) return;
            if(!ready || loading.IsLoading || Get<Coroutine>(bootstrap,"saveSlotLoadCoroutine")!=null)return;
            Require(loading.LoadingPresentationCount == saveSelectLoadingCount+1,
                "Save loading restarted while transferring ownership.");
            if (saveSelectCase == 3) CheckNewGameWelcome(bootstrap, title, loading);
            if (saveSelectCase == 0)
            {
                var settings = Get<LovePlusGameSettingsState>(bootstrap, "gameSettings");
                var previous = settings.UseHighDefinitionBackgrounds;
                var image = Get<Image>(bootstrap, "loverRoomBackdrop");
                try
                {
                    settings.UseHighDefinitionBackgrounds = false;
                    Invoke(bootstrap, "ApplyGameSettings");
                    var original = image.sprite;
                    Require(Mathf.Abs(Mathf.DeltaAngle(image.rectTransform.localEulerAngles.z, 90)) < .1f,
                        "Original room background lost its source rotation.");
                    settings.UseHighDefinitionBackgrounds = true;
                    Invoke(bootstrap, "ApplyGameSettings");
                    Require(image.sprite != original && image.sprite.texture.width > original.texture.width &&
                            Mathf.Abs(Mathf.DeltaAngle(image.rectTransform.localEulerAngles.z, 0)) < .1f,
                        "Room background quality did not replace its real image and orientation.");
                    settings.UseHighDefinitionBackgrounds = false;
                    Invoke(bootstrap, "ApplyGameSettings");
                    Require(image.sprite == original, "Room did not restore its original image.");
                    Debug.Log("LOVEPLUS_SETTINGS_ROOM_QUALITY_OK: live room original/HD/original");
                }
                finally
                {
                    settings.UseHighDefinitionBackgrounds = previous;
                    Invoke(bootstrap, "ApplyGameSettings");
                }
            }
            Debug.Log($"LOVEPLUS_SAVE_SELECT_TRANSITION_OK: case={saveSelectCase}");
            if (verifyHomeUi && saveSelectCase == 0) LovePlusHomeUiSmokeTest.VerifyRoom(bootstrap, output);
            if (verifyMailSwitch && saveSelectCase != 3)
            {
                Get<GameObject>(bootstrap, "roomRoot").GetComponentsInChildren<LovePlusMyroomButtonAnimator>()
                    .Single(button => button.name == "Room Bar main_btn01").ConfirmForAutomation();
                stage = 3;
                return;
            }
            AdvanceSaveSelectCase(bootstrap, now);
        }

        private static void CheckNewGameWelcome(LovePlusDemoBootstrap bootstrap,
            LovePlusTitlePresentationController title, LovePlusStartupSequenceController loading)
        {
            var welcome = Get<GameObject>(bootstrap, "newGameWelcomeRoot");
            var form = Get<GameObject>(bootstrap, "newGameRoot");
            Require(!form.activeInHierarchy, "Profile form appeared before acknowledging the welcome.");
            Require(title.StoryContentActive && Get<GameObject>(bootstrap, "titleRoot").activeInHierarchy,
                "Welcome must float over the continuing Title background.");
            var dialog = welcome.GetComponentInChildren<LovePlusInformationDialog>();
            Require(dialog != null, "Welcome did not use the shared Information dialog.");
            Require(dialog.GetComponentsInChildren<Text>().Single(value => value.name == "Information Message").text ==
                "欢迎来到\nNew Love Plus+!\n首先请登记你的个人资料。", "Welcome text differs from the reference.");
            var button = dialog.GetComponentsInChildren<Button>().Single();
            Require(button is LovePlusStandardButton && ((LovePlusStandardButton)button).Label.text == "O K",
                "Welcome needs one shared OK button.");
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current)
                { position = new Vector2(Screen.width * .05f, Screen.height * .8f) }, hits);
            Require(hits.Count > 0 && hits[0].gameObject == welcome,
                "Touches outside the dialog can pass through to the underlying page.");
            foreach (var size in new[] { new Vector2Int(720, 1600), new Vector2Int(768, 1024) })
                LovePlusScenarioCapture.Capture(bootstrap, output, $"new-game-welcome-{size.x}x{size.y}", size.x, size.y);
            var presentationCount = loading.LoadingPresentationCount;
            button.onClick.Invoke();
            Require(form.activeInHierarchy && !welcome.activeInHierarchy,
                "OK did not enter the profile form and close the welcome.");
            var family = Get<InputField>(bootstrap, "familyNameInput");
            family.text = "保留";
            button.onClick.Invoke();
            Require(family.text == "保留", "A second OK reset the profile form.");
            Require(loading.LoadingPresentationCount == presentationCount && !loading.IsLoading,
                "Welcome acknowledgement restarted loading.");
            Require(!File.Exists(Path.Combine(output, "saves", "save03.json")),
                "Welcome or acknowledgement wrote a new save before profile submission.");
            Invoke(bootstrap, "ShowSaveSelect");
            Require(!welcome.activeInHierarchy && !form.activeInHierarchy,
                "Returning to file-select left profile or welcome content active.");
            // Explicitly reopening the empty entry restores the welcome, with
            // one existing button rather than another callback registration.
            Invoke(bootstrap, "ShowNewGameWelcome");
            Require(welcome.activeInHierarchy && !form.activeInHierarchy &&
                welcome.GetComponentsInChildren<Button>().Length == 1, "Reopened welcome is not a single modal.");
            button.onClick.Invoke();
            Require(form.activeInHierarchy && family.text.Length == 0,
                "Reopened profile did not initialize after its welcome.");
            Debug.Log("LOVEPLUS_NEW_GAME_WELCOME_OK: white first, Title continuity, modal input, shared dialog/button, OK/reopen, no premature save");
        }

        private static void AdvanceSaveSelectCase(LovePlusDemoBootstrap bootstrap, double now)
        {
            if (++saveSelectCase == 4) { Finish(); return; }
            // Reopen a normally saved slot, as a player returning through the room menu would.
            var session = Get<LovePlusPersistentSession>(bootstrap, "persistentSession");
            session.SaveAndEndStorySession(() => session.Save());
            Invoke(bootstrap, "InvalidateTitleSaveSummaries", -1);
            Invoke(bootstrap, "ShowSaveSelect");
            if (!verifyMailSwitch)
                SelectSaveLoadingFixture(bootstrap, saveSelectCase == 1 ? 0 : saveSelectCase - 1);
            if (verifyMailSwitch)
            {
                Invoke(bootstrap, "UpdateSaveSelectAnimation", 1f);
                Get<GameObject>(bootstrap, "saveSelectRoot").GetComponentsInChildren<Button>()
                    .Single(button => button.name == (saveSelectCase == 1 ? "Next Slot" : "Previous Slot"))
                    .onClick.Invoke();
                Require(Get<int>(bootstrap, "selectedSaveSlot") ==
                    (saveSelectCase == 1 ? 1 : saveSelectCase == 2 ? 0 : 2),
                    "Save-selection arrow did not select the expected slot.");
            }
            homeUiCaptureAfter = now + 1;
            stage = 1;
        }

        private static void SelectSaveLoadingFixture(LovePlusDemoBootstrap bootstrap, int index)
        {
            Set(bootstrap, "selectedSaveSlot", index);
            Set(bootstrap, "previousSaveSlot", index);
            Invoke(bootstrap, "RefreshSaveSelect");
        }

        private static void VerifyLoadedMailbox(LovePlusDemoBootstrap bootstrap, int expectedCount)
        {
            var loaded = Get<LovePlusPersistentSession>(bootstrap, "persistentSession");
            var box = loaded.Progression.FriendMode.Communications;
            Require(box.Mail.Count == expectedCount, "File selection loaded the wrong mailbox data.");
            var ui = Get<LovePlusFriendMailUi>(bootstrap, "friendMailUi");
            Require(ReferenceEquals(Get<LovePlusPersistentSession>(ui, "session"), loaded),
                "Mailbox still owns the previous file-selection session.");
            ui.ShowInbox();
            var content = ui.GetComponentsInChildren<RectTransform>()
                .Single(rect => rect.name == "Inbox Content");
            Require(content.childCount == expectedCount,
                $"Mailbox retained rows after actual file selection: expected={expectedCount}, rendered={content.childCount}.");
            if (expectedCount == 0)
                Require(ui.GetComponentsInChildren<Text>().Any(text => text.text == "没有收到的邮件"),
                    "Empty loaded slot must show the empty inbox.");
            Debug.Log($"LOVEPLUS_MAIL_SLOT_SWITCH_OK: case={saveSelectCase}, count={expectedCount}");
        }

        private static void ShowTitle(LovePlusDemoBootstrap bootstrap, LovePlusTitlePresentationController title)
        {
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "fixtures"));
            var session = new LovePlusPersistentSession(store, "girl-" + heroine);
            session.Progression.OpeningProfile.SetCharacter(heroine);
            session.Save();
            var restored = new LovePlusPersistentSession(store, "girl-" + heroine);
            Require(restored.TryLoad(), "Fixture save did not load.");
            Set(bootstrap, "persistentSession", restored);
            title.Hide();
            Invoke(bootstrap, "ShowTitle");
            deadline = EditorApplication.timeSinceStartup + 90;
        }

        private static void PresentResult(LovePlusDemoBootstrap bootstrap)
        {
            resultStarted = EditorApplication.timeSinceStartup;
            var root = Get<GameObject>(bootstrap, "normalResultRoot");
            root.SetActive(true);
            var presenter = Get<LovePlusNormalActionResultPresenter>(bootstrap, "normalResultPresenter");
            var content = LovePlusStoryModeDemoContent.Create();
            var result = new LovePlusNormalActionResolver(content).ResolveAndApply(
                new LovePlusScheduleAction(0x03), new ScenarioGameState());
            Set(presenter, "continueAction", (Action)(() => { }));
            resultLoadingCount = bootstrap.GetComponent<LovePlusStartupSequenceController>().LoadingPresentationCount;
            presenter.Present(result, Get<UnityScenarioAudioSink>(bootstrap, "audioPresentation"),
                heroine, 4);
            deadline = EditorApplication.timeSinceStartup + 90;
        }

        private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private).GetValue(owner);
        private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Private).SetValue(owner, value);
        private static void Invoke(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Private).Invoke(owner, args);
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static void Finish()
        {
            if (stopping) return;
            stopping = true;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
    }
}
