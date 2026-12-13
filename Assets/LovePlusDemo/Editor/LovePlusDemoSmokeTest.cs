using System;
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
    public static class LovePlusDemoSmokeTest
    {
        private const string ScenePath = "Assets/LovePlusDemo/Scenes/LovePlusDemo.unity";
        private const double StageTimeoutSeconds = 240.0;
        private static int stage;
        private static int dialogueAdvances;
        private static int openingChoices;
        private static int normalResults;
        private static bool sawDayCompleteRoom;
        private static double nextActionTime;
        private static double stageDeadline;
        private static bool stopping;
        private static string failure;
        private static bool profileFlowOnly;
        private static bool profileCancelVerified;
        private static bool profileSaved, openingEntryCover, openingRoomCover;
        private static int friendIntroductionPages, friendMailStep;

        public static void RunProfileEntryFlowFromCommandLine()
        {
            profileFlowOnly = true;
            Run();
        }


        public static void Run()
        {
            Directory.CreateDirectory(Path.Combine(
                Directory.GetCurrentDirectory(), "Logs", "Screenshots"));
            EditorSceneManager.OpenScene(ScenePath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                stage = 0;
                profileCancelVerified = false;
                profileSaved = openingEntryCover = openingRoomCover = false;
                friendIntroductionPages = friendMailStep = 0;
                dialogueAdvances = 0;
                openingChoices = 0;
                normalResults = 0;
                sawDayCompleteRoom = false;
                stopping = false;
                failure = null;
                nextActionTime = EditorApplication.timeSinceStartup + 1.5;
                stageDeadline = EditorApplication.timeSinceStartup + StageTimeoutSeconds;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                if (failure != null)
                {
                    Debug.LogError($"LOVEPLUS_DEMO_SMOKE_FAILED: {failure}");
                    EditorApplication.Exit(1);
                    return;
                }
                Debug.Log("LOVEPLUS_DEMO_SMOKE_COMPLETE");
                EditorApplication.Exit(0);
            }
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < nextActionTime)
            {
                return;
            }

            try
            {
                switch (stage)
                {
                    case 0:
                        var titleTouch = FindActiveButton("Touch Anywhere Fullscreen");
                        var titleTouchGroup = titleTouch == null
                            ? null
                            : titleTouch.transform.parent.GetComponent<CanvasGroup>();
                        if (titleTouch == null || !titleTouch.interactable ||
                            titleTouchGroup == null || !titleTouchGroup.interactable)
                        {
                            WaitForReady("title initialization");
                            return;
                        }
                        Capture("01-title.png");
                        titleTouch.onClick.Invoke();
                        AdvanceStage(0.7);
                        return;
                    case 1:
                        if (FindActiveButton("Button", "Title Menu Button 2") == null)
                        {
                            WaitForReady("main-menu transition");
                            return;
                        }
                        Capture("02-main-menu.png");
                        for (var selection = 1; selection <= 6; selection++)
                        {
                            RequireButton("Button", $"Title Menu Button {selection}");
                        }
                        RequireButton("Button", "Title Menu Button 2").onClick.Invoke();
                        AdvanceStage(0.5);
                        return;
                    case 2:
                        SubmitNewGameProfile();
                        return;
                    case 3:
                        if (!VerifyInitialProfileSave()) return;
                        DriveOpeningDialogue();
                        return;
                    case 4:
                        CommitStorySchedule();
                        return;
                    case 5:
                        DriveScheduledEvent();
                        return;
                    case 6:
                        DriveNormalResults();
                        return;
                    default:
                        Finish();
                        return;
                }
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
                Finish();
            }
        }

        private static void SubmitNewGameProfile()
        {
            var fileSelect = FindActiveButton("Confirm Selected Slot");
            if (fileSelect != null)
            {
                Capture("03-save-file-select.png");
                fileSelect.onClick.Invoke();
                nextActionTime = EditorApplication.timeSinceStartup + 0.25;
                return;
            }
            var overwrite = FindActiveButton("Button", "继续新游戏");
            if (overwrite != null)
            {
                overwrite.onClick.Invoke();
                nextActionTime = EditorApplication.timeSinceStartup + 0.25;
                return;
            }
            var welcome = FindActiveButton("Information Confirm", "New Game Welcome Information");
            if (welcome != null)
            {
                if (FindActiveButton("Profile Confirm") != null)
                    throw new InvalidOperationException("Profile entry must wait for welcome acknowledgement.");
                Capture("03-new-game-welcome.png");
                welcome.onClick.Invoke();
                nextActionTime = EditorApplication.timeSinceStartup + 0.25;
                return;
            }
            var start = FindActiveButton("Profile Confirm");
            if (start == null)
            {
                WaitForReady("new-game profile screen");
                return;
            }
            if (profileFlowOnly && !profileCancelVerified)
            {
                RequireButton("Profile Cancel").onClick.Invoke();
                if (FindActiveButton("Profile Confirm") != null)
                    throw new InvalidOperationException("Cancel must leave the profile page.");
                profileCancelVerified = true;
                nextActionTime = EditorApplication.timeSinceStartup + .25;
                return;
            }
            ValidateProfileItemCards();
            var inputs = Resources.FindObjectsOfTypeAll<InputField>();
            var family = inputs.First(value => value.name == "姓 Input" &&
                value.gameObject.activeInHierarchy);
            family.text = "王▲";
            family.onEndEdit.Invoke(family.text);
            RequireButton("姓读音 Choice").onClick.Invoke();
            RequireButton("さ").onClick.Invoke();
            RequireButton("と").onClick.Invoke();
            RequireButton("う").onClick.Invoke();
            RequireButton("候选").onClick.Invoke();
            RequireButton("さとう").onClick.Invoke();
            var given = inputs.First(value => value.name == "名 Input" &&
                value.gameObject.activeInHierarchy);
            given.text = "Alex🎮";
            if (given.text != "Alex")
            {
                throw new InvalidOperationException("Profile input must stop at four text elements.");
            }
            given.onEndEdit.Invoke(given.text);
            RequireButton("名读音 Choice").onClick.Invoke();
            RequireButton("た").onClick.Invoke();
            RequireButton("ろ").onClick.Invoke();
            RequireButton("う").onClick.Invoke();
            RequireButton("候选").onClick.Invoke();
            RequireButton("たろう").onClick.Invoke();
            RequireButton("生日 Choice").onClick.Invoke();
            RequireButton("Dismiss Profile Picker On Background").onClick.Invoke();
            if (FindActiveButton("6月") != null)
            {
                throw new InvalidOperationException(
                    "Tapping outside the profile picker must close it.");
            }
            RequireButton("生日 Choice").onClick.Invoke();
            RequireButton("6月").onClick.Invoke();
            RequireButton("7日").onClick.Invoke();
            RequireButton("血型 Choice").onClick.Invoke();
            RequireButton("B型").onClick.Invoke();
            RequireButton("出生地 Choice").onClick.Invoke();
            RequireButton("関東").onClick.Invoke();
            RequireButton("東京都").onClick.Invoke();
            var handle = inputs.First(value => value.name == "HN Input" &&
                value.gameObject.activeInHierarchy);
            // HN is required: confirm stays disabled until the user supplies it.
            if (start.interactable) throw new InvalidOperationException("Incomplete profile must disable confirm.");
            start.onClick.Invoke();
            AssertProfileInputReceivesTap(handle);
            handle.text = "HN▼";
            handle.onEndEdit.Invoke(handle.text);
            if (!start.interactable) throw new InvalidOperationException("Complete profile must enable confirm immediately.");
            Capture("03b-new-game-profile.png");
            var saveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            start.onClick.Invoke();
            RequireButton("Myroom Save No Button").onClick.Invoke();
            Require(start.gameObject.activeInHierarchy && handle.text == "HN▼",
                "Declining the profile must return to the completed form.");
            if (profileFlowOnly && !string.IsNullOrEmpty(saveRoot))
                Require(!Directory.EnumerateFiles(saveRoot, "save??.json").Any(), "Declining the profile wrote a story save.");
            start.onClick.Invoke();
            RequireButton("Myroom Save Yes Button").onClick.Invoke();
            Require(UnityEngine.Object.FindObjectsOfType<LovePlusLoadingSpinner>()
                .Any(spinner => spinner.gameObject.activeInHierarchy && spinner.name == "Myroom Save Indicator"),
                "Confirming the profile did not immediately display saving progress.");
            AdvanceStage(.01);
        }

        private static bool VerifyInitialProfileSave()
        {
            if (profileSaved) return true;
            var transition = UnityEngine.Object.FindObjectOfType<LovePlusScreenTransition>();
            openingEntryCover |= transition?.IsRunning == true &&
                transition.CurrentColor == LovePlusScreenTransition.TransitionColor.White;
            if (profileFlowOnly && transition?.Phase == LovePlusScreenTransition.TransitionPhase.Revealing)
            {
                var runtime = UnityEngine.Object.FindObjectOfType<ScenarioRuntimeDriver>()?.Runtime;
                var screen = UnityEngine.Object.FindObjectOfType<UnityScenarioScreenSink>();
                var background = UnityEngine.Object.FindObjectOfType<LovePlusBackgroundPresentationController>();
                Require(runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue &&
                    !screen.IsFading && screen.OverlayAlpha == 0f &&
                    !background.IsLoading && background.HasPublishedBackground,
                    $"New-game white cover revealed before the first P000 line: ticket={runtime?.PendingTicket}, " +
                    $"fade={screen.IsFading}, alpha={screen.OverlayAlpha}, backgroundLoading={background.IsLoading}, " +
                    $"backgroundPublished={background.HasPublishedBackground}.");
            }
            if (transition?.IsRunning == true || FindActiveButton("Advance Dialogue") == null)
            {
                WaitForReady("initial save, white cover and P000");
                nextActionTime = EditorApplication.timeSinceStartup + .02;
                return false;
            }
            Require(openingEntryCover, "The profile did not use a fullscreen white transition.");
            var saveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            if (profileFlowOnly && !string.IsNullOrEmpty(saveRoot))
            {
                var slot = Path.GetFileNameWithoutExtension(Directory.EnumerateFiles(saveRoot, "save??.json").Single());
                var saved = LovePlusSaveCodec.Restore(new LovePlusJsonSaveStore(saveRoot).Load(slot));
                Require(saved.StoryMode.Phase == LovePlusStoryModePhase.Opening && saved.StoryMode.Profile.HandleName == "HN▼",
                    "Cold reading the initial save did not restore the confirmed profile and P000 entry.");
            }
            profileSaved = true;
            return true;
        }

        public static void RunAudioTransitionWaitFromCommandLine()
        {
            var host = new GameObject("Audio Transition Wait Test");
            host.SetActive(false);
            try
            {
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
                var audio = host.AddComponent<LovePlus.Scenario.UnityScenarioAudioSink>();
                typeof(LovePlus.Scenario.UnityScenarioAudioSink)
                    .GetField("activeFadeCount", flags).SetValue(audio, 1);
                typeof(LovePlusDemoBootstrap).GetField("audioPresentation", flags)
                    .SetValue(bootstrap, audio);
                var barrier = (LovePlus.Scenario.ScenarioAllPresentationBarrier)
                    typeof(LovePlusDemoBootstrap).GetProperty("AllPresentationBarrier", flags)
                        .GetValue(bootstrap);
                if (!audio.IsFading || barrier.CreateWaitTicket() != null)
                {
                    throw new InvalidOperationException(
                        "cmdAllWait must let an environment audio fade continue without blocking the scene.");
                }
                var sprites = host.AddComponent<LovePlusEventSpritePresentationController>();
                typeof(LovePlusEventSpritePresentationController).GetField("loading", flags)
                    .SetValue(sprites, true);
                typeof(LovePlusDemoBootstrap).GetField("eventSpritePresentation", flags)
                    .SetValue(bootstrap, sprites);
                var ticket = barrier.CreateWaitTicket();
                if (ticket == null || barrier.IsComplete(ticket))
                {
                    throw new InvalidOperationException("Scene resources must still block cmdAllWait.");
                }
                typeof(LovePlusEventSpritePresentationController).GetField("loading", flags)
                    .SetValue(sprites, false);
                if (!barrier.IsComplete(ticket) || !audio.IsFading)
                {
                    throw new InvalidOperationException("Scene must resume while audio is still fading.");
                }
                Debug.Log("LOVEPLUS_AUDIO_TRANSITION_WAIT_OK");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // Isolated UI regression: does not load content or write a save slot.
        public static void RunProfileInputFromCommandLine()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnProfileInputPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        private static void OnProfileInputPlayModeChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode)
            {
                return;
            }
            EditorApplication.playModeStateChanged -= OnProfileInputPlayModeChanged;
            try
            {
                CheckProfileInput();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void CheckProfileInput()
        {
            var host = new GameObject("Profile Input Test");
            host.SetActive(false);
            var canvasRoot = new GameObject("Profile Test Canvas",
                typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            var scaler = canvasRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(256f, 512f);
            scaler.matchWidthOrHeight = 1f;
            var events = new GameObject("Profile Test Events", typeof(EventSystem));
            try
            {
                var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var type = typeof(LovePlusDemoBootstrap);
                var canvas = canvasRoot.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                type.GetField("canvas", flags).SetValue(bootstrap, canvas);
                type.GetField("uiFont", flags).SetValue(bootstrap,
                    Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                type.GetMethod("CreateNewGameScreen", flags).Invoke(bootstrap, null);
                var form = (GameObject)type.GetField("newGameRoot", flags).GetValue(bootstrap);
                form.SetActive(true);
                var handle = (InputField)type.GetField("handleNameInput", flags).GetValue(bootstrap);
                var readyAt = EditorApplication.timeSinceStartup + 0.5;
                EditorApplication.update += ValidateAfterLayout;
                void ValidateAfterLayout()
                {
                    if (EditorApplication.timeSinceStartup < readyAt)
                    {
                        return;
                    }
                    EditorApplication.update -= ValidateAfterLayout;
                    var exitCode = 0;
                    try
                    {
                        LovePlusProfileInputCapture.CaptureMatrix(bootstrap, events.GetComponent<EventSystem>(), canvas);
                        ValidateProfileItemCards();
                        AssertProfileInputReceivesTap(handle, events.GetComponent<EventSystem>());
                        type.GetMethod("SubmitNewGame", flags).Invoke(bootstrap, null);
                        AssertProfileInputReceivesTap(handle, events.GetComponent<EventSystem>());
                        Debug.Log("LOVEPLUS_PROFILE_INPUT_SMOKE_COMPLETE");
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception);
                        exitCode = 1;
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(canvasRoot);
                        UnityEngine.Object.DestroyImmediate(events);
                        UnityEngine.Object.DestroyImmediate(host);
                    }
                    EditorApplication.Exit(exitCode);
                }
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(canvasRoot);
                UnityEngine.Object.DestroyImmediate(events);
                UnityEngine.Object.DestroyImmediate(host);
                throw;
            }
        }

        private static void AssertProfileInputReceivesTap(InputField handle, EventSystem eventSystem = null)
        {
            Canvas.ForceUpdateCanvases();
            eventSystem = eventSystem ?? EventSystem.current;
            var canvas = handle.GetComponentInParent<Canvas>();
            var pointer = new PointerEventData(eventSystem)
            {
                position = RectTransformUtility.WorldToScreenPoint(
                    canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,
                    handle.transform.position)
            };
            var hits = new List<RaycastResult>();
            handle.GetComponentInParent<GraphicRaycaster>().Raycast(pointer, hits);
            if (hits.Count == 0 ||
                ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) !=
                handle.gameObject)
            {
                throw new InvalidOperationException(
                    "HN tap blocked by " +
                    (hits.Count == 0 ? "no raycast target" : hits[0].gameObject.name));
            }
        }

        private static void ValidateProfileItemCards()
        {
            var rows = Resources.FindObjectsOfTypeAll<RectTransform>()
                .Where(value => value.gameObject.activeInHierarchy &&
                    value.name.StartsWith("Profile Item ", StringComparison.Ordinal)).ToArray();
            var groups = Resources.FindObjectsOfTypeAll<LovePlusRoundedRectGraphic>()
                .Where(value => value.gameObject.activeInHierarchy &&
                    value.name.StartsWith("Profile Group ", StringComparison.Ordinal)).ToArray();
            if (rows.Length != 8 || groups.Length != 6)
                throw new InvalidOperationException("Profile needs eight rows in six stationery groups.");
            foreach (var row in rows)
            {
                if (row.Find("Profile Label Paper") == null ||
                    row.GetComponentsInChildren<Selectable>().Length != 2)
                    throw new InvalidOperationException("Profile row must have independently tappable label/value: " + row.name);
            }
            foreach (var name in new[] { "Profile Confirm", "Profile Cancel" })
            {
                var button = RequireButton(name);
                if (!(button is LovePlusTexturedButton) || button.GetComponent<LovePlusArcButtonGraphic>() == null)
                    throw new InvalidOperationException("Profile footer must use the common arced component.");
            }
        }

        private static void DriveOpeningDialogue()
        {
            var transition = UnityEngine.Object.FindObjectOfType<LovePlusScreenTransition>();
            if (transition?.IsRunning == true)
            {
                openingRoomCover |= transition.CurrentColor == LovePlusScreenTransition.TransitionColor.White;
                nextActionTime = EditorApplication.timeSinceStartup + .02;
                return;
            }
            var tutorial = FindActiveButton("Information Confirm", "Tutorial Page " + (friendIntroductionPages + 1));
            if (tutorial != null && tutorial.GetComponentInParent<LovePlusInformationDialog>()?.transform.parent.name ==
                "Friend Introduction Tutorial")
            {
                Require(openingRoomCover, "P000 did not use the white transition before the first room.");
                friendIntroductionPages++;
                Capture($"04-friend-introduction-page-{friendIntroductionPages}.png");
                tutorial.onClick.Invoke();
                nextActionTime = EditorApplication.timeSinceStartup + .1;
                return;
            }
            if (profileFlowOnly && friendIntroductionPages == 3 && VerifyFriendMailAfterOpening()) return;
            var roomScheduleBar = UnityEngine.Object
                .FindObjectsOfType<LovePlusMyroomButtonAnimator>()
                .FirstOrDefault(animator =>
                    animator.gameObject.activeInHierarchy &&
                    animator.name == "Room Bar main_btn00");
            if (roomScheduleBar != null)
            {
                Require(friendIntroductionPages == 3, "The initial Friend tutorial did not show all three pages.");
                RequireRoomVisuals(
                    roomScheduleBar,
                    sleeping: false,
                    telephoneEnabled: false);
                Capture("04a-myroom-after-p000.png");
                roomScheduleBar.ConfirmForAutomation();
                nextActionTime = EditorApplication.timeSinceStartup + 1.0;
                return;
            }
            if (FindActiveButton("Button", "决定") != null)
            {
                Capture("04-story-schedule-after-p000.png");
                AdvanceStage(0.25);
                return;
            }
            var advance = FindActiveButton("Advance Dialogue");
            if (advance != null && advance.interactable)
            {
                advance.onClick.Invoke();
                dialogueAdvances++;
                if (dialogueAdvances > 500)
                {
                    throw new UnityException("p000 did not finish within 500 advances.");
                }
                nextActionTime = EditorApplication.timeSinceStartup + 0.05;
                return;
            }
            Button choice;
            if (openingChoices == 0)
            {
                choice = FindActiveButton("Scenario Choice 1");
            }
            else if (openingChoices == 1)
            {
                choice = FindActiveButton("Scenario Choice 2");
            }
            else
            {
                choice = FindActiveButtonByTextFragment("姊崎宁宁") ??
                    FindActiveButton("Scenario Choice 1");
            }
            if (choice != null)
            {
                choice.onClick.Invoke();
                openingChoices++;
                nextActionTime = EditorApplication.timeSinceStartup + 0.1;
                return;
            }
            WaitForReady("p000 dialogue, choice, or Story Mode schedule");
        }

        private static bool VerifyFriendMailAfterOpening()
        {
            var mail = UnityEngine.Object.FindObjectOfType<LovePlusFriendMailUi>();
            if (friendMailStep == 0)
            {
                var menu = UnityEngine.Object.FindObjectsOfType<LovePlusMyroomButtonAnimator>()
                    .SingleOrDefault(item => item.name == "Room Bar main_btn01");
                if (menu == null) return false;
                menu.ConfirmForAutomation();
                friendMailStep++;
            }
            else if (friendMailStep == 1)
            {
                var help = FindActiveButton("Information Confirm", "Room Help 9");
                if (help != null) help.onClick.Invoke();
                if (mail?.CurrentPage == LovePlusFriendMailUi.Page.Menu)
                {
                    Require(RequireButton("Pts_MailBtn00") is LovePlusIconMenuItem &&
                        RequireButton("Pts_MailBtn01") is LovePlusIconMenuItem write && write.IsInteractable(),
                        "Both Friend mail menu entries must use the enabled shared skin.");
                    RequireButton("Pts_MailBtn01").onClick.Invoke();
                    friendMailStep++;
                }
            }
            else if (mail?.CurrentPage == LovePlusFriendMailUi.Page.Contacts)
            {
                Require(mail.GetComponentsInChildren<Button>().Single().name == "返回",
                    "Write Mail without contacts must have only its Back action.");
                mail.GetComponentsInChildren<Button>().Single().onClick.Invoke();
                Require(mail.CurrentPage == LovePlusFriendMailUi.Page.Menu, "Write Mail Back did not return to the menu.");
                Debug.Log("LOVEPLUS_PROFILE_FLOW_OK: confirmed save, P000, first Friend tutorial and empty Write Mail");
                Finish();
            }
            WaitForReady("Friend mail without contacts");
            return true;
        }

        private static void CommitStorySchedule()
        {
            for (var slot = 1; slot <= 4; slot++)
            {
                var select = RequireButton("Select", $"Story Schedule Slot {slot}");
                var clicks = slot == 1 ? 6 : 1;
                for (var index = 0; index < clicks; index++)
                {
                    select.onClick.Invoke();
                }
            }
            Capture("05-four-slot-schedule.png");
            dialogueAdvances = 0;
            RequireButton("Button", "决定").onClick.Invoke();
            AdvanceStage(0.25);
        }

        private static void DriveScheduledEvent()
        {
            if (FindNormalResultButton() != null)
            {
                Capture("07-first-normal-result.png");
                AdvanceStage(0.25);
                return;
            }
            // A fully event-filled original schedule can settle all four
            // slots without ever opening the ordinary-result presenter.
            // Reaching Myroom is the authoritative day-complete boundary.
            if (UnityEngine.Object.FindObjectsOfType<LovePlusMyroomButtonAnimator>()
                .Any(animator => animator.gameObject.activeInHierarchy &&
                    animator.name == "Room Bar main_btn00"))
            {
                AdvanceStage(0.1);
                return;
            }
            var choice = FindActiveButton("Scenario Choice 1");
            if (choice != null)
            {
                choice.onClick.Invoke();
                nextActionTime = EditorApplication.timeSinceStartup + 0.1;
                return;
            }
            var advance = FindActiveButton("Advance Dialogue");
            if (advance != null && advance.interactable)
            {
                if (dialogueAdvances == 0)
                {
                    Capture("06-scheduled-event.png");
                }
                advance.onClick.Invoke();
                dialogueAdvances++;
                nextActionTime = EditorApplication.timeSinceStartup + 0.05;
                return;
            }
            WaitForReady("scheduled event completion or first normal result");
        }

        private static void DriveNormalResults()
        {
            var roomScheduleBar = UnityEngine.Object
                .FindObjectsOfType<LovePlusMyroomButtonAnimator>()
                .FirstOrDefault(animator =>
                    animator.gameObject.activeInHierarchy &&
                    animator.name == "Room Bar main_btn00");
            if (roomScheduleBar != null)
            {
                var sleeping = RoomMenuLabel(roomScheduleBar) == "睡觉";
                RequireRoomVisuals(
                    roomScheduleBar,
                    sleeping,
                    telephoneEnabled: false);
                if (!sawDayCompleteRoom)
                {
                    Require(
                        sleeping,
                        "final event must return to Myroom with the sleep action");
                    sawDayCompleteRoom = true;
                    Capture("09-day-complete-myroom.png");
                }
                else
                {
                    Require(
                        !sleeping,
                        "sleep must advance to the next day's schedule action");
                    Capture("10-next-day-myroom.png");
                }
                roomScheduleBar.ConfirmForAutomation();
                nextActionTime = EditorApplication.timeSinceStartup + 1.0;
                return;
            }
            var nextDay = FindActiveButton("Button", "决定");
            if (nextDay != null)
            {
                Require(
                    sawDayCompleteRoom,
                    "the smoke flow skipped the day-complete sleep state");
                Capture("11-next-day-schedule.png");
                Finish();
                return;
            }
            var continueButton = FindNormalResultButton();
            if (continueButton == null)
            {
                WaitForReady("remaining normal result or next-day schedule");
                return;
            }
            var continueLabel = continueButton.transform.parent
                .Find("Label")
                ?.GetComponent<Text>();
            if (continueLabel == null ||
                !string.Equals(continueLabel.text, "继续", StringComparison.Ordinal))
            {
                continueButton.onClick.Invoke();
                nextActionTime = EditorApplication.timeSinceStartup + 0.1;
                return;
            }
            normalResults++;
            Capture($"08-normal-result-{normalResults}.png");
            continueButton.onClick.Invoke();
            nextActionTime = EditorApplication.timeSinceStartup + 0.1;
        }

        private static void AdvanceStage(double delaySeconds)
        {
            stage++;
            stageDeadline = EditorApplication.timeSinceStartup + StageTimeoutSeconds;
            nextActionTime = EditorApplication.timeSinceStartup + delaySeconds;
        }

        private static void WaitForReady(string description)
        {
            if (EditorApplication.timeSinceStartup >= stageDeadline)
            {
                throw new UnityException($"Timed out waiting for {description}.");
            }
            nextActionTime = EditorApplication.timeSinceStartup + 0.5;
        }

        private static void Finish()
        {
            EditorApplication.update -= Tick;
            stopping = true;
            EditorApplication.isPlaying = false;
        }

        private static void Capture(string filename)
        {
            var path = Path.Combine(
                Directory.GetCurrentDirectory(), "Logs", "Screenshots", filename);
            ScreenCapture.CaptureScreenshot(path, 2);
            Debug.Log($"LOVEPLUS_DEMO_CAPTURE: {path}");
        }

        private static Button RequireButton(string name, string parentName = null)
        {
            return FindActiveButton(name, parentName) ??
                throw new UnityException(
                    $"Smoke test could not find active button {parentName}/{name}");
        }

        private static Button FindActiveButton(string name, string parentName = null)
        {
            return Resources.FindObjectsOfTypeAll<Button>()
                .FirstOrDefault(candidate =>
                    candidate.gameObject.scene.IsValid() &&
                    candidate.gameObject.activeInHierarchy &&
                    candidate.name == name &&
                    (parentName == null || candidate.transform.parent.name == parentName));
        }

        private static Button FindActiveButtonByTextFragment(string fragment)
        {
            return Resources.FindObjectsOfTypeAll<Button>()
                .FirstOrDefault(candidate =>
                {
                    if (!candidate.gameObject.scene.IsValid() ||
                        !candidate.gameObject.activeInHierarchy)
                    {
                        return false;
                    }
                    var label = candidate.GetComponentInChildren<Text>(true);
                    return label != null && label.text.Contains(fragment);
                });
        }

        private static Button FindNormalResultButton() =>
            FindActiveButton("Button", "跳过");

        private static void RequireRoomVisuals(
            LovePlusMyroomButtonAnimator primary,
            bool sleeping,
            bool telephoneEnabled)
        {
            Require(
                RoomMenuLabel(primary) == (sleeping ? "睡觉" : "日程"),
                sleeping
                    ? "Myroom primary action must use the sleep icon"
                    : "Myroom primary action must use the schedule icon");

            var telephone = UnityEngine.Object
                .FindObjectsOfType<LovePlusMyroomButtonAnimator>()
                .FirstOrDefault(animator =>
                    animator.gameObject.activeInHierarchy &&
                    animator.name == "Room Bar main_btn02");
            Require(
                telephone != null && telephone.Interactable == telephoneEnabled,
                $"telephone enabled state must be {telephoneEnabled}");

            var background = Resources.FindObjectsOfTypeAll<Image>()
                .FirstOrDefault(image =>
                    image.gameObject.scene.IsValid() &&
                    image.gameObject.activeInHierarchy &&
                    image.name == "Room Background (rotated source)");
            Require(
                background != null && background.sprite != null,
                "Myroom must resolve an original selector-489 background");
        }

        private static string RoomMenuLabel(LovePlusMyroomButtonAnimator item) =>
            item.GetComponentInChildren<LovePlusIconMenuItem>().Label.text.Replace(" ", string.Empty);

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new UnityException(message);
            }
        }
    }
}
