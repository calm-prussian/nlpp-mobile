using System;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTitlePresentationSmokeTest
    {
        private const string ScenePath = "Assets/LovePlusDemo/Scenes/LovePlusDemo.unity";
        private static int stage;
        private static double nextActionTime;
        private static double deadline;
        private static bool stopping;
        private static string failure;
        private static string previousSaveRoot;

        public static void Run()
        {
            var tempSaveRoot = System.IO.Path.GetFullPath("Builds/tmp/title-presentation-smoke/saves");
            System.IO.Directory.CreateDirectory(tempSaveRoot);
            previousSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", tempSaveRoot);
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = true;
            EditorSceneManager.OpenScene(ScenePath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        public static void RunScriptBankBrowserFromCommandLine()
        {
            GameObject host = null;
            GameObject safeArea = null;
            try
            {
                host = new GameObject("Script Bank Browser Test Host");
                host.SetActive(false);
                var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
                safeArea = new GameObject("Script Bank Test Safe Area", typeof(RectTransform));
                var safeAreaRect = (RectTransform)safeArea.transform;
                safeAreaRect.sizeDelta = new Vector2(240f, 530f);
                safeAreaRect.ForceUpdateRectTransforms();
                SetField(bootstrap, "safeAreaRoot", safeAreaRect);
                SetField(
                    bootstrap,
                    "uiFont",
                    LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular") ??
                    Resources.GetBuiltinResource<Font>("Arial.ttf"));
                Invoke(bootstrap, "CreateScriptBankSelectScreen");
                var browser = ReadField<GameObject>(bootstrap, "scriptBankSelectRoot");
                browser.SetActive(true);

                var entries = CreateScriptBankTestEntries();
                SetField(bootstrap, "scriptBankEntries", entries);
                SetField(
                    bootstrap,
                    "scriptBankCatalog",
                    new LovePlusScenarioPlayerCatalogDocument { entries = entries });
                Invoke(bootstrap, "RefreshScriptBankList");

                Require(browser.transform.Find("Script Bank Title") == null &&
                        browser.transform.Find("Script Bank Hint") == null,
                    "The old script-bank title block is still present.");
                var searchInput = browser.transform.Find("Script Bank Search")?
                    .GetComponent<InputField>();
                var jumpInput = browser.transform.Find("Script Bank Page Jump")?
                    .GetComponent<InputField>();
                Require(searchInput != null && jumpInput != null,
                    "The search or page-jump input is missing.");
                Require(browser.transform.Cast<Transform>().Count(value =>
                        value.name.StartsWith(
                            "Script Bank Filter ", StringComparison.Ordinal)) == 5,
                    "The all/a/k/t/p filter controls are incomplete.");
                Require(ReadField<int>(bootstrap, "scriptBankActiveRowCount") >= 14,
                    "A tall portrait screen does not use enough rows.");

                searchInput.text = "005";
                var matchingLabels = browser.GetComponentsInChildren<Text>(true)
                    .Where(value =>
                        value.name == "Label" &&
                        value.transform.parent.name == "Script Bank Row" &&
                        value.transform.parent.gameObject.activeSelf)
                    .Select(value => value.text)
                    .ToArray();
                Require(matchingLabels.Length == 3 &&
                        matchingLabels.All(value => value.EndsWith("005.sbin2")),
                    "Filename search did not immediately narrow the rows.");

                Invoke(bootstrap, "SetScriptBankPrefixFilter", 'k');
                matchingLabels = browser.GetComponentsInChildren<Text>(true)
                    .Where(value =>
                        value.name == "Label" &&
                        value.transform.parent.name == "Script Bank Row" &&
                        value.transform.parent.gameObject.activeSelf)
                    .Select(value => value.text)
                    .ToArray();
                Require(matchingLabels.SequenceEqual(new[] { "k005.sbin2" }),
                    "Prefix filtering was not combined with filename search.");

                searchInput.text = string.Empty;
                jumpInput.text = "2";
                Invoke(bootstrap, "JumpToScriptBankPage");
                Require(ReadField<int>(bootstrap, "scriptBankPage") == 1,
                    "The page jump did not select its one-based target page.");

                Invoke(bootstrap, "CreateScriptBankDetailScreen");
                var detailObjects = CreateScriptBankDetailTestObjects();
                var detailDocument = new ScenarioIrDocument { objects = detailObjects };
                var detailEntry = new LovePlusScenarioPlayerCatalogEntry
                {
                    id = "script/test",
                    script = "test",
                    defaultObjectIndex = 0,
                    defaultEntrySelector = 0
                };
                SetField(bootstrap, "selectedScriptBankEntry", detailEntry);
                SetField(
                    bootstrap,
                    "selectedScriptBankLoaded",
                    new LovePlusLoadedScenario(
                        detailEntry,
                        detailDocument,
                        detailObjects[0],
                        new ScenarioScriptCatalog(),
                        null,
                        null));
                var detail = ReadField<GameObject>(bootstrap, "scriptBankDetailRoot");
                detail.SetActive(true);
                Invoke(bootstrap, "RefreshScriptBankDetail");
                Require(detail.transform.Find("Script Detail Title") == null &&
                        detail.transform.Find("Script Object") == null &&
                        detail.transform.Find("Script Entry") == null,
                    "The old detail header or +/- selectors are still present.");
                Require(detail.transform.Find("Script Bank Detail Back") != null &&
                        detail.transform.Find("Script Bank Filename")?
                            .GetComponent<Text>()?.text == "test.sbin2",
                    "The detail toolbar does not contain only Back and the filename.");
                var objectContent = ReadField<RectTransform>(
                    bootstrap,
                    "scriptBankObjectContent");
                Require(detail.GetComponentInChildren<ScrollRect>(true) != null &&
                        objectContent.childCount == 30,
                    "The object collection is not rendered as a scrollable list.");
                Invoke(bootstrap, "ToggleScriptBankObject", 7);
                Require(objectContent.childCount == 33 &&
                        objectContent.Cast<Transform>().Count(value =>
                            value.name.StartsWith(
                                "Script Bank Object 7 Entry ",
                                StringComparison.Ordinal)) == 3,
                    "A multi-entry object did not expand to its entry rows.");
                Invoke(bootstrap, "ToggleScriptBankObject", 7);
                var objectSearchInput = detail.transform.Find("Script Bank Object Search")?
                    .GetComponent<InputField>();
                var objectJumpButton = detail.transform.Find("Script Bank Object Jump")?
                    .GetComponent<Button>();
                Require(objectSearchInput != null && objectJumpButton != null,
                    "The detail screen numeric Object search or jump button is missing.");
                objectSearchInput.text = "7";
                Require(objectContent.childCount == 3 &&
                        objectContent.GetChild(0).name == "Script Bank Object 7" &&
                        objectJumpButton.interactable,
                    "Numeric Object search did not prioritize exact match Object 7.");
                Invoke(bootstrap, "JumpToScriptBankObject");
                Require(objectContent.childCount == 6 &&
                        objectContent.Cast<Transform>().Count(value =>
                            value.name.StartsWith(
                                "Script Bank Object 7 Entry ",
                                StringComparison.Ordinal)) == 3,
                    "Jumping to multi-entry Object 7 did not expand its entries.");
                objectSearchInput.text = string.Empty;
                Require(objectContent.childCount == 33,
                    "Clearing Object search did not restore the full Object list.");
                CaptureScriptBankPreviewsIfRequested(bootstrap, browser, detail, objectSearchInput);
                var captionObject = new GameObject(
                    "Script Bank Scenario Caption",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(Text));
                captionObject.transform.SetParent(safeAreaRect, false);
                var caption = captionObject.GetComponent<Text>();
                var modeObject = new GameObject(
                    "Script Bank Scenario Mode",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(Text));
                modeObject.transform.SetParent(safeAreaRect, false);
                var mode = modeObject.GetComponent<Text>();
                SetField(bootstrap, "scenarioCaptionText", caption);
                SetField(bootstrap, "scenarioModeText", mode);
                Invoke(bootstrap, "SetScriptBankReplayHud");
                Require(caption.text == "原始场景" && mode.text == "SBIN2",
                    "Free Mode did not initialize a neutral caption before the " +
                    $"first background location resolves: caption={caption.text}, mode={mode.text}.");
                Debug.Log("LOVEPLUS_SCRIPT_BANK_BROWSER_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError("LOVEPLUS_SCRIPT_BANK_BROWSER_FAILED: " + exception);
                EditorApplication.Exit(1);
            }
            finally
            {
                if (safeArea != null)
                {
                    UnityEngine.Object.DestroyImmediate(safeArea);
                }
                if (host != null)
                {
                    UnityEngine.Object.DestroyImmediate(host);
                }
            }
        }

        private static void CaptureScriptBankPreviewsIfRequested(
            LovePlusDemoBootstrap bootstrap,
            GameObject browser,
            GameObject detail,
            InputField objectSearchInput)
        {
            var previewDir = Environment.GetEnvironmentVariable("LOVEPLUS_SCRIPT_BANK_PREVIEW_DIR");
            if (string.IsNullOrWhiteSpace(previewDir)) return;
            System.IO.Directory.CreateDirectory(previewDir);

            var cameraObj = new GameObject("Script Bank Preview Camera");
            var canvasObj = new GameObject("Script Bank Preview Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var backdropObj = new GameObject("Preview Backdrop", typeof(RectTransform), typeof(Image));
            var safeAreaTransform = browser.transform.parent;
            try
            {
                var cam = cameraObj.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.965f, 0.995f, 0.995f, 1f);
                cam.orthographic = true;
                cam.cullingMask = ~0;

                var canvas = canvasObj.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 10f;
                var scaler = canvasObj.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(240f, 320f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0f;

                var backdropRect = (RectTransform)backdropObj.transform;
                backdropRect.SetParent(canvasObj.transform, false);
                backdropRect.anchorMin = Vector2.zero;
                backdropRect.anchorMax = Vector2.one;
                backdropRect.offsetMin = backdropRect.offsetMax = Vector2.zero;
                backdropObj.GetComponent<Image>().color = new Color(0.965f, 0.995f, 0.995f, 1f);

                var safeRect = (RectTransform)safeAreaTransform;
                safeRect.SetParent(canvasObj.transform, false);
                safeRect.anchorMin = Vector2.zero;
                safeRect.anchorMax = Vector2.one;
                safeRect.offsetMin = Vector2.zero;
                safeRect.offsetMax = Vector2.zero;

                var rt = new RenderTexture(720, 1590, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                try
                {
                    RenderSnapshot(cam, rt, () =>
                    {
                        detail.SetActive(false);
                        browser.SetActive(true);
                        Invoke(bootstrap, "RefreshScriptBankList");
                    }, System.IO.Path.Combine(previewDir, "01_sbin_list.png"));

                    RenderSnapshot(cam, rt, () =>
                    {
                        browser.SetActive(false);
                        detail.SetActive(true);
                        objectSearchInput.text = string.Empty;
                        Invoke(bootstrap, "RefreshScriptBankDetail");
                    }, System.IO.Path.Combine(previewDir, "02_object_list.png"));

                    RenderSnapshot(cam, rt, () =>
                    {
                        browser.SetActive(false);
                        detail.SetActive(true);
                        objectSearchInput.text = "7";
                        Invoke(bootstrap, "RefreshScriptBankDetail");
                    }, System.IO.Path.Combine(previewDir, "03_object_search.png"));
                }
                finally
                {
                    cam.targetTexture = null;
                    rt.Release();
                    UnityEngine.Object.DestroyImmediate(rt);
                }
            }
            finally
            {
                if (safeAreaTransform != null) safeAreaTransform.SetParent(null, false);
                UnityEngine.Object.DestroyImmediate(backdropObj);
                UnityEngine.Object.DestroyImmediate(canvasObj);
                UnityEngine.Object.DestroyImmediate(cameraObj);
            }
        }

        private static void RenderSnapshot(Camera cam, RenderTexture rt, Action prepare, string outputPath)
        {
            prepare();
            Canvas.ForceUpdateCanvases();
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            try
            {
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                System.IO.File.WriteAllBytes(outputPath, tex.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = prev;
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        private static LovePlusScenarioPlayerCatalogEntry[] CreateScriptBankTestEntries() =>
            Enumerable.Range(0, 50)
                .Select(index => new LovePlusScenarioPlayerCatalogEntry
                {
                    id = $"test-{index:000}",
                    script = index < 25
                        ? $"k{index:000}"
                        : index < 40
                            ? $"a{index - 25:000}"
                            : $"p{index - 40:000}",
                    defaultObjectIndex = index % 3,
                    defaultEntrySelector = index % 5
                })
                .ToArray();

        private static ScenarioObjectIr[] CreateScriptBankDetailTestObjects() =>
            Enumerable.Range(0, 30)
                .Select(index => new ScenarioObjectIr
                {
                    index = index,
                    entry_points = index == 7
                        ? new[]
                        {
                            new ScenarioEntryPoint { selector = 0 },
                            new ScenarioEntryPoint { selector = 1 },
                            new ScenarioEntryPoint { selector = 2 }
                        }
                        : new[] { new ScenarioEntryPoint { selector = 0 } }
                })
                .ToArray();

        public static void RunInputGateFromCommandLine()
        {
            GameObject host = null;
            GameObject titleRoot = null;
            try
            {
                host = new GameObject("Title Input Gate Test Host");
                titleRoot = new GameObject("Title Input Gate Test Root");
                var introGroup = CreateTestCanvasGroup("Intro", titleRoot.transform);
                var touchGroup = CreateTestCanvasGroup("Touch Start", titleRoot.transform);
                var touchSurfaceGroup = CreateTestCanvasGroup(
                    "Fullscreen Touch Surface", titleRoot.transform);
                var menuGroup = CreateTestCanvasGroup("Menu", titleRoot.transform);
                var controller = host.AddComponent<LovePlusTitlePresentationController>();
                controller.Initialize(
                    titleRoot,
                    introGroup,
                    touchGroup,
                    touchSurfaceGroup,
                    menuGroup,
                    Array.Empty<RectTransform>(),
                    Array.Empty<Image>(),
                    Array.Empty<RectTransform>(),
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    _ => { });

                controller.Show(DateTime.Now, false, false);
                Require(controller.Phase == LovePlusTitlePhase.Intro,
                    "Title did not enter its intro phase.");
                Require(!touchSurfaceGroup.interactable &&
                        !touchSurfaceGroup.blocksRaycasts,
                    "Fullscreen touch input is enabled during the Title intro.");

                controller.OnTouchStart();
                var flow = typeof(LovePlusTitlePresentationController).GetField(
                    "flow", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(controller)
                    as LovePlusTitleNativeFlow;
                Require(flow != null, "Title native flow is missing.");
                flow.Advance(LovePlusTitleNativeFlow.IntroSeconds, false);
                typeof(LovePlusTitlePresentationController).GetMethod(
                    "Update", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(
                    controller, null);

                Require(controller.Phase == LovePlusTitlePhase.TouchStart,
                    "An intro tap was retained and opened Main Menu after the animation.");
                Require(touchGroup.gameObject.activeSelf,
                    "Touch Start did not appear when the intro completed.");
                Require(touchSurfaceGroup.interactable &&
                        touchSurfaceGroup.blocksRaycasts,
                    "Fullscreen touch input was not enabled with Touch Start.");

                controller.OnTouchStart();
                Require(controller.Phase == LovePlusTitlePhase.Menu,
                    "A tap did not open Main Menu after Touch Start appeared.");
                Debug.Log("LOVEPLUS_TITLE_INPUT_GATE_OK");
            }
            finally
            {
                if (titleRoot != null)
                {
                    UnityEngine.Object.DestroyImmediate(titleRoot);
                }
                if (host != null)
                {
                    UnityEngine.Object.DestroyImmediate(host);
                }
            }
        }

        private static CanvasGroup CreateTestCanvasGroup(string name, Transform parent)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
            root.transform.SetParent(parent, false);
            return root.GetComponent<CanvasGroup>();
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                stage = 0;
                stopping = false;
                failure = null;
                nextActionTime = EditorApplication.timeSinceStartup + 0.25;
                deadline = EditorApplication.timeSinceStartup + 90;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", previousSaveRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                if (failure != null)
                {
                    Debug.LogError("LOVEPLUS_TITLE_PRESENTATION_FAILED: " + failure);
                    EditorApplication.Exit(1);
                    return;
                }
                Debug.Log("LOVEPLUS_TITLE_PRESENTATION_OK");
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
                Require(EditorApplication.timeSinceStartup <= deadline,
                    $"Title presentation smoke timed out at stage {stage}.");
                var title = UnityEngine.Object.FindObjectOfType<
                    LovePlusTitlePresentationController>(true);
                Require(title != null, "Title presentation controller is missing.");
                // FileSelect reuses the native white-band pane names. Scope
                // title assertions to its hierarchy rather than all scenes.
                var titleHierarchy = ReadField<GameObject>(
                    UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>(),
                    "titleRoot").GetComponentsInChildren<Transform>(true);
                switch (stage)
                {
                    case 0:
                        Require(title.Phase == LovePlusTitlePhase.Intro,
                            $"Expected held Intro, got {title.Phase}.");
                        var horizontal = titleHierarchy
                            .Single(value => value.name == "Pic_Tit_back_WL");
                        var vertical = titleHierarchy
                            .Single(value => value.name == "Pic_Tit_back_WLv");
                        Require(Mathf.Abs(horizontal.localScale.y) < 0.001f,
                            "The vertical white bar did not start collapsed.");
                        Require(Mathf.Abs(vertical.localScale.x) < 0.001f,
                            "The horizontal white bar did not start collapsed.");
                        var viewport = titleHierarchy
                            .Single(value => value.name == "3DS Right Screen 240x320");
                        Require(viewport.GetComponent<Image>().color.a < 0.001f,
                            "The fixed 3DS viewport obscures the full-screen gray grid.");
                        Require(titleHierarchy
                                .Count(value => value.name.StartsWith(
                                    "Fullscreen Original Gray Grid",
                                    StringComparison.Ordinal)) == 5,
                            "The Android title background is not covered by five native grid tiles.");
                        var fullscreenTouch = RequireButton("Touch Anywhere Fullscreen");
                        var fullscreenTouchRect = fullscreenTouch.GetComponent<RectTransform>();
                        Require(fullscreenTouchRect.anchorMin == Vector2.zero &&
                                fullscreenTouchRect.anchorMax == Vector2.one,
                            "The Title tap target does not cover the full Android screen.");
                        var touchSurfaceGroup = fullscreenTouch.GetComponentInParent<CanvasGroup>();
                        Require(touchSurfaceGroup != null &&
                                !touchSurfaceGroup.interactable &&
                                !touchSurfaceGroup.blocksRaycasts,
                            "The Title tap target accepts input before Touch Start appears.");
                        fullscreenTouch.onClick.Invoke();
                        Advance(3.2);
                        return;
                    case 1:
                        Require(title.Phase == LovePlusTitlePhase.TouchStart,
                            "A tap during the Title intro incorrectly opened the menu after the intro.");
                        Require(ActiveObjectsNamed("Touch Anywhere") == 1,
                            "Touch Start did not appear after the ignored intro tap.");
                        var readyTouchSurface = RequireButton(
                            "Touch Anywhere Fullscreen").GetComponentInParent<CanvasGroup>();
                        Require(readyTouchSurface != null &&
                                readyTouchSurface.interactable &&
                                readyTouchSurface.blocksRaycasts,
                            "The Title tap target did not become interactive with Touch Start.");
                        Advance(0.05);
                        return;
                    case 2:
                        Require(title.Phase == LovePlusTitlePhase.TouchStart,
                            $"Expected TouchStart, got {title.Phase}.");
                        Require(
                            Array.IndexOf(new[] { 0, 2, 5, 7, 9, 10, 11, 12 }, title.BackgroundVariant) >= 0,
                            $"Expected an original calendar background, got BG{title.BackgroundVariant:00}.");
                        Require(ActiveObjectsNamed("Touch Anywhere") == 1,
                            "The recovered touch-start surface is not active.");
                        Require(ActiveObjectsNamed($"Title BG{title.BackgroundVariant:00}") == 1,
                            "The selected native Title background is not active.");
                        Require(title.UsesOriginalBackgroundAnimation,
                            "The selected background is not driven by its original BCLAN.");
                        Require(title.UsesOriginalStateAAnimation,
                            "State A is not driven by the original 131/70-frame BCLAN acts.");
                        var titleScreen = titleHierarchy
                            .Single(value => value.name == "Title Screen");
                        var verticalBarRoot = titleHierarchy
                            .Single(value => value.name == "Native Title horizontal-line");
                        Require(verticalBarRoot.parent == titleScreen,
                            "The vertical white bar is still clipped to the 3DS viewport.");
                        var fixedViewport = titleHierarchy
                            .Single(value => value.name == "3DS Right Screen 240x320");
                        Require(fixedViewport.GetSiblingIndex() >
                                verticalBarRoot.GetSiblingIndex(),
                            "The full-screen white cross renders over Touch Start.");
                        Require(Mathf.Abs(
                                verticalBarRoot.localScale.x * 256f -
                                ((RectTransform)titleScreen).rect.height) < 0.1f,
                            "The vertical white bar does not span the Android screen height.");
                        foreach (var (name, expectedY) in new[]
                                 {
                                     ("Native Title vertical-line", 35f),
                                     ("Native Title highlight-marks", 35f),
                                     ("Native Title logo", 35f - 3.625f)
                                 })
                        {
                            var shifted = titleHierarchy
                                .Single(value => value.name == name);
                            Require(Mathf.Abs(
                                    ((RectTransform)shifted).anchoredPosition.y - expectedY) < 0.1f,
                                $"{name} did not move upward with the title band (actual={((RectTransform)shifted).anchoredPosition.y}, expected={expectedY}).");
                        }
                        var copyright = titleHierarchy
                            .Single(value => value.name == "Native Title copyright") as RectTransform;
                        Require(copyright != null &&
                                Mathf.Abs(copyright.anchorMin.y) < 0.001f &&
                                Mathf.Abs(copyright.anchoredPosition.y - 17f) < 0.1f,
                            "Copyright is not anchored above the Android bottom edge.");
                        var version = UnityEngine.Object.FindObjectsOfType<Text>(true)
                            .SingleOrDefault(value => value.name == "Application Version");
                        Require(version != null &&
                                version.text == $"V{Application.version}" &&
                                version.transform.IsChildOf(copyright),
                            "The bottom-centred game version label is missing.");
                        var session = ReadField<LovePlusPersistentSession>(
                            UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>(),
                            "persistentSession");
                        var hasTitleGirl = session.HasLoadedSave &&
                            session.Progression.OpeningProfile.Character >= 0;
                        Require(hasTitleGirl
                                ? title.GirlPhase == LovePlusTitleGirlPhase.Entering ||
                                  title.GirlPhase == LovePlusTitleGirlPhase.Looping
                                : title.GirlPhase == LovePlusTitleGirlPhase.Absent,
                            "TitleGirl visibility does not match the current save character.");
                        Require(ActiveObjectsNamed("Pic_Tit01_01") == 1,
                            "The original split title-logo panes are not active.");
                        Require(ActiveObjectsNamed("Pic_btn01_text") == 1,
                            "The original Touch Start pane is not active.");
                        Require(LovePlus.Content.LovePlusResources.Load<Sprite>(
                            "LovePlusDemo/UI/Title/Title_Logo01") != null,
                            "Package_05251 Title logo is unavailable.");
                        var titleBgmIntro = typeof(LovePlusTitlePresentationController)
                            .GetField("bgmIntro", BindingFlags.Instance |
                                BindingFlags.NonPublic)?.GetValue(title) as AudioClip;
                        var titleBgmLoop = typeof(LovePlusTitlePresentationController)
                            .GetField("bgmLoop", BindingFlags.Instance |
                                BindingFlags.NonPublic)?.GetValue(title) as AudioClip;
                        Require(titleBgmIntro != null &&
                                titleBgmIntro.name == "STRM_BGM_NLPP_001_intro",
                            "Title is not bound to selector 0x01000021's original intro.");
                        Require(titleBgmLoop != null &&
                                titleBgmLoop.name == "STRM_BGM_NLPP_001_loop",
                            "Title is not bound to selector 0x01000021's original loop.");
                        var titleBgmLoopSource = typeof(LovePlusTitlePresentationController)
                            .GetField("bgmLoopSource", BindingFlags.Instance |
                                BindingFlags.NonPublic)?.GetValue(title) as AudioSource;
                        var titleBgmScheduledDsp = (double)(typeof(LovePlusTitlePresentationController)
                            .GetField("bgmLoopScheduledDsp", BindingFlags.Instance |
                                BindingFlags.NonPublic)?.GetValue(title) ?? 0d);
                        Require(titleBgmLoopSource != null &&
                                titleBgmLoopSource.clip == titleBgmLoop &&
                                titleBgmLoopSource.loop &&
                                titleBgmScheduledDsp > 0d,
                            "Title BGM intro-to-loop handoff is not scheduled gaplessly on bgmLoopSource.");
                        RequireButton("Touch Anywhere Fullscreen").onClick.Invoke();
                        Advance(0.6);
                        return;
                    case 3:
                        Require(title.Phase == LovePlusTitlePhase.Menu,
                            $"Expected Menu, got {title.Phase}.");
                        var logoLayer = UnityEngine.Object.FindObjectsOfType<Transform>(true)
                            .SingleOrDefault(value => value.name == "Title Logo Layer");
                        Require(logoLayer != null &&
                                logoLayer.GetComponent<CanvasGroup>().alpha < 0.001f,
                            "The LovePlus logo remains visible on the Main Menu page.");
                        Require(ActiveObjectsNamed("Native Title copyright") == 1,
                            "Hiding the menu logo also hid the copyright footer.");
                        var menuButtons = UnityEngine.Object.FindObjectsOfType<Transform>(true)
                            .Where(value => value.name.StartsWith(
                                "Title Menu Button ", StringComparison.Ordinal))
                            .OrderByDescending(value => ((RectTransform)value).anchoredPosition.y)
                            .ToArray();
                        Require(menuButtons.Length == 6,
                            "The recovered Main Menu does not contain six buttons.");
                        for (var index = 1; index < menuButtons.Length; index++)
                        {
                            var previousY = ((RectTransform)menuButtons[index - 1])
                                .anchoredPosition.y;
                            var currentY = ((RectTransform)menuButtons[index])
                                .anchoredPosition.y;
                            Require(previousY - currentY >= 41.9f,
                                "Main Menu button shadows still overlap vertically.");
                        }
                        for (var selection = 1; selection <= 6; selection++)
                        {
                            RequireButton("Button", $"Title Menu Button {selection}");
                            var buttonRoot = menuButtons.Single(value =>
                                value.name == $"Title Menu Button {selection}");
                            var buttonImages = buttonRoot.GetComponentsInChildren<Image>(true);
                            Require(buttonImages.Any(img => img.sprite != null && img.sprite.name == "Com_btn_Light"),
                                $"Menu button {selection} is missing its original gray circle.");
                            Require(buttonImages.Any(img => img.sprite != null && img.sprite.name == "C_Com_Btn_Efe"),
                                $"Menu button {selection} is not using C_Com_Btn_Efe.");
                        }
                        RequireButton("Button", "Title Menu Button 1").onClick.Invoke();
                        Advance(0.15);
                        return;
                    case 4:
                        var bootstrap = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                        if (ActiveObjectsNamed("Title Options") == 0 ||
                            ReadField<bool>(bootstrap, "titleSettingsTransitionBusy")) return;
                        Require(title.Phase == LovePlusTitlePhase.Menu,
                            "Opening settings exited the native Title menu flow.");
                        Require(ActiveObjectsNamed("Original Title Menu") == 0,
                            "Main Menu remains visible behind the settings controls.");
                        Require(ActiveObjectsNamed("Title Screen") == 1,
                            "The Title background was hidden while settings are open.");
                        var titleBgm = typeof(LovePlusTitlePresentationController)
                            .GetField("bgmSource", BindingFlags.Instance |
                                BindingFlags.NonPublic)?.GetValue(title) as AudioSource;
                        var titleBgmLoopInSettings = typeof(LovePlusTitlePresentationController)
                            .GetField("bgmLoopSource", BindingFlags.Instance |
                                BindingFlags.NonPublic)?.GetValue(title) as AudioSource;
                        Require((titleBgm != null && titleBgm.isPlaying) ||
                                (titleBgmLoopInSettings != null && titleBgmLoopInSettings.isPlaying),
                            "Title BGM stopped while the settings overlay was open.");
                        RequireButton("Title Options Back").onClick.Invoke();
                        Advance(0.15);
                        return;
                    case 5:
                        if (!title.OriginalMenuReady ||
                            ReadField<bool>(UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>(), "titleSettingsTransitionBusy")) return;
                        Require(ActiveObjectsNamed("Title Options") == 0,
                            "Settings back button did not hide the overlay.");
                        Require(ActiveObjectsNamed("Original Title Menu") == 1,
                            "Settings back button did not restore Main Menu.");
                        // Communication now hosts the development command console.
                        RequireButton("Button", "Title Menu Button 5").onClick.Invoke();
                        Advance(LovePlusTitleNativeFlow.ExitSeconds + 0.3);
                        return;
                    case 6:
                        Require(UnityEngine.Object.FindObjectOfType<LovePlusInstructionDebugPage>(true).IsVisible,
                            "Communication did not open the instruction debug page.");
                        DispatchTitleSelection(2, 0x16, false);
                        Advance(0.1);
                        return;
                    case 7:
                        var instructionDebug = UnityEngine.Object.FindObjectOfType<
                            LovePlusInstructionDebugPage>(true);
                        var modelInspection = UnityEngine.Object.FindObjectOfType<
                            LovePlusModelInspectionPage>(true);
                        Require(instructionDebug != null && !instructionDebug.IsVisible,
                            "Gallery left the instruction debug page visible.");
                        Require(UnityEngine.Object.FindObjectOfType<LovePlusEventGalleryUi>(true).IsVisible,
                            "Gallery did not open its original menu.");
                        Require(modelInspection == null || !modelInspection.IsVisible,
                            "Gallery still opened the old model inspection page.");
                        DispatchTitleSelection(5, 0x89, true);
                        Advance(0.1);
                        return;
                    case 8:
                        var dokodemoUi = UnityEngine.Object.FindObjectOfType<LovePlusDokodemoDateUi>(true);
                        Require(dokodemoUi != null && dokodemoUi.IsVisible,
                            "Dokodemo Date (0x89) did not open LovePlusDokodemoDateUi.");
                        Require(!UnityEngine.Object.FindObjectOfType<
                                LovePlusInstructionDebugPage>(true).IsVisible,
                            "Dokodemo Date left the instruction debug page visible.");
                        dokodemoUi.CloseToTitle();
                        Require(!dokodemoUi.IsVisible,
                            "Dokodemo Date UI did not close back to Title.");
                        DispatchTitleSelection(1, 0x30, false);
                        Advance(0.2);
                        return;
                    case 9:
                        Require(title.StoryContentActive && ActiveObjectsNamed("Original Title Menu") == 0,
                            "Story Mode did not leave the Title menu.");
                        Require(ActiveObjectsNamed("Save File Select") == 1,
                            "Story Mode did not enter the save-slot selection flow.");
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

        private static int ActiveObjectsNamed(string name) =>
            UnityEngine.Object.FindObjectsOfType<Transform>(true)
                .Count(value => value.name == name && value.gameObject.activeInHierarchy);

        private static Button RequireButton(string name, string parentName = null)
        {
            var button = UnityEngine.Object.FindObjectsOfType<Button>(true)
                .FirstOrDefault(value =>
                    value.name == name &&
                    value.gameObject.activeInHierarchy &&
                    (parentName == null || value.transform.parent.name == parentName));
            Require(button != null,
                parentName == null ? $"Button {name} is missing." :
                $"Button {parentName}/{name} is missing.");
            return button;
        }

        private static void VerifyScriptBankBrowser()
        {
            Require(ActiveObjectsNamed("Script Bank Title") == 0 &&
                    ActiveObjectsNamed("Script Bank Hint") == 0,
                "The dense SBIN browser still includes its old title block.");
            Require(RequireActiveInput("Script Bank Search") != null,
                "The SBIN filename search input is missing.");
            var jumpInput = RequireActiveInput("Script Bank Page Jump");
            Require(ActiveObjectsNamed("Script Bank Back") == 1,
                "The SBIN browser does not have a top-level Back button.");
            Require(UnityEngine.Object.FindObjectsOfType<Button>(true).Count(value =>
                    value.gameObject.activeInHierarchy &&
                    value.name.StartsWith(
                        "Script Bank Filter ", StringComparison.Ordinal)) == 5,
                "The SBIN browser does not expose all/a/k/t/p filters.");
            Require(UnityEngine.Object.FindObjectsOfType<Transform>(true).Count(value =>
                    value.name == "Script Bank Row") == 16,
                "The SBIN browser did not build its adaptive dense row pool.");

            var bootstrap = UnityEngine.Object.FindObjectOfType<
                LovePlusDemoBootstrap>(true);
            Require(bootstrap != null, "The LovePlus bootstrap is missing.");
            var entries = CreateScriptBankTestEntries();
            SetField(bootstrap, "scriptBankEntries", entries);
            SetField(
                bootstrap,
                "scriptBankCatalog",
                new LovePlusScenarioPlayerCatalogDocument { entries = entries });

            Invoke(bootstrap, "OnScriptBankSearchChanged", "005");
            var matchingLabels = ActiveTextsNamed("Label")
                .Where(value => value.transform.parent.name == "Script Bank Row")
                .Select(value => value.text)
                .ToArray();
            Require(matchingLabels.Length == 3 &&
                    matchingLabels.All(value => value.EndsWith("005.sbin2")),
                "Filename search did not immediately narrow the SBIN rows.");

            Invoke(bootstrap, "SetScriptBankPrefixFilter", 'k');
            matchingLabels = ActiveTextsNamed("Label")
                .Where(value => value.transform.parent.name == "Script Bank Row")
                .Select(value => value.text)
                .ToArray();
            Require(matchingLabels.SequenceEqual(new[] { "k005.sbin2" }),
                "The k prefix filter was not combined with filename search.");

            Invoke(bootstrap, "OnScriptBankSearchChanged", string.Empty);
            jumpInput.text = "2";
            Invoke(bootstrap, "JumpToScriptBankPage");
            Require(ReadField<int>(bootstrap, "scriptBankPage") == 1,
                "The one-based SBIN page jump did not select page 2.");
        }

        private static InputField RequireActiveInput(string name)
        {
            var input = UnityEngine.Object.FindObjectsOfType<InputField>(true)
                .FirstOrDefault(value =>
                    value.name == name && value.gameObject.activeInHierarchy);
            Require(input != null, $"Input {name} is missing.");
            return input;
        }

        private static Text[] ActiveTextsNamed(string name) =>
            UnityEngine.Object.FindObjectsOfType<Text>(true)
                .Where(value =>
                    value.name == name && value.gameObject.activeInHierarchy)
                .ToArray();

        private static void Invoke(
            LovePlusDemoBootstrap bootstrap,
            string methodName,
            params object[] arguments)
        {
            var method = typeof(LovePlusDemoBootstrap).GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Require(method != null, $"Method {methodName} is missing.");
            method.Invoke(bootstrap, arguments);
        }

        private static T ReadField<T>(LovePlusDemoBootstrap bootstrap, string name)
        {
            var field = typeof(LovePlusDemoBootstrap).GetField(
                name,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Require(field != null, $"Field {name} is missing.");
            return (T)field.GetValue(bootstrap);
        }

        private static void SetField<T>(
            LovePlusDemoBootstrap bootstrap,
            string name,
            T value)
        {
            var field = typeof(LovePlusDemoBootstrap).GetField(
                name,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Require(field != null, $"Field {name} is missing.");
            field.SetValue(bootstrap, value);
        }

        private static void DispatchTitleSelection(
            int selection,
            int processId,
            bool isConditionalBridge)
        {
            var bootstrap = UnityEngine.Object.FindObjectOfType<
                LovePlusDemoBootstrap>(true);
            Require(bootstrap != null, "LovePlus demo bootstrap is missing.");
            var method = typeof(LovePlusDemoBootstrap).GetMethod(
                "DispatchTitleSelection",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Require(method != null, "Title selection dispatcher is missing.");
            method.Invoke(
                bootstrap,
                new object[]
                {
                    new LovePlusTitleDispatch(
                        selection,
                        processId,
                        isConditionalBridge)
                });
        }

        public static void RunTitleBgmGaplessFromCommandLine()
        {
            var host = new GameObject("Title BGM Gapless Smoke Host");
            AudioClip introClip = null;
            AudioClip loopClip = null;
            try
            {
                var root = new GameObject("Title Root");
                root.transform.SetParent(host.transform, false);
                var introGroup = new GameObject("Intro", typeof(CanvasGroup)).GetComponent<CanvasGroup>();
                introGroup.transform.SetParent(root.transform, false);
                var touchGroup = new GameObject("Touch", typeof(CanvasGroup)).GetComponent<CanvasGroup>();
                touchGroup.transform.SetParent(root.transform, false);
                var touchSurface = new GameObject("TouchSurface", typeof(CanvasGroup)).GetComponent<CanvasGroup>();
                touchSurface.transform.SetParent(root.transform, false);
                var menuGroup = new GameObject("Menu", typeof(CanvasGroup)).GetComponent<CanvasGroup>();
                menuGroup.transform.SetParent(root.transform, false);

                var bgmSource = LovePlusBgmOutputGain.CreateSource(host.transform);
                bgmSource.playOnAwake = false;
                bgmSource.volume = 1f;

                introClip = AudioClip.Create("STRM_BGM_NLPP_001_intro", 315392, 2, 24546, false);
                loopClip = AudioClip.Create("STRM_BGM_NLPP_001_loop", 24546, 2, 24546, false);

                var controller = host.AddComponent<LovePlusTitlePresentationController>();
                controller.Initialize(
                    root, introGroup, touchGroup, touchSurface, menuGroup,
                    Array.Empty<RectTransform>(), Array.Empty<Image>(), Array.Empty<RectTransform>(),
                    null, null, bgmSource, introClip, loopClip, null, _ => { });

                var beforeDsp = AudioSettings.dspTime;
                controller.Show(new DateTime(2026, 11, 27, 12, 0, 0), false, true, 0);

                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var loopSource = typeof(LovePlusTitlePresentationController)
                    .GetField("bgmLoopSource", flags)?.GetValue(controller) as AudioSource;
                var scheduledDsp = (double)(typeof(LovePlusTitlePresentationController)
                    .GetField("bgmLoopScheduledDsp", flags)?.GetValue(controller) ?? 0d);

                Require(loopSource != null && loopSource != bgmSource,
                    "Title BGM did not create a dedicated sibling bgmLoopSource.");
                Require(bgmSource.clip == introClip && !bgmSource.loop,
                    "Title BGM intro source was not configured as non-looping intro.");
                Require(loopSource.clip == loopClip && loopSource.loop,
                    "Title BGM loop source was not configured as looping loop clip.");

                var expectedIntroSeconds = 315392d / 24546d;
                var deltaFromStart = scheduledDsp - beforeDsp;
                Require(deltaFromStart >= expectedIntroSeconds && deltaFromStart <= expectedIntroSeconds + 1.0d,
                    $"Unexpected scheduled handoff offset: {deltaFromStart:F4}s (expected ~{expectedIntroSeconds + 0.05d:F4}s).");

                controller.SetMusicVolume(0.42f);
                Require(Mathf.Abs(bgmSource.volume - 0.42f) < 0.001f &&
                        Mathf.Abs(loopSource.volume - 0.42f) < 0.001f,
                    "SetMusicVolume did not update both intro and loop AudioSources.");

                controller.Hide(preserveBgm: true);
                var preservedDsp = (double)(typeof(LovePlusTitlePresentationController)
                    .GetField("bgmLoopScheduledDsp", flags)?.GetValue(controller) ?? 0d);
                Require(preservedDsp > 0d, "Hide(preserveBgm: true) cleared scheduled Title BGM handoff.");

                controller.Hide(preserveBgm: false);
                var clearedDsp = (double)(typeof(LovePlusTitlePresentationController)
                    .GetField("bgmLoopScheduledDsp", flags)?.GetValue(controller) ?? 0d);
                Require(clearedDsp == 0d, "Hide(preserveBgm: false) did not clear scheduled Title BGM handoff.");

                Debug.Log(
                    $"LOVEPLUS_TITLE_BGM_GAPLESS_OK: introSamples={introClip.samples}, " +
                    $"introDuration={expectedIntroSeconds:F6}s, scheduledOffset={deltaFromStart:F6}s");
            }
            finally
            {
                if (introClip != null) UnityEngine.Object.DestroyImmediate(introClip);
                if (loopClip != null) UnityEngine.Object.DestroyImmediate(loopClip);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new UnityException(message);
            }
        }

        private static void Advance(double delay)
        {
            stage++;
            nextActionTime = EditorApplication.timeSinceStartup + delay;
        }

        private static void Finish()
        {
            if (stopping)
            {
                return;
            }
            stopping = true;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
    }
}
