using System;
using System.Linq;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using LovePlus.Scenario;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDialogueWindowLayoutSmokeTest
    {
        private const string ScenePath = "Assets/LovePlusDemo/Scenes/LovePlusDemo.unity";
        private static bool commandLine;
        private static bool stopping;
        private static string failure;
        private static double inspectAt;
        private static double deadline;
        private static bool previousStartup, previousOptionsEnabled;
        private static EnterPlayModeOptions previousOptions;
        private static string previousSaveRoot;
        private static bool testChoiceLifetime;

        [MenuItem("LovePlus/Demo/Run Dialogue Window Layout Smoke Test")]
        public static void Run()
        {
            Start(false);
        }

        public static void RunFromCommandLine()
        {
            Start(true);
        }

        public static void RunChoiceLifetimeFromCommandLine() => Start(true, true);

        private static void Start(bool fromCommandLine, bool choiceLifetime = false)
        {
            testChoiceLifetime = choiceLifetime;
            commandLine = fromCommandLine;
            stopping = false;
            failure = null;
            previousStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            //Frame-budgeted model imports need the normal asynchronous startup.
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            previousSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.GetFullPath(
                "build/dialogue-layout-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "/saves"));
            EditorSceneManager.OpenScene(ScenePath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            AssetDatabase.DisallowAutoRefresh();
            EditorApplication.LockReloadAssemblies();
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                inspectAt = EditorApplication.timeSinceStartup + 0.5;
                deadline = EditorApplication.timeSinceStartup + 600;
                EditorApplication.update += InspectWhenReady;
                return;
            }
            if (state != PlayModeStateChange.EnteredEditMode || !stopping)
            {
                return;
            }

            EditorApplication.UnlockReloadAssemblies();
            AssetDatabase.AllowAutoRefresh();
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = previousStartup;
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", previousSaveRoot);
            EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
            EditorSettings.enterPlayModeOptions = previousOptions;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            if (failure != null)
            {
                Debug.LogError("LOVEPLUS_DIALOGUE_WINDOW_LAYOUT_FAILED: " + failure);
                if (commandLine)
                {
                    EditorApplication.Exit(1);
                }
                return;
            }

            Debug.Log("LOVEPLUS_DIALOGUE_WINDOW_LAYOUT_OK");
            if (commandLine)
            {
                EditorApplication.Exit(0);
            }
        }

        private static void InspectWhenReady()
        {
            if (EditorApplication.timeSinceStartup < inspectAt)
            {
                return;
            }

            var bootstrap = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
            var initialized = bootstrap != null && (bool)typeof(LovePlusDemoBootstrap)
                .GetField("demoInitialized", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(bootstrap);
            if (!initialized && EditorApplication.timeSinceStartup < deadline) return;

            EditorApplication.update -= InspectWhenReady;
            try
            {
                if (!initialized) throw new InvalidOperationException("Dialogue UI asynchronous startup timed out.");
                var transforms = UnityEngine.Object.FindObjectsOfType<RectTransform>(true);
                var worldCamera = UnityEngine.Object.FindObjectsOfType<Camera>(true)
                    .Single(value => value.name == "Character Camera");
                RequireColor(worldCamera.backgroundColor, Color.black,
                    "empty scenario camera clear color");
                var pauseText = new LovePlus.Scenario.LovePlusDialogueTextResolver(
                        LovePlus.Scenario.LovePlusDialogueProfile.CreateDemo())
                    .Resolve("　　　　　　　・\n　　　　　　　・\n　　　　　　　・", false)
                    .Text;
                if (pauseText != "・\n・\n・")
                {
                    throw new InvalidOperationException(
                        "Localized p900 pause marker lost its three rows: " +
                        pauseText.Replace("\n", "\\n"));
                }
                var dialogueUi = RequireRect(transforms, "Dialogue UI");
                dialogueUi.gameObject.SetActive(true);
                var sceneCaption = dialogueUi
                    .GetComponentsInChildren<Text>(true)
                    .Single(value => value.name == "Scene Caption");
                if (sceneCaption.text != "学习中")
                {
                    throw new InvalidOperationException(
                        "LPM info-plate status did not use localized TextResource " +
                        $"item 0x4000:42: {sceneCaption.text}");
                }

                var frameCenter = RequireRect(transforms, "Dialogue Frame Center");
                var expandedWindow = RequireRect(transforms, "Original Dialogue Window");
                var frameLeft = RequireRect(transforms, "Dialogue Frame Left Arc");
                var frameRight = RequireRect(transforms, "Dialogue Frame Right Arc");
                var nameLeft = RequireRect(transforms, "Speaker Name Plate Left");
                var nameCenter = RequireRect(transforms, "Speaker Name Plate Center");
                var nameRight = RequireRect(transforms, "Speaker Name Plate Right");
                var nameChevron = RequireRect(transforms, "Name Plate Chevron");
                var nameChevronButton = RequireRect(
                    transforms, "Name Plate Chevron Button");
                var speaker = RequireRect(transforms, "Speaker");
                var speakerFallback = RequireRect(transforms, "Speaker Fallback Glyph");
                var lineViewport = RequireRect(transforms, "Dialogue Line Viewport");
                var line = RequireRect(transforms, "Line");
                var next = expandedWindow.Find("Next") as RectTransform;
                if (next == null)
                {
                    throw new InvalidOperationException(
                        "Expanded dialogue window is missing its Next indicator.");
                }
                var auto = RequireRect(transforms, "Auto Mode");
                var autoButton = RequireRect(transforms, "Auto Mode Button");
                var autoPlayIcon = RequireRect(transforms, "Auto Mode Play Icon");
                var presenter = UnityEngine.Object.FindObjectOfType<LovePlusDialoguePresenter>();
                var presentation = UnityEngine.Object.FindObjectOfType<LovePlus.Scenario.UnityScenarioPresentationSink>();
                var toggle = autoButton.GetComponent<Button>();
                if (presenter == null || presentation == null || toggle == null)
                    throw new InvalidOperationException("Dialogue autoplay binding is missing.");
                if (presenter.AutoModeEnabled) toggle.onClick.Invoke();
                toggle.onClick.Invoke(); // Set the player's preference before the script takes control.
                presentation.SetForceAutoMessage(true);
                if (!presenter.AutoModeEnabled || !presenter.ForceAutoMessage ||
                    presenter.NativeMessageInputAllowed || toggle.gameObject.activeSelf || auto.gameObject.activeSelf)
                    throw new InvalidOperationException("Native519 did not lock and hide the dialogue AUTO control.");
                toggle.onClick.Invoke();
                presentation.SetForceAutoMessage(false);
                if (!presenter.AutoModeEnabled || presenter.ForceAutoMessage ||
                    !toggle.gameObject.activeSelf || !auto.gameObject.activeSelf)
                    throw new InvalidOperationException("Clearing native519 did not restore the player's AUTO control.");
                toggle.onClick.Invoke();
                presentation.SetForceAutoMessage(true);
                toggle.onClick.Invoke();
                presentation.SetForceAutoMessage(false);
                if (presenter.AutoModeEnabled)
                    throw new InvalidOperationException("A forced interval changed the player's manual AUTO preference.");
                var collapsedBar = RequireRect(transforms, "Collapsed Dialogue Bar");
                var collapsedCenter = RequireRect(
                    transforms, "Collapsed Dialogue Tab Center");
                var collapsedArrow = RequireRect(transforms, "Collapsed Dialogue Arrow");
                var collapsedTransition = RequireRect(
                    transforms, "Collapsed Dialogue Tab Transition");
                var collapsedLine = RequireRect(
                    transforms, "Collapsed Dialogue Frame Line");
                var collapsedButton = RequireRect(
                    transforms, "Collapsed Dialogue Arrow Button");
                var speakerLayer = RequireRect(transforms, "Dialogue Speaker Layer");
                var statusBar = dialogueUi.Find("Original Status Bar")?.gameObject;
                if (statusBar == null)
                {
                    throw new InvalidOperationException(
                        "Dialogue UI is missing its Original Status Bar.");
                }
                RequireImageAlpha(statusBar.transform, "Status Opaque Backing", 0.20f);
                RequireImageAlpha(statusBar.transform, "Status Flame", 0.38f);
                RequireImageAlpha(statusBar.transform, "Status Plus Animation", 0.38f);
                RequireImageAlpha(statusBar.transform, "Type Plate", 1f);
                RequireImageAlpha(statusBar.transform, "Feeling Plate", 1f);

                RequireSpriteRect(frameLeft, 30f, 74f);
                RequireSpriteRect(frameCenter, 28f, 74f);
                RequireSpriteRect(frameRight, 30f, 74f);
                RequireSpriteRect(nameLeft, 20f, 20f);
                RequireSpriteRect(nameCenter, 20f, 20f);
                RequireSpriteRect(nameRight, 20f, 20f);
                RequireSpriteRect(next, 16f, 16f);
                var nextSpriteName = next.GetComponent<Image>().sprite.name;
                if (!nextSpriteName.StartsWith(
                        "dat_talkwin_next_off", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"Next indicator uses the wrong sprite: {nextSpriteName}.");
                }
                if (next.GetComponent<LovePlusNextIndicatorAnimator>() == null)
                {
                    throw new InvalidOperationException(
                        "Next indicator is missing its vertical animator.");
                }
                RequireClose(LovePlusNextIndicatorAnimator.VerticalTravel, 0.75f,
                    "next indicator vertical travel");
                RequireClose(LovePlusNextIndicatorAnimator.CyclesPerSecond, 4f,
                    "next indicator animation frequency");

                RequireClose(frameLeft.sizeDelta.x, 18f, "left body-cap width");
                RequireClose(frameCenter.sizeDelta.x, 216f, "body-center width");
                RequireClose(frameRight.sizeDelta.x, 18f, "right body-cap width");
                RequireClose(nameLeft.sizeDelta.x, 12f, "left name-transition width");
                RequireClose(nameCenter.sizeDelta.x, 98f, "name-plate center width");
                RequireClose(nameRight.sizeDelta.x, 12f, "right name-transition width");
                RequireClose(nameLeft.anchoredPosition.x - nameLeft.sizeDelta.x * 0.5f,
                    -122f, "left name-transition clipped seam alignment");
                RequireClose(frameLeft.anchoredPosition.x - frameLeft.sizeDelta.x * 0.5f,
                    -126f, "left body-arc overdraw");
                RequireClose(frameRight.anchoredPosition.x + frameRight.sizeDelta.x * 0.5f,
                    126f, "right body-arc overdraw");

                RequireJoin(nameLeft, nameCenter, "left name transition");
                RequireJoin(nameCenter, nameRight, "right name transition");
                RequireClose(nameRight.anchoredPosition.x + nameRight.sizeDelta.x * 0.5f,
                    0f, "name connector end");

                var bodyTop = frameCenter.anchoredPosition.y +
                    frameCenter.sizeDelta.y * 0.5f;
                var nameTop = nameCenter.anchoredPosition.y +
                    nameCenter.sizeDelta.y * 0.5f;
                var nameBottom = nameCenter.anchoredPosition.y -
                    nameCenter.sizeDelta.y * 0.5f;
                var nameEdgeBottom = nameLeft.anchoredPosition.y -
                    nameLeft.sizeDelta.y * 0.5f;
                RequireClose(bodyTop - nameEdgeBottom, 4.5f,
                    "left name-transition Android seam bleed");
                RequireClose(bodyTop - nameBottom, 4.5f,
                    "name-center Android seam bleed");
                RequireClose(nameTop,
                    auto.anchoredPosition.y + auto.sizeDelta.y * 0.5f,
                    "name/AUTO top alignment");
                RequireClose(nameChevron.anchoredPosition.y, 32.5f,
                    "name chevron vertical position");
                RequireClose(nameChevronButton.anchoredPosition.y, 32.5f,
                    "name chevron touch position");
                var speakerLeft = speaker.anchoredPosition.x - speaker.sizeDelta.x * 0.5f;
                var speakerRight = speaker.anchoredPosition.x + speaker.sizeDelta.x * 0.5f;
                RequireClose(speakerLeft, -112f, "speaker left edge inside white name plate");
                RequireClose(speakerRight,
                    nameChevronButton.anchoredPosition.x - nameChevronButton.sizeDelta.x * 0.5f,
                    "speaker right edge stops before the fold arrow");
                RequireClose(speakerFallback.anchoredPosition.x, speaker.anchoredPosition.x,
                    "fallback glyph shares speaker center");
                if (speaker.GetComponent<Text>().alignment != TextAnchor.MiddleCenter)
                    throw new InvalidOperationException("Speaker name must be centered in its own rectangle.");
                RequireClose(lineViewport.anchoredPosition.x, 0f,
                    "dialogue text horizontal position");
                RequireClose(lineViewport.anchoredPosition.y, 1f,
                    "dialogue text vertical position");
                RequireClose(lineViewport.sizeDelta.x, 224f,
                    "dialogue text width");
                RequireClose(lineViewport.sizeDelta.y, 56f,
                    "padded three-line dialogue viewport height");
                var lineScroller = lineViewport.GetComponent<
                    LovePlusDialogueTextScroller>();
                if (lineViewport.GetComponent<RectMask2D>() == null ||
                    lineScroller == null ||
                    line.parent != lineViewport)
                {
                    throw new InvalidOperationException(
                        "Dialogue text is not wired through its three-line scrolling viewport.");
                }
                RequireClose(lineScroller.TopPadding, 12f,
                    "dialogue text top padding");
                LovePlusDialogueScrollSmokeTest.Verify(line.GetComponent<Text>(), lineScroller);
                RequireActive(next.gameObject, true,
                    "next indicator visible outside AUTO mode");
                RequireActive(autoPlayIcon.gameObject, false,
                    "AUTO play icon initially hidden");
                autoButton.GetComponent<Button>().onClick.Invoke();
                RequireActive(next.gameObject, false,
                    "next indicator hidden in AUTO mode");
                RequireActive(autoPlayIcon.gameObject, true,
                    "AUTO play icon visible in AUTO mode");
                autoButton.GetComponent<Button>().onClick.Invoke();
                RequireActive(next.gameObject, true,
                    "next indicator restored after AUTO mode");
                RequireActive(autoPlayIcon.gameObject, false,
                    "AUTO play icon hides after AUTO mode");

                RequireActive(expandedWindow.gameObject, true, "expanded window initially visible");
                RequireActive(collapsedBar.gameObject, false, "collapsed bar initially hidden");
                RequireActive(statusBar, true, "status bar initially visible");
                RequireActive(speakerLayer.gameObject, true, "speaker layer initially visible");
                RequireClose(
                    Mathf.DeltaAngle(collapsedArrow.localEulerAngles.z, 180f),
                    0f,
                    "collapsed arrow points upward");
                RequireClose(collapsedCenter.anchoredPosition.y, 1f,
                    "collapsed tab vertical position");
                RequireClose(collapsedTransition.anchoredPosition.y, 1f,
                    "collapsed transition vertical position");
                RequireClose(collapsedArrow.anchoredPosition.y, -2f,
                    "collapsed arrow top padding");
                RequireClose(collapsedButton.anchoredPosition.y, 1f,
                    "collapsed arrow touch vertical offset");
                var collapsedLineLeft =
                    collapsedLine.anchoredPosition.x -
                    collapsedLine.sizeDelta.x * 0.5f;
                RequireClose(collapsedLineLeft, -120f,
                    "collapsed line left edge");
                RequireClose(collapsedLine.localScale.y, 1f,
                    "collapsed line keeps original white-over-cyan row order");
                if (collapsedLine.GetSiblingIndex() != 0)
                {
                    throw new InvalidOperationException(
                        "Collapsed line must render behind the arrow tab.");
                }
                RequireClose(
                    collapsedLine.anchoredPosition.x +
                    collapsedLine.sizeDelta.x * 0.5f,
                    120f,
                    "collapsed line right edge");

                nameChevronButton.GetComponent<Button>().onClick.Invoke();
                RequireActive(expandedWindow.gameObject, false, "expanded window collapses");
                RequireActive(collapsedBar.gameObject, true, "collapsed bar appears");
                RequireActive(statusBar, true, "status bar remains visible with the top bar");
                RequireActive(speakerLayer.gameObject, false, "speaker hides with dialogue window");

                var collapseController = dialogueUi.GetComponentInChildren<
                    LovePlusDialogueWindowCollapseController>(true);
                if (collapseController == null)
                {
                    throw new InvalidOperationException(
                        "Dialogue collapse controller was not created.");
                }
                collapseController.SetContentVisible(false);
                RequireActive(collapsedBar.gameObject, false, "hidden content hides collapsed bar");
                collapseController.SetContentVisible(true);
                RequireActive(collapsedBar.gameObject, true, "collapsed state survives next line");

                collapsedButton.GetComponent<Button>().onClick.Invoke();
                RequireActive(expandedWindow.gameObject, true, "expanded window restores");
                RequireActive(collapsedBar.gameObject, false, "collapsed bar hides after restore");
                RequireActive(statusBar, true, "status bar restores");
                RequireActive(speakerLayer.gameObject, true, "speaker layer restores");
                VerifyScenarioBars(bootstrap, presentation, dialogueUi, statusBar, collapseController);
                VerifySpeakerRendering(bootstrap, presenter, speaker.GetComponent<Text>(),
                    speakerFallback.GetComponent<Image>());
                VerifyDialogueAdvanceHidesWindow(dialogueUi);
                VerifyReusableLoadingOverlay();
                VerifyScenarioLoadDoesNotLeakInternalText(speaker, line);
                if (testChoiceLifetime) VerifyChoiceLifetime(bootstrap);
                StopPlayMode();
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
                StopPlayMode();
            }
        }

        private static void VerifyScenarioBars(LovePlusDemoBootstrap bootstrap,
            UnityScenarioPresentationSink presentation, RectTransform dialogueUi, GameObject statusBar,
            LovePlusDialogueWindowCollapseController collapseController)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var bootstrapType = typeof(LovePlusDemoBootstrap);
            var scenarioActive = bootstrapType.GetField("scenarioSessionActive", flags);
            var replayActive = bootstrapType.GetField("eventGalleryReplay", flags);
            var refreshChrome = bootstrapType.GetMethod("RefreshScenarioChromeVisibility", flags);
            var background = bootstrap.GetComponent<LovePlusBackgroundPresentationController>();
            var screen = bootstrap.GetComponent<UnityScenarioScreenSink>();
            var topBar = dialogueUi.Find("Original Top Bar").gameObject;
            var safeArea = (RectTransform)bootstrapType.GetField("safeAreaRoot", flags).GetValue(bootstrap);
            var companion = safeArea.Find("Scenario Companion Background").gameObject;

            scenarioActive.SetValue(bootstrap, true);
            background.SetBackgroundVisible(true);
            background.SetSecondaryBackground((uint)LovePlusSecondaryBackgroundState.ScrollingPatternSelector);
            background.AdvanceSecondaryBackground(0);
            CheckBars(true, "ordinary dialogue");

            screen.Fade(true, 1, 1);
            screen.Fade(false, 1, 1);
            CheckBars(false, "white transition reveals a close-up with dialogue HUD hidden");
            presentation.ShowDialogue(new SceneDialogueLine());
            CheckBars(true, "dialogue HUD restored after close-up");

            collapseController.SetCollapsed(true);
            CheckBars(true, "player collapses the dialogue window");
            replayActive.SetValue(bootstrap, true);
            refreshChrome.Invoke(bootstrap, null);
            collapseController.SetContentVisible(false);
            collapseController.SetContentVisible(true);
            CheckBars(false, "gallery replay keeps both HUD bars hidden across lines");
            replayActive.SetValue(bootstrap, false);
            refreshChrome.Invoke(bootstrap, null);
            CheckBars(true, "ordinary HUD restored while dialogue window is collapsed");

            collapseController.SetCollapsed(false);
            scenarioActive.SetValue(bootstrap, false);
            background.RetireSecondaryBackground();

            void CheckBars(bool visible, string detail)
            {
                background.AdvanceSecondaryBackground(0);
                if (topBar.activeInHierarchy != visible || statusBar.activeInHierarchy != visible ||
                    companion.activeInHierarchy != visible)
                    throw new InvalidOperationException("Scenario HUD bands were out of sync: " + detail);
            }
        }

        private static void VerifyChoiceLifetime(LovePlusDemoBootstrap bootstrap)
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var presenter = (LovePlusDialoguePresenter)typeof(LovePlusDemoBootstrap)
                .GetField("dialoguePresenter", flags).GetValue(bootstrap);
            var options = (RectTransform)typeof(LovePlusDialoguePresenter).GetField("optionRoot", flags).GetValue(presenter);
            var root = (GameObject)typeof(LovePlusDialoguePresenter).GetField("dialogueRoot", flags).GetValue(presenter);
            var checks = 0;
            void Need(bool valid, string detail)
            {
                if (!valid) throw new InvalidOperationException(detail);
                checks++;
            }
            Button[] Buttons() => options.GetComponentsInChildren<Button>()
                .Where(button => button.gameObject.activeInHierarchy && button.name.StartsWith("Scenario Choice ", StringComparison.Ordinal)).ToArray();
            var footer = (RectTransform)root.transform.Find("Original Status Bar");
            footer.gameObject.SetActive(true);
            float FooterTop() => footer.anchoredPosition.y + footer.rect.yMax;
            LovePlusScenarioCapture.Capture(bootstrap, "Builds/Validation", "choices-spacious-group", 1216, 2688,
                reflow: () => presenter.ShowTextChoices(new[] { "果然还是不行的", "好吧，\n不过下次我来请", "那就恭敬不如从命……" }, _ => { }),
                verify: () =>
                {
                    var review = Buttons().Cast<LovePlusChoiceButton>().ToArray();
                    Need(review.Length == 3 && review.All(button => button.Style == LovePlusChoiceStyle.Spacious),
                        "The reported three-choice group must use the spacious style for every row.");
                    var scale = options.GetComponentInParent<Canvas>().rootCanvas.scaleFactor;
                    var liftPixels = (options.anchoredPosition.y - FooterTop() - 72f) * scale;
                    Need(options.anchorMin.y == 0 && options.anchorMax.y == 0 && options.pivot.y == 0 &&
                        Mathf.Abs(liftPixels - 40f) < .01f, $"Story choices must move up by 40 screen pixels, measured {liftPixels}.");
                });
            var viewport = (RectTransform)options.parent;
            var originalSize = viewport.sizeDelta;
            try
            {
                var manyLabels = Enumerable.Repeat("更多选择\n第二行", 6).ToArray();
                presenter.ShowTextChoices(manyLabels, _ => { });
                var shortHeight = FooterTop() + options.rect.height + 46f + 40f;
                viewport.sizeDelta += Vector2.up * (shortHeight - viewport.rect.height);
                presenter.ShowTextChoices(manyLabels, _ => { });
                Need(Buttons().Length == 6 && Mathf.Approximately(options.anchoredPosition.y, FooterTop() + 40f),
                    "A tall choice group must keep its top clearance on a shorter viewport.");
            }
            finally { viewport.sizeDelta = originalSize; }
            presenter.ShowTextChoices(new[] { "第一项", "第二项", "第三项" }, _ => { });
            Need(Buttons().Cast<LovePlusChoiceButton>().All(button => button.Style == LovePlusChoiceStyle.Compact),
                "A new single-line choice group must return to the compact style.");
            var labels = new[] { "第一项", "第二项\n第二行" };
            var oldCalls = 0; var newCalls = 0;
            presenter.ShowTextChoices(labels, _ => oldCalls++);
            var old = Buttons();
            Need(old.Length == 2 && old.Cast<LovePlusChoiceButton>().All(button => button.Style == LovePlusChoiceStyle.Spacious),
                "One multiline story choice must give the entire group the spacious style.");
            var upperRow = (RectTransform)old[0].transform;
            var lowerRow = (RectTransform)old[1].transform;
            Need(lowerRow.anchoredPosition.y <= upperRow.anchoredPosition.y - upperRow.rect.height &&
                lowerRow.rect.height == upperRow.rect.height, "Spacious story choices overlap or use different heights.");
            presenter.ShowTextChoices(labels, _ => newCalls++);
            var current = Buttons().Where(button => !old.Contains(button)).ToArray();
            old[0].onClick.Invoke();
            Need(oldCalls == 0 && newCalls == 0, "A retired choice callback fired after its page was replaced in the same frame.");
            Need(old.All(button => !button.gameObject.activeInHierarchy && !button.interactable) && Buttons().Length == 2,
                "Retired choices remained visible or could still block the new page until frame-end destruction.");
            current[1].onClick.Invoke(); current[1].onClick.Invoke();
            Need(newCalls == 1, "A current choice did not complete exactly once.");

            // A queued dispatcher may retain an event invocation even after
            // the Button's current listener list has been cleared.
            var retainedCalls = 0;
            presenter.ShowTextChoices(labels, _ => retainedCalls++);
            var retainedButton = Buttons()[0]; var retainedEvent = retainedButton.onClick;
            retainedButton.onClick = new Button.ButtonClickedEvent();
            presenter.ShowTextChoices(labels, _ => newCalls++);
            retainedButton.gameObject.SetActive(true); retainedButton.interactable = true;
            retainedEvent.Invoke();
            Need(retainedCalls == 0 && newCalls == 1, "Reactivating a retired button revived its captured callback.");
            retainedButton.gameObject.SetActive(false); retainedButton.interactable = false;
            Need(Buttons().Length == 2, "A retained callback disturbed the current choice layout.");

            presenter.ShowTextChoices(labels, _ => oldCalls++);
            var hidden = Buttons()[0]; presenter.HideScenarioContent();
            presenter.ShowTextChoices(labels, _ => newCalls++);
            hidden.onClick.Invoke();
            Need(oldCalls == 0 && newCalls == 1 && Buttons().Length == 2, "A hidden page answered or cleared its replacement.");

            var selected = -1;
            presenter.ShowTextChoices(labels, index => selected = index, 0);
            var disabled = Buttons(); disabled[0].onClick.Invoke();
            Need(selected == -1 && disabled[1].interactable, "A disabled choice consumed the current request.");
            disabled[1].onClick.Invoke(); Need(selected == 1, "The enabled choice stopped working after a disabled callback.");

            selected = -1; presenter.ShowTextChoices(labels, index => selected = index);
            var grouped = Buttons()[0]; var group = options.GetComponent<CanvasGroup>();
            var ownsGroup = group == null;
            if (ownsGroup) group = options.gameObject.AddComponent<CanvasGroup>();
            var previousInteractable = group.interactable;
            try
            {
                group.interactable = false; grouped.onClick.Invoke();
                Need(selected == -1, "A choice bypassed its parent CanvasGroup input block.");
                group.interactable = true; grouped.onClick.Invoke();
                Need(selected == 0, "Removing the parent input block did not restore the current choice.");
            }
            finally
            {
                group.interactable = previousInteractable;
                if (ownsGroup) UnityEngine.Object.Destroy(group);
            }

            selected = -1; presenter.ShowTextChoices(labels, index => selected = index);
            var paused = Buttons()[0]; presenter.SetScenarioPaused(true); paused.onClick.Invoke();
            Need(selected == -1, "A paused choice completed.");
            presenter.SetScenarioPaused(false); paused.onClick.Invoke(); Need(selected == 0, "Resuming retired a still-current choice.");

            selected = -1; presenter.ShowTextChoices(labels, index => selected = index);
            var temporarilyHidden = Buttons()[0]; root.SetActive(false); temporarilyHidden.onClick.Invoke();
            Need(selected == -1, "An inactive choice completed while its window was hidden.");
            root.SetActive(true); temporarilyHidden.onClick.Invoke(); Need(selected == 0, "Restoring the same window lost its current choice.");

            var first = 0; var second = 0;
            presenter.ShowTextChoices(labels, _ => { first++; presenter.ShowTextChoices(labels, __ => second++); });
            var reentrant = Buttons()[0]; reentrant.onClick.Invoke(); reentrant.onClick.Invoke();
            Need(first == 1 && second == 0 && Buttons().Length == 2 && Buttons().All(button => button.interactable),
                "A reentrant callback disabled or cleared the newly opened choices.");
            Buttons()[1].onClick.Invoke(); Need(second == 1, "The reentrant page could not receive its own answer.");

            presenter.ShowTextChoices(labels, _ => oldCalls++);
            var loading = Buttons()[0]; presenter.PrepareForScenarioLoad(); loading.onClick.Invoke();
            Need(oldCalls == 0 && Buttons().Length == 0, "A loading-retired choice remained callable.");

            var candidates = labels.Select((label, index) =>
            {
                var candidate = new SceneChoiceCandidate();
                typeof(SceneChoiceCandidate).GetProperty("Text").SetValue(candidate, label);
                typeof(SceneChoiceCandidate).GetProperty("RecordId").SetValue(candidate, "current:" + index);
                return candidate;
            }).ToArray();
            SceneChoiceCandidate observed = null;
            presenter.ShowScenarioChoices(candidates, (index, candidate) => { selected = index; observed = candidate; });
            Buttons()[1].onClick.Invoke();
            Need(selected == 1 && ReferenceEquals(observed, candidates[1]), "The Scenario choice adapter lost its candidate identity.");
            typeof(LovePlusDemoBootstrap).GetMethod("StopOriginalScenario", flags).Invoke(bootstrap, new object[] { false });
            typeof(LovePlusDemoBootstrap).GetMethod("SetPrimaryPanelsInactive", flags).Invoke(bootstrap, new object[] { false });
            const string recoverySpeaker = "测试角色";
            const string recoveryLine = "下次记得先保存。";
            var speaker = (Text)typeof(LovePlusDialoguePresenter).GetField("speakerText", flags).GetValue(presenter);
            var lineText = (Text)typeof(LovePlusDialoguePresenter).GetField("lineText", flags).GetValue(presenter);
            var advance = (Button)typeof(LovePlusDialoguePresenter).GetField("advanceButton", flags).GetValue(presenter);
            var presentResponse = typeof(LovePlusDemoBootstrap).GetMethod("PresentStoryRecoveryResponse", flags);
            uint? result = null;
            var advances = 0;
            var recoveryPrompt = new SceneDialogueLine();
            typeof(SceneDialogueLine).GetProperty(nameof(SceneDialogueLine.Speaker)).SetValue(recoveryPrompt, recoverySpeaker);
            typeof(SceneDialogueLine).GetProperty(nameof(SceneDialogueLine.Text)).SetValue(recoveryPrompt, recoveryLine);
            presenter.ShowScenarioLine(recoveryPrompt, () => advances++);
            typeof(LovePlusDialoguePresenter).GetMethod("FinishScenarioLineTypewriter", flags).Invoke(presenter, null);
            var displayedText = lineText.text;
            void ShowRecoveryResponse(uint group) =>
                presentResponse.Invoke(bootstrap, new object[] { group, (Action<uint>)(value => result = value) });
            ShowRecoveryResponse(6);
            var recoveryOptions = Buttons().Cast<LovePlusChoiceButton>().ToArray();
            Need(recoveryOptions.Length == 2 && recoveryOptions[0].Label.text == "道歉" &&
                recoveryOptions[1].Label.text == "暂不回答", "ResetPenalty did not use the two shared story choices.");
            Need(presenter.IsScenarioWindowVisible && speaker.text == recoverySpeaker &&
                displayedText.StartsWith(recoveryLine, StringComparison.Ordinal) && displayedText == lineText.text &&
                !advance.interactable, "ResetPenalty choices replaced or could advance the heroine's last line.");
            advance.onClick.Invoke();
            Need(advances == 0, "The old dialogue advance callback remained active during the response.");
            LovePlusScenarioCapture.Capture(bootstrap, "Builds/Validation", "story-recovery-choices", 1216, 2688);
            recoveryOptions[1].onClick.Invoke();
            Need(result == 0xffu && Buttons().Length == 0, "No answer did not retire the options or return the timeout result.");
            ShowRecoveryResponse(6);
            Buttons()[0].onClick.Invoke();
            Need(result == 1u && Buttons().Length == 0, "Apology did not retire the options or return the accepted phrase.");
            presenter.HideScenarioContent();
            Debug.Log("LOVEPLUS_CHOICE_LIFETIME_OK checks=" + checks +
                " actual presenter: replace/hide/load/disabled/pause/active/single-submit/reentrant/Scenario adapter");
        }

        private static void StopPlayMode()
        {
            stopping = true;
            EditorApplication.isPlaying = false;
        }

        private static RectTransform RequireRect(
            RectTransform[] transforms,
            string name)
        {
            var result = transforms.SingleOrDefault(value => value.name == name);
            if (result == null)
            {
                throw new InvalidOperationException($"Missing RectTransform '{name}'.");
            }
            return result;
        }

        private static void RequireSpriteRect(
            RectTransform rect,
            float width,
            float height)
        {
            var image = rect.GetComponent<Image>();
            if (image?.sprite == null)
            {
                throw new InvalidOperationException($"{rect.name} has no sprite.");
            }
            RequireClose(image.sprite.rect.width, width, rect.name + " source width");
            RequireClose(image.sprite.rect.height, height, rect.name + " source height");
        }

        private static void RequireJoin(
            RectTransform left,
            RectTransform right,
            string detail)
        {
            var leftEdge = left.anchoredPosition.x + left.sizeDelta.x * 0.5f;
            var rightEdge = right.anchoredPosition.x - right.sizeDelta.x * 0.5f;
            RequireClose(leftEdge, rightEdge, detail);
        }

        private static void RequireClose(float actual, float expected, string detail)
        {
            if (Mathf.Abs(actual - expected) > 0.01f)
            {
                throw new InvalidOperationException(
                    $"{detail}: expected {expected}, got {actual}.");
            }
        }

        private static void RequireColor(Color actual, Color expected, string detail)
        {
            if (Mathf.Abs(actual.r - expected.r) > 0.001f ||
                Mathf.Abs(actual.g - expected.g) > 0.001f ||
                Mathf.Abs(actual.b - expected.b) > 0.001f ||
                Mathf.Abs(actual.a - expected.a) > 0.001f)
            {
                throw new InvalidOperationException(
                    $"{detail}: expected {expected}, got {actual}.");
            }
        }

        private static void RequireActive(GameObject target, bool expected, string detail)
        {
            if (target.activeSelf != expected)
            {
                throw new InvalidOperationException(
                    $"{detail}: expected activeSelf={expected}, got {target.activeSelf}.");
            }
        }

        private static void RequireImageAlpha(
            Transform parent,
            string childName,
            float expected)
        {
            var child = parent.Find(childName);
            var image = child != null ? child.GetComponent<Image>() : null;
            if (image == null)
            {
                throw new InvalidOperationException(
                    $"Missing status-bar Image '{childName}'.");
            }
            RequireClose(image.color.a, expected, childName + " alpha");
        }

        private static void VerifySpeakerRendering(LovePlusDemoBootstrap bootstrap,
            LovePlusDialoguePresenter presenter, Text speaker, Image fallback)
        {
            var sample = new SceneDialogueLine();
            var speakerProperty = typeof(SceneDialogueLine).GetProperty(nameof(SceneDialogueLine.Speaker));
            typeof(SceneDialogueLine).GetProperty(nameof(SceneDialogueLine.Text)).SetValue(sample, "嗯？");
            foreach (var name in new[] { "氏", "ghgg", "高嶺 愛花" })
            {
                speakerProperty.SetValue(sample, name);
                presenter.ShowScenarioLine(sample, null);
                var useFallback = name == "氏";
                if (speaker.text != name || speaker.enabled == useFallback || fallback.enabled != useFallback)
                    throw new InvalidOperationException("Unexpected speaker render for " + name);
                var output = Environment.GetEnvironmentVariable("LOVEPLUS_DIALOGUE_SPEAKER_OUTPUT");
                if (name == "ghgg" && !string.IsNullOrEmpty(output) &&
                    SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    Directory.CreateDirectory(output);
                    presenter.AdvanceReplayLine();
                    LovePlusScenarioCapture.Capture(bootstrap, output, "speaker-centered", 720, 1600);
                }
            }
            presenter.PrepareForScenarioLoad();
        }

        private static void VerifyScenarioLoadDoesNotLeakInternalText(
            RectTransform speaker,
            RectTransform line)
        {
            var bootstrap = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
            var storyFlowField = typeof(LovePlusDemoBootstrap).GetField(
                "storyFlow",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic);
            var backgroundField = typeof(LovePlusDemoBootstrap).GetField(
                "backgroundPresentation",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic);
            var playModeType = typeof(LovePlusDemoBootstrap).GetNestedType(
                "DemoPlayMode",
                System.Reflection.BindingFlags.NonPublic);
            var startScene = typeof(LovePlusDemoBootstrap).GetMethod(
                "StartScene",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic);
            if (bootstrap == null || storyFlowField == null || backgroundField == null ||
                playModeType == null || startScene == null)
            {
                throw new InvalidOperationException(
                    "Could not reach the scenario-loading integration seam.");
            }

            var storyFlow = (LovePlusDemoStoryFlow)storyFlowField.GetValue(bootstrap);
            if (backgroundField.GetValue(bootstrap) == null)
            {
                backgroundField.SetValue(
                    bootstrap,
                    bootstrap.gameObject.AddComponent<
                        LovePlusBackgroundPresentationController>());
            }
            var background = (LovePlusBackgroundPresentationController)
                backgroundField.GetValue(bootstrap);
            background.SetBackgroundVisible(false);
            var scene = storyFlow.RequireScene("p000");
            var storyOpening = Enum.Parse(playModeType, "StoryOpening");
            startScene.Invoke(
                bootstrap,
                new object[] { scene, storyOpening, 0, null, null });

            if (!background.BackgroundVisible)
            {
                throw new InvalidOperationException(
                    "Starting p000 retained a hidden background from the previous host page.");
            }

            var speakerText = speaker.GetComponent<Text>().text;
            var lineText = line.GetComponent<Text>().text;
            if (!string.IsNullOrEmpty(speakerText) || !string.IsNullOrEmpty(lineText))
            {
                throw new InvalidOperationException(
                    "Scenario loading leaked internal text into the dialogue UI: " +
                    $"speaker='{speakerText}', line='{lineText}'.");
            }
        }

        private static void VerifyDialogueAdvanceHidesWindow(RectTransform dialogueUi)
        {
            var bootstrap = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
            var advance = typeof(LovePlusDemoBootstrap).GetMethod(
                "OnScenarioAdvance",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic);
            var presentationField = typeof(LovePlusDemoBootstrap).GetField(
                "scenarioPresentation",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic);
            if (bootstrap == null || advance == null || presentationField == null)
            {
                throw new InvalidOperationException(
                    "Could not reach the dialogue-advance integration seam.");
            }

            if (presentationField.GetValue(bootstrap) == null)
            {
                var presentation = bootstrap.gameObject.AddComponent<
                    LovePlus.Scenario.UnityScenarioPresentationSink>();
                presentation.Initialize(
                    null,
                    dialogueUi.gameObject,
                    null,
                    null,
                    null);
                presentationField.SetValue(bootstrap, presentation);
            }

            dialogueUi.gameObject.SetActive(true);
            typeof(LovePlusDemoBootstrap).GetField("scenarioRuntimeCompleted",
                BindingFlags.Instance | BindingFlags.NonPublic).SetValue(bootstrap, true);
            advance.Invoke(bootstrap, null);
            RequireActive(
                dialogueUi.gameObject,
                false,
                "completed dialogue hides before a following non-dialogue command");
        }

        private static void VerifyReusableLoadingOverlay()
        {
            var startup = UnityEngine.Object.FindObjectOfType<
                LovePlusStartupSequenceController>(true);
            if (startup == null)
            {
                throw new InvalidOperationException(
                    "The original loading overlay controller is missing.");
            }

            startup.ShowLoading();
            var loadingBackground = UnityEngine.Object.FindObjectsOfType<Image>(true)
                .Single(value => value.name == "Startup Sequence");
            if (startup.Phase != LovePlusStartupPhase.Loading ||
                !UnityEngine.Object.FindObjectsOfType<RawImage>(true)
                    .Single(value => value.name == "Original Loading Heart")
                    .gameObject.activeInHierarchy)
            {
                throw new InvalidOperationException(
                    "Scenario loading did not reuse the original animated heart.");
            }
            if (loadingBackground.color != Color.white)
            {
                throw new InvalidOperationException(
                    "Reusable loading overlay must remain white across save and " +
                    "scenario loading transitions.");
            }

            startup.HideLoading();
            if (startup.Phase != LovePlusStartupPhase.Hidden)
            {
                throw new InvalidOperationException(
                    "Reusable loading overlay did not return to Hidden.");
            }
        }
    }
}
