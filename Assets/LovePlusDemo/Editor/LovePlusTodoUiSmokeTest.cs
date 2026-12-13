using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTodoUiSmokeTest
    {
        [MenuItem("LovePlus/Verify ToDo And Status UI")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "ToDo and status UI passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_TODO_UI_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void CaptureFromCommandLine()
        {
            RunAll();
            const int width = 456;
            const int height = 1008;
            const float logicalWidth = 240f;
            var logicalHeight = logicalWidth * height / width;
            var cameraObject = new GameObject("ToDo Capture Camera", typeof(Camera));
            var canvasObject = new GameObject(
                "ToDo Capture Canvas", typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            var renderTexture = new RenderTexture(width, height, 24);
            Texture2D capture = null;
            try
            {
                var camera = cameraObject.GetComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = logicalHeight * 0.5f;
                camera.transform.position = new Vector3(0f, 0f, -10f);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.55f, 0.72f, 0.74f, 1f);
                camera.targetTexture = renderTexture;
                var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                var canvasRect = canvasObject.GetComponent<RectTransform>();
                canvasRect.sizeDelta = new Vector2(logicalWidth, logicalHeight);
                canvasRect.localScale = Vector3.one;
                var scaler = canvasObject.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(240f, 320f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;

                var root = new GameObject("ToDo Root", typeof(RectTransform), typeof(Image));
                root.transform.SetParent(canvasObject.transform, false);
                var rootRect = root.GetComponent<RectTransform>();
                rootRect.anchorMin = Vector2.zero;
                rootRect.anchorMax = Vector2.one;
                rootRect.offsetMin = Vector2.zero;
                rootRect.offsetMax = Vector2.zero;
                var background = root.GetComponent<Image>();
                background.sprite = LovePlus.Content.LovePlusResources.Load<Sprite>(
                    "LovePlusDemo/Backgrounds/Recovered/Package_00000/bg_0000_00");
                background.color = background.sprite != null
                    ? Color.white : new Color(0.70f, 0.82f, 0.82f, 1f);
                var font = LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular") ??
                    Resources.GetBuiltinResource<Font>("Arial.ttf");
                var state = new ScenarioGameState();
                LovePlusFriendQuestState.Activate(state, 120);
                LovePlusFriendQuestState.Arrange(state, 120, 5);
                LovePlusFriendQuestState.Activate(state, 151);
                LovePlusFriendQuestState.Arrange(state, 151, 5);
                LovePlusFriendQuestState.Activate(state, 140);
                LovePlusFriendQuestState.Complete(state, 140);
                var owner = canvasObject.AddComponent<LovePlusTodoUi>();
                owner.Initialize(root, font, () => state, () => 5, () => 26,
                    () => { }, () => { });
                owner.ShowMainMenu();
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = renderTexture;
                capture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                capture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                capture.Apply();
                var mainOutput = Path.GetFullPath("Builds/Validation/todo-ui-main.png");
                Directory.CreateDirectory(Path.GetDirectoryName(mainOutput));
                File.WriteAllBytes(mainOutput, capture.EncodeToPNG());
                Click(root.transform, "ToDo List Button");
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = renderTexture;
                capture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                capture.Apply();
                var overviewOutput = Path.GetFullPath(
                    "Builds/Validation/todo-ui-overview.png");
                File.WriteAllBytes(overviewOutput, capture.EncodeToPNG());
                Click(root.transform, "Active ToDo Button");
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = renderTexture;
                capture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                capture.Apply();
                var output = Path.GetFullPath("Builds/Validation/todo-ui-active.png");
                File.WriteAllBytes(output, capture.EncodeToPNG());
                Click(root.transform, "ToDo 151");
                Canvas.ForceUpdateCanvases();
                camera.Render();
                capture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                capture.Apply();
                var detailOutput = Path.GetFullPath("Builds/Validation/todo-ui-detail.png");
                File.WriteAllBytes(detailOutput, capture.EncodeToPNG());
                Click(root.transform, "Close Detail");
                owner.ShowMainMenu();
                Click(root.transform, "ToDo List Button");
                Click(root.transform, "History ToDo Button");
                Canvas.ForceUpdateCanvases();
                camera.Render();
                capture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                capture.Apply();
                var historyOutput = Path.GetFullPath("Builds/Validation/todo-ui-history.png");
                File.WriteAllBytes(historyOutput, capture.EncodeToPNG());
                Click(root.transform, "ToDo 140");
                Canvas.ForceUpdateCanvases();
                camera.Render();
                capture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                capture.Apply();
                var historyDetailOutput = Path.GetFullPath(
                    "Builds/Validation/todo-ui-history-detail.png");
                File.WriteAllBytes(historyDetailOutput, capture.EncodeToPNG());
                // Check the actual rendered pixels, not just component settings:
                // missing CanvasRenderers and open-bottom sprites passed the old test.
                RequireDetailPixel(capture, logicalHeight, new Vector2(100f, 0f), Color.white);
                RequireDetailPixel(capture, logicalHeight, new Vector2(0f, -107f),
                    new Color32(170, 170, 170, 255));
                RequireDetailPixel(capture, logicalHeight, new Vector2(0f, 29f),
                    new Color32(170, 170, 170, 255));
                RequireDetailPixel(capture, logicalHeight, new Vector2(0f, -103.5f),
                    new Color32(170, 170, 170, 255));
                Click(root.transform, "Close Detail");
                owner.ShowMainMenu();
                Click(root.transform, "Status Button");
                Canvas.ForceUpdateCanvases();
                camera.Render();
                capture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                capture.Apply();
                var statusOutput = Path.GetFullPath("Builds/Validation/todo-ui-status.png");
                File.WriteAllBytes(statusOutput, capture.EncodeToPNG());
                var statusScroll = Find(root.transform, "Achievement Grid Panel").GetComponent<ScrollRect>();
                statusScroll.verticalNormalizedPosition = 1f - 144f /
                    (statusScroll.content.rect.height - statusScroll.viewport.rect.height);
                Canvas.ForceUpdateCanvases();
                camera.Render();
                capture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                capture.Apply();
                File.WriteAllBytes(Path.GetFullPath("Builds/Validation/todo-ui-status-scrolled.png"),
                    capture.EncodeToPNG());
                Debug.Log(
                    "LOVEPLUS_TODO_UI_CAPTURED: " + mainOutput + ", " + overviewOutput +
                    ", " + output + ", " + detailOutput + ", " + historyOutput +
                    ", " + historyDetailOutput + ", " + statusOutput);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally
            {
                RenderTexture.active = null;
                UnityEngine.Object.DestroyImmediate(capture);
                UnityEngine.Object.DestroyImmediate(renderTexture);
                UnityEngine.Object.DestroyImmediate(canvasObject);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        internal static void RunAll()
        {
            VerifyCatalogAndProjection();
            VerifyNavigationAndDetail();
        }

        private static void RequireDetailPixel(
            Texture2D capture, float logicalHeight, Vector2 position, Color expected)
        {
            var x = Mathf.FloorToInt((position.x + 120f) * capture.width / 240f);
            var y = Mathf.FloorToInt((position.y + logicalHeight * 0.5f) *
                capture.height / logicalHeight);
            var actual = capture.GetPixel(x, y);
            Require(Mathf.Abs(actual.r - expected.r) < 0.04f &&
                    Mathf.Abs(actual.g - expected.g) < 0.04f &&
                    Mathf.Abs(actual.b - expected.b) < 0.04f,
                $"Detail surface/bottom border missing at {position}: {actual}, expected {expected}");
        }

        private static void VerifyCatalogAndProjection()
        {
            Require(LovePlusTodoCatalog.All.Count == 45,
                "The original Friend ToDo catalog must contain 45 records");
            Require(LovePlusTodoCatalog.All.Count(value =>
                    value.Heroine == LovePlusTodoHeroine.Manaka) == 15 &&
                LovePlusTodoCatalog.All.Count(value =>
                    value.Heroine == LovePlusTodoHeroine.Rinko) == 15 &&
                LovePlusTodoCatalog.All.Count(value =>
                    value.Heroine == LovePlusTodoHeroine.Nene) == 15,
                "Each original Friend heroine must own 15 ToDo records");
            Require(LovePlusTodoCatalog.All.Select(value => value.QuestId).SequenceEqual(
                    Enumerable.Range(120, 15)
                        .Concat(Enumerable.Range(140, 15))
                        .Concat(Enumerable.Range(160, 15))),
                "ToDo UI record ids diverged from the code.bin quest groups");

            var state = new ScenarioGameState();
            LovePlusFriendQuestState.Activate(state, 120);
            LovePlusFriendQuestState.Arrange(state, 120, 22);
            LovePlusFriendQuestState.Activate(state, 140);
            LovePlusFriendQuestState.Complete(state, 140);
            LovePlusFriendQuestState.Activate(state, 160);
            LovePlusFriendQuestState.Fail(state, 160);
            LovePlusFriendQuestState.Activate(state, 161);
            LovePlusFriendQuestState.Cancel(state, 161);
            LovePlusFriendQuestState.AddQuestPoints(state, 504);

            var active = LovePlusTodoCatalog.Active(state, 22);
            var history = LovePlusTodoCatalog.History(state, 22);
            Require(active.Count == 1 && active[0].Definition.QuestId == 120 &&
                    active[0].DeadlineDifference.HasValue && active[0].IsNew,
                "Active ToDo projection lost native state, deadline or NEW marker");
            Require(history.Count == 3 &&
                    history.Select(value => value.Lifecycle).SequenceEqual(new[]
                    {
                        LovePlusTodoLifecycle.Finished,
                        LovePlusTodoLifecycle.Failed,
                        LovePlusTodoLifecycle.Cancelled
                    }),
                "History must expose completion, failure and cancellation distinctly");
            LovePlusTodoCatalog.MarkSeen(state, active[0]);
            Require(!LovePlusTodoCatalog.Active(state, 22)[0].IsNew &&
                    LovePlusTodoCatalog.HasNew(state, 22),
                "Viewing one ToDo must only consume that record's state signature");
            foreach (var item in LovePlusTodoCatalog.History(state, 22))
            {
                LovePlusTodoCatalog.MarkSeen(state, item);
            }
            Require(!LovePlusTodoCatalog.HasNew(state, 22),
                "NEW must clear after all current lifecycle states are viewed");
            state.WriteNativeValue(LovePlusFriendQuestState.ActionCountKey(120), (uint)(active[0].ActionCount + 1));
            Require(LovePlusTodoCatalog.Active(state, 22)[0].IsNew,
                "A ToDo whose action count advances must become NEW before its lifecycle changes.");
            state.WriteNativeValue(0xa5f2b000u + 120, 1);
            LovePlusFriendQuestState.MigrateLegacyDatesAndSeen(state);
            Require(!LovePlusTodoCatalog.Active(state, 22)[0].IsNew,
                "A viewed legacy ToDo must retain its acknowledged state after upgrading the signature.");
            state.WriteNativeValue(LovePlusFriendQuestState.ActionCountKey(120), (uint)(active[0].ActionCount + 2));
            Require(LovePlusTodoCatalog.Active(state, 22)[0].IsNew,
                "A legacy ToDo must become NEW on subsequent progress.");
            Require(LovePlusAchievementCatalog.All.Count >= 100 &&
                    LovePlusAchievementCatalog.Categories.Count == 4,
                "Status page must expose the complete recovered achievement catalog");
            var todoPoints = LovePlusAchievementCatalog.All.Single(value =>
                value.Condition == "ToDo积分500以上");
            Require(LovePlusAchievementCatalog.IsUnlocked(todoPoints, state, 0),
                "Known ToDo-point achievement must read the live quest point owner");
        }

        private static void VerifyNavigationAndDetail()
        {
            var canvasObject = new GameObject("ToDo Smoke Canvas", typeof(Canvas));
            try
            {
                var root = new GameObject("ToDo Root", typeof(RectTransform));
                root.transform.SetParent(canvasObject.transform, false);
                var rootRect = root.GetComponent<RectTransform>();
                rootRect.anchorMin = Vector2.zero;
                rootRect.anchorMax = Vector2.one;
                rootRect.offsetMin = Vector2.zero;
                rootRect.offsetMax = Vector2.zero;
                var font = LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular") ??
                    Resources.GetBuiltinResource<Font>("Arial.ttf");
                var state = new ScenarioGameState();
                LovePlusFriendQuestState.Activate(state, 120);
                LovePlusFriendQuestState.Arrange(state, 120, 5);
                LovePlusFriendQuestState.Activate(state, 160);
                LovePlusFriendQuestState.Complete(state, 160);
                var returned = false;
                var persisted = 0;
                var sounds = new List<uint>();
                var owner = canvasObject.AddComponent<LovePlusTodoUi>();
                owner.Initialize(
                    root,
                    font,
                    () => state,
                    () => 5,
                    () => 500,
                    () => returned = true,
                    () => persisted++,
                    sounds.Add);
                var grids = Find(root.transform, "Achievement Grid Panel").GetComponentsInChildren<LovePlusWindowFrame>(true);
                Require(grids.Length == 2 && grids.All(graphic =>
                        graphic.GetComponents<CanvasRenderer>().Length == 1),
                    "The achievement grid must have its renderer at construction, before any raycast or render");
                owner.ShowMainMenu();
                var mainPage = Find(root.transform, "ToDo Main Page");
                Require(owner.IsVisible && mainPage.activeSelf,
                    "Opening My Data must show the reconstructed main page");
                var header = Find(mainPage.transform, "Header");
                var headerRect = header.GetComponent<RectTransform>();
                var clipboardRect = Find(header.transform, "Clipboard Icon")
                    .GetComponent<RectTransform>();
                var titleRect = Find(header.transform, "Header Title")
                    .GetComponent<RectTransform>();
                Require(Mathf.Approximately(headerRect.sizeDelta.y, 22f) &&
                        Mathf.Approximately(clipboardRect.anchoredPosition.y, -6f) &&
                        Mathf.Approximately(clipboardRect.sizeDelta.y, 40f) &&
                        Mathf.Approximately(titleRect.anchoredPosition.x, 0f),
                    "My Data title must be centered against the full screen width");
                var menuButton = Find(mainPage.transform, "ToDo List Button");
                var menuLabel = Find(menuButton.transform, "Label").GetComponent<Text>();
                var statusButton = Find(mainPage.transform, "Status Button");
                var mainButtonRect = menuButton.GetComponent<RectTransform>();
                var statusButtonRect = statusButton.GetComponent<RectTransform>();
                Require(Find(mainPage.transform, "ToDo List Button Shadow") == null &&
                        menuButton.GetComponent<LovePlusOptionMenuItem>() != null &&
                        Find(menuButton.transform, "Interior Pattern").GetComponent<RawImage>().texture != null &&
                        mainButtonRect.anchorMin.y == 0.5f &&
                        Mathf.Approximately(mainButtonRect.anchoredPosition.y, 24f) &&
                        Mathf.Approximately(statusButtonRect.anchoredPosition.y, -24f) &&
                        menuLabel.fontSize == 13 &&
                        menuLabel.fontStyle == FontStyle.Normal &&
                        menuLabel.color == new Color32(34, 34, 34, 255) &&
                        menuLabel.alignment == TextAnchor.MiddleCenter &&
                        menuLabel.rectTransform.anchoredPosition.y > 2f,
                    "Top-level ToDo buttons must share the centered menu geometry and regular gray labels");
                var newBadge = Find(menuButton.transform, "New Badge");
                Require(newBadge.GetComponent<LovePlusHighDefinitionUiImage>().sprite.name == "common_icon_new_RGBA4",
                    "ToDo NEW markers must use the high-resolution redraw");
                var backRect = Find(mainPage.transform, "Back Button")
                    .GetComponent<RectTransform>();
                Require(backRect.anchorMin == Vector2.zero &&
                        backRect.anchorMax == Vector2.zero &&
                        backRect.pivot == Vector2.zero &&
                        Mathf.Approximately(backRect.anchoredPosition.x, 0f) &&
                        Mathf.Approximately(backRect.anchoredPosition.y, 0f),
                    "Return control must be flush with the bottom-left screen edges");

                var press = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                var menuControl = menuButton.GetComponent<Button>();
                menuControl.interactable = false;
                ExecuteEvents.Execute(menuButton, press, ExecuteEvents.pointerDownHandler);
                Require(sounds.Count == 0, "Disabled My Data row played a sound");
                menuControl.interactable = true;
                ExecuteEvents.Execute(menuButton, press, ExecuteEvents.pointerDownHandler);
                Click(root.transform, "ToDo List Button");
                Require(sounds.SequenceEqual(new[] { 0x01000319u, 0x0100031au }),
                    "My Data row must play press and accept once each");
                var overviewPage = Find(root.transform, "ToDo Overview Page");
                var activeSelectorRect = Find(overviewPage.transform, "Active ToDo Button")
                    .GetComponent<RectTransform>();
                var historySelectorRect = Find(overviewPage.transform, "History ToDo Button")
                    .GetComponent<RectTransform>();
                Require(overviewPage.activeSelf &&
                        Mathf.Approximately(activeSelectorRect.anchoredPosition.y,
                            mainButtonRect.anchoredPosition.y) &&
                        Mathf.Approximately(historySelectorRect.anchoredPosition.y,
                            statusButtonRect.anchoredPosition.y),
                    "ToDo list entry must open the active/history selector");
                Click(root.transform, "Active ToDo Button");
                Require(Find(root.transform, "ToDo Active Page").activeSelf &&
                        Find(root.transform, "ToDo 120") != null &&
                        Find(root.transform, "Active Grid Panel").GetComponent<LovePlusWindowFrame>() != null,
                    "Active selector must build native quest rows in the translucent rounded panel");
                sounds.Clear();
                Click(root.transform, "ToDo 120");
                var expectedTitle120 = LovePlusTodoCatalog.All.Single(value => value.QuestId == 120).Title;
                Require(Find(root.transform, "ToDo Detail Overlay").activeSelf &&
                        !string.IsNullOrWhiteSpace(expectedTitle120) &&
                        Find(root.transform, "Detail Title").GetComponent<Text>().text ==
                            expectedTitle120 &&
                        persisted == 1,
                    "Selecting a ToDo must highlight it, show detail and persist NEW consumption");
                Click(root.transform, "Close Detail");
                Require(!Find(root.transform, "ToDo Detail Overlay").activeSelf,
                    "Detail popup must close back to its list");
                var activePage = Find(root.transform, "ToDo Active Page").transform;
                ExecuteEvents.Execute(Find(activePage, "Back Button"), press, ExecuteEvents.pointerDownHandler);
                Click(activePage, "Back Button");
                Require(sounds.SequenceEqual(new[] { 0x01000319u, 0x01000319u, 0x0100031bu }),
                    "Detail selection and actual footer return must have distinct cues");

                owner.ShowMainMenu();
                Click(root.transform, "ToDo List Button");
                Click(root.transform, "History ToDo Button");
                var historyPanel = Find(root.transform, "History Grid Panel");
                var pointsPanel = Find(historyPanel.transform, "Dialog Title");
                var historyRow = Find(historyPanel.transform, "ToDo 160");
                var historyFace = Find(historyRow.transform, "Heroine Face")
                    .GetComponent<RectTransform>();
                Require(Find(root.transform, "ToDo History Page").activeSelf &&
                        pointsPanel.transform.parent == historyPanel.transform &&
                        historyPanel.GetComponent<LovePlusWindowFrame>() != null &&
                        pointsPanel.GetComponent<Text>().text.Contains("<b>") &&
                        historyRow.GetComponent<Image>().preserveAspect &&
                        Mathf.Approximately(historyFace.anchoredPosition.x, -80f) &&
                        Mathf.Approximately(historyFace.anchoredPosition.y, 1.5f) &&
                        Find(historyRow.transform, "Heroine Face").GetComponent<Image>()
                            .sprite.name.EndsWith("_soft", StringComparison.Ordinal),
                    "History points and rows must share one translucent bordered panel with aligned portraits");

                Click(root.transform, "ToDo 160");
                var detailPanel = Find(root.transform, "Detail Panel");
                var closeButton = Find(detailPanel.transform, "Close Detail");
                Require(Find(root.transform, "ToDo Detail Overlay").activeSelf &&
                        detailPanel.GetComponentInChildren<LovePlusTodoGridGraphic>() == null &&
                        detailPanel.transform.Find("Fill").GetComponent<Graphic>().color == Color.white &&
                        detailPanel.GetComponentsInChildren<LovePlusRoundedRectGraphic>()
                            .All(graphic => graphic.GetComponent<CanvasRenderer>() != null) &&
                        Find(detailPanel.transform, "Deadline Label").GetComponent<Text>().text ==
                            "达成日期" &&
                        Find(detailPanel.transform, "Deadline Label").GetComponent<Text>().alignment ==
                            TextAnchor.MiddleLeft &&
                        closeButton.GetComponent<Button>() != null &&
                        closeButton.GetComponent<RectTransform>().anchoredPosition.y < -90f,
                    "History detail must have an opaque white rendered surface and a usable bottom close control");
                Click(root.transform, "Close Detail");

                owner.ShowMainMenu();
                Click(root.transform, "Status Button");
                var statusPage = Find(root.transform, "Achievement Status Page");
                var statusRows = Find(statusPage.transform, "Content").transform;
                var firstNumber = Find(statusPage.transform, "Achievement Number").GetComponent<Text>();
                Require(Find(root.transform, "Achievement Status Page").activeSelf &&
                        statusRows.childCount == LovePlusAchievementCatalog.All.Count &&
                        Find(statusPage.transform, "Next Category") == null &&
                        Find(statusPage.transform, "Previous Category") == null &&
                        Find(statusPage.transform, "Category Text").GetComponent<Text>().text == "Friend Part" &&
                        firstNumber.fontStyle == FontStyle.Bold &&
                        firstNumber.alignment == TextAnchor.MiddleCenter &&
                        Find(statusPage.transform, "Achievement Heart").GetComponent<Image>().sprite != null,
                    "Status must expose every achievement in one Friend Part list with bold numbered heart badges");
                var category = Find(statusPage.transform, "Achievement Category");
                var categoryTitle = Find(statusPage.transform, "Category Text").GetComponent<Text>();
                Require(category.GetComponent<CanvasGroup>().alpha < 0.7f &&
                        !categoryTitle.transform.IsChildOf(category.transform) &&
                        Mathf.Approximately(categoryTitle.color.a, 1f),
                    "The Friend Part background must be translucent without fading its title");
                var heartRect = Find(statusPage.transform, "Achievement Heart").GetComponent<RectTransform>();
                var visibleHeartCenter = heartRect.anchoredPosition +
                    new Vector2(7.61f - 8f, 8f - 6.72f) * (heartRect.rect.width / 16f);
                var visibleCircleCenter = new Vector2(
                    -101f + 20.5f * 202f / 208f, 0.5f * 202f / 208f);
                Require(Vector2.Distance(visibleHeartCenter, visibleCircleCenter) < 0.01f &&
                        Mathf.Abs(firstNumber.rectTransform.anchoredPosition.x - visibleCircleCenter.x) < 0.01f,
                    "The visible heart and achievement number must align to the circle, not its texture padding");
                owner.ShowMainMenu();
                Click(root.transform, "Back Button");
                Require(returned && !owner.IsVisible,
                    "Top-level return must restore the room owner");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvasObject);
            }
        }

        private static void Click(Transform root, string name)
        {
            var gameObject = Find(root, name);
            Require(gameObject != null, "Missing UI object " + name);
            var button = gameObject.GetComponent<Button>();
            Require(button != null, "Missing button on " + name);
            button.onClick.Invoke();
        }

        private static GameObject Find(Transform root, string name)
        {
            if (root.name == name)
            {
                return root.gameObject;
            }
            for (var index = 0; index < root.childCount; index++)
            {
                var result = Find(root.GetChild(index), name);
                if (result != null)
                {
                    return result;
                }
            }
            return null;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
