using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusMyDataPresentationSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunRelatedFromCommandLine()
        {
            RunFromCommandLine();
            LovePlusMailComposePresentationSmokeTest.RunFromCommandLine();
            LovePlusMailRingtonePresentationSmokeTest.RunFromCommandLine();
            LovePlusMailUiRenderSmokeTest.RunFromCommandLine();
            LovePlusLoverInventoryUiSmokeTest.RunFromCommandLine();
            LovePlusFoodCollectionUiSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_MYDATA_RELATED_OK");
        }

        public static void RunInventoryFromCommandLine()
        {
            RunFromCommandLine();
            LovePlusLoverInventoryUiSmokeTest.RunFromCommandLine();
            LovePlusFoodCollectionUiSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_MYDATA_INVENTORY_OK");
        }

        public static void RunFromCommandLine()
        {
            Need(SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null, "Graphics required.");
            var output = Path.GetFullPath("Builds/Validation/mydata");
            Directory.CreateDirectory(output);
            var saves = Path.Combine(Path.GetTempPath(), "loveplus-mydata-" + Guid.NewGuid().ToString("N"));
            var host = new GameObject("My Data Host"); host.SetActive(false);
            var root = new GameObject("My Data Canvas", typeof(RectTransform), typeof(Canvas));
            var cameraRoot = new GameObject("My Data Camera", typeof(Camera));
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            var previousTarget = RenderTexture.active;
            RenderTexture target = null;
            Texture2D pixels = null;
            var errors = new List<string>();
            void OnLog(string message, string stack, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message);
            }
            Application.logMessageReceived += OnLog;
            try
            {
                var canvas = root.GetComponent<Canvas>();
                var camera = cameraRoot.GetComponent<Camera>();
                camera.orthographic = true;
                camera.transform.position = new Vector3(0, 0, -10);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.55f, .67f, .72f);
                camera.cullingMask = 1 << 30;
                canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera; canvas.scaleFactor = 3;
                var safe = new GameObject("Safe Area", typeof(RectTransform)).GetComponent<RectTransform>();
                safe.SetParent(root.transform, false); safe.anchorMin = Vector2.zero; safe.anchorMax = Vector2.one; safe.sizeDelta = Vector2.zero;
                var font = LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/LovePlusMailSC-Regular");
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(saves));
                session.Progression.LoverMode.CompleteConfession(0, session.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                session.Progression.OpeningProfile.SetRoomStyle(1);
                var demo = host.AddComponent<LovePlusDemoBootstrap>();
                Set("canvas", canvas); Set("safeAreaRoot", safe); Set("uiFont", font); Set("persistentSession", session);
                var todoRoot = new GameObject("ToDo Root", typeof(RectTransform), typeof(Image));
                var todoBackdrop = new GameObject("Room Background Clip", typeof(RectTransform));
                todoBackdrop.transform.SetParent(todoRoot.transform, false);
                todoRoot.transform.SetParent(safe, false);
                var todoRect = (RectTransform)todoRoot.transform;
                todoRect.anchorMin = Vector2.zero; todoRect.anchorMax = Vector2.one; todoRect.sizeDelta = Vector2.zero;
                var todo = host.AddComponent<LovePlusTodoUi>();
                Set("todoUi", todo); Set("todoRoot", todoRoot);
                todo.Initialize(todoRoot, font, () => session.ScenarioState, () => 0, () => 0, () => { }, () => { });
                var lover = false;
                var walletAvailable = true;
                todo.ConfigureLoverMenus(() => lover, () => Invoke("ShowLoverInventory"), () => Invoke("ShowCameraEquipment"),
                    () => walletAvailable ? session.Progression.LoverMode.Wallet?.balance : null);
                foreach (var height in new[] { 320, 426, 530 })
                foreach (var hd in new[] { false, true })
                {
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    ((RectTransform)root.transform).sizeDelta = new Vector2(240, height);
                    camera.orthographicSize = height / 2f;
                    target = new RenderTexture(720, height * 3, 24); camera.targetTexture = target;
                    pixels = new Texture2D(720, height * 3, TextureFormat.RGB24, false);
                    typeof(LovePlusDemoBootstrap).GetMethod("EnsureLoverRoomShell", Private).Invoke(demo, new object[] { null });
                    todoRoot.GetComponent<Image>().color = Color.clear;
                    lover = false; todo.ShowMainMenu(); Click(todoRoot, "Status Button");
                    Need(Find(todoRoot, "Category Text").GetComponent<Text>().text == "Friend Part", "Friend mode title changed.");
                    Capture("friend-status");
                    lover = true; session.Progression.LoverMode.Wallet.balance = 100;
                    todo.ShowMainMenu(); Click(todoRoot, "Status Button");
                    Need(Find(todoRoot, "Category Text").GetComponent<Text>().text == "持有金钱：", "Lover status must display the wallet label instead of Friend Part.");
                    var label = Find(todoRoot, "Category Text").GetComponent<Text>();
                    var balance = Find(todoRoot, "Money Value").GetComponent<Text>();
                    Need(label.alignment == TextAnchor.MiddleLeft && balance.alignment == TextAnchor.MiddleRight && balance.text == "100", "Wallet label/value alignment or value is wrong.");
                    Need(balance.color.b > balance.color.r && balance.color.b > balance.color.g, "Wallet digits must be blue.");
                    Capture("lover-status"); CheckText(balance);
                    session.Progression.LoverMode.Wallet.balance = 100000000;
                    todo.ShowMainMenu(); Click(todoRoot, "Status Button");
                    Need(balance.text == "100000000", "Reopening must refresh the real wallet.");
                    Capture("lover-status-maximum"); CheckText(balance);
                    walletAvailable = false;
                    todo.ShowMainMenu(); Click(todoRoot, "Status Button");
                    Need(balance.text == "—", "Missing legacy wallet must stay unknown, not become zero.");
                    walletAvailable = true;
                    lover = false; todo.ShowMainMenu(); Click(todoRoot, "Status Button");
                    Need(!balance.gameObject.activeSelf && label.text == "Friend Part", "Switching back to Friend must hide the wallet.");
                    lover = true; todo.ShowMainMenu(); Click(todoRoot, "Inventory Button");
                    var inventoryBefore = JsonConvert.SerializeObject(session.Progression.LoverMode.Inventory);
                    var originalState = session.ScenarioState.CaptureSnapshot();
                    var page = Inventory();
                    Need(Find(page, "Inventory Panel")?.GetComponent<LovePlusMailComposePanelGraphic>() != null, "Inventory must share the compose panel instead of an opaque generic button panel.");
                    Need(Find(page, "Inventory Tab Stack") != null, "Inventory must share the compact stacked tabs.");
                    Need(Find(page, "Inventory Kind Picker") == null, "Removed category button reappeared.");
                    Need(Find(page, "Inventory Scroll Viewport")?.GetComponent<ScrollRect>() != null, "Inventory must scroll instead of paging.");
                    var inventoryFrame=(RectTransform)Find(page,"Inventory Panel").transform;
                    Need(inventoryFrame.anchorMin==Vector2.zero && inventoryFrame.anchorMax==Vector2.one, "Inventory frame must fill the available mobile height.");
                    Capture("inventory-empty");
                    // Explicit fixture covers list layout only, never natural acquisition.
                    for (var id = 0; id < 513; id++) session.Progression.LoverMode.Inventory.RecordPurchase(id, 2012, 4, 9);
                    var received = new LovePlusLoverReceivedGiftState(session.ScenarioState);
                    received.Receive(session.Progression.LoverMode.Inventory, 42,
                        LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2012, 4, 15)));
                    if (session.ScenarioState.ReadNativeValue(LovePlusLoverSharedStock.KnownKey) == 0)
                        LovePlusLoverSharedStock.InitializeNewPlayer(session.ScenarioState);
                    var stock = new LovePlusLoverSharedStock(session.ScenarioState, session.Progression.LoverMode.Inventory);
                    for (var category = 0; category < 3; category++)
                    for (var id = 0; id < 5; id++) stock.Acquire(category, id, new DateTime(2012, 4, 15));
                    foreach (var food in new uint[] { 236, 237, 238, 239, 240 })
                        LovePlusLoverFoodRecord.Record(session.ScenarioState, 1, food, 11, 1, 99, 7);
                    var stateBefore = JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot());
                    var seededInventory = JsonConvert.SerializeObject(session.Progression.LoverMode.Inventory);
                    Invoke("ShowLoverInventory"); Capture("inventory-owned"); CheckList();
                    var listScroll=Inventory().GetComponentsInChildren<ScrollRect>().Single();
                    Need(listScroll.content.childCount==513,"All owned gifts must be in the scroll content.");
                    var scrollbar = Find(Inventory(), "Inventory Scrollbar").GetComponent<Scrollbar>();
                    Need(scrollbar != null && scrollbar.GetComponent<CanvasGroup>().alpha == 0, "The idle scrollbar must be hidden.");
                    var inventoryUi = Inventory().GetComponent<LovePlusInventoryPanelUi>();
                    var updateIndicator = typeof(LovePlusInventoryPanelUi).GetMethod("LateUpdate", Private);
                    var firstLabel = listScroll.content.GetChild(0).Find("Label").GetComponent<RectTransform>();
                    Need(Mathf.Abs(firstLabel.anchoredPosition.x) < .01f, "A NEW badge must not shift the item name.");
                    var badge = listScroll.content.GetChild(0).Find("Item New").GetComponent<Text>();
                    var badgeLeft = listScroll.viewport.InverseTransformPoint(badge.rectTransform.TransformPoint(badge.rectTransform.rect.min)).x;
                    Need(badgeLeft >= listScroll.viewport.rect.xMin, "The NEW badge must fit within the viewport.");
                    CheckText(badge);
                    scrollbar.value = 0;
                    listScroll.onValueChanged.Invoke(listScroll.normalizedPosition);
                    updateIndicator.Invoke(inventoryUi, null);
                    Need(scrollbar.GetComponent<CanvasGroup>().alpha > 0 && scrollbar.handleRect.rect.height >= 29.9f,
                        "Scrolling must reveal a long thumb.");
                    Capture("inventory-scroll-bottom"); CheckList();
                    var thumbHeight = scrollbar.handleRect.rect.height;
                    foreach (var position in new[] { .2f, .6f, .9f })
                    {
                        listScroll.verticalNormalizedPosition = position;
                        Canvas.ForceUpdateCanvases();
                        Need(Mathf.Abs(scrollbar.handleRect.rect.height - thumbHeight) < .01f,
                            "ScrollRect layout must not overwrite the thumb size.");
                        updateIndicator.Invoke(inventoryUi, null);
                        Need(Mathf.Abs(scrollbar.handleRect.rect.height - thumbHeight) < .01f &&
                            Mathf.Abs(scrollbar.value - position) < .001f, "The thumb must travel without changing size.");
                    }
                    scrollbar.value = 0;
                    typeof(LovePlusInventoryPanelUi).GetField("scrollIndicatorUntil", Private).SetValue(inventoryUi, 0f);
                    updateIndicator.Invoke(inventoryUi, null);
                    Need(scrollbar.GetComponent<CanvasGroup>().alpha == 0, "The scrollbar must hide after scrolling.");
                    Need(listScroll.verticalNormalizedPosition < .001f, "Dragging the scrollbar must move the list.");
                    listScroll.verticalNormalizedPosition=1;
                    for (var offset = 0; offset < 6; offset++)
                    {
                        var tab = (1 + offset) % 6;
                        Capture("inventory-tab-" + tab); CheckList();
                        Need(Inventory().GetComponentsInChildren<Button>().Any(b => b.name == "Back Button"), "Each tab must retain the shared bottom-left Back.");
                        Click(Inventory(), "Inventory Tab Next");
                        Click(Inventory(), "Inventory Tab Previous");
                        Click(Inventory(), "Inventory Tab Next");
                    }
                    Invoke("ShowLoverInventory");
                    var longName = (Button)typeof(LovePlusDemoBootstrap).GetMethod("CreateInventoryRow", Private).Invoke(demo,
                        new object[] { Inventory().transform, "纪念日收到的红色格纹围巾", new Vector2(0, 14), (Action)(() => { }), false });
                    Inventory().GetComponentInChildren<ScrollRect>().verticalNormalizedPosition=0;
                    Capture("inventory-long-name");
                    CheckText(longName.transform.parent.GetComponentInChildren<Text>());
                    UnityEngine.Object.DestroyImmediate(longName.transform.parent.gameObject);
                    Need(Find(Inventory(), "Count") == null, "The inventory must not display a total.");
                    var listContent = Inventory().GetComponentInChildren<ScrollRect>().content;
                    for (var toggle = 0; toggle < 4; toggle++) LovePlusHighDefinitionUi.SetEnabled(!LovePlusHighDefinitionUi.Enabled);
                    Need(Inventory().GetComponentInChildren<ScrollRect>().content == listContent, "HD switches must refresh without rebuilding the list.");
                    Need(seededInventory == JsonConvert.SerializeObject(session.Progression.LoverMode.Inventory), "Browsing mutated gift ownership/history.");
                    Need(stateBefore == JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot()), "List navigation mutated runtime state.");
                    inventoryUi = Inventory().GetComponent<LovePlusInventoryPanelUi>();
                    safe.offsetMin = new Vector2(0, 7); safe.offsetMax = new Vector2(0, -9);
                    inventoryUi.ShowDetail(font, "物品详情", "介绍", "", null);
                    var shade = (RectTransform)Find(Inventory(), "Full Screen Shade").transform;
                    Capture("inventory-detail-shade");
                    var canvasRect = (RectTransform)root.transform;
                    var shadeMin = canvasRect.InverseTransformPoint(shade.TransformPoint(shade.rect.min));
                    var shadeMax = canvasRect.InverseTransformPoint(shade.TransformPoint(shade.rect.max));
                    Need(Vector2.Distance(shadeMin, canvasRect.rect.min) < .01f &&
                        Vector2.Distance(shadeMax, canvasRect.rect.max) < .01f, "The shade must cover the canvas beyond the safe area.");
                    Click(Inventory(), "Full Screen Shade");
                    Need(!inventoryUi.HasDetail, "Tapping the shade must close the detail.");
                    safe.offsetMin = safe.offsetMax = Vector2.zero;
                    Click(Inventory(), "Back Button");
                    Need(Inventory() == null && todoRoot.activeSelf && Find(todoRoot, "Inventory Button").activeInHierarchy,
                        "Inventory Back must reopen the My Data menu.");
                    if (height == 426 && hd)
                    {
                        // A UI opened outside the equipment save boundary must still be closable.
                        if (!new LovePlusCameraWork(session.ScenarioState).IsKnown)
                            LovePlusCameraWork.InitializeNewPlayer(session.ScenarioState);
                        stock.Acquire(0, 63, new DateTime(2012, 4, 15));
                        var revision = session.Revision;
                        var beforeCamera = JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot());
                        Click(todoRoot, "Camera Button");
                        var cameraPage = Inventory();
                        Need(Find(cameraPage, "Camera Equipment 3") != null, "Camera must display its automatically selected card.");
                        Need(Find(cameraPage, "Item Pattern") == null, "Camera equipment fields must use solid fills.");
                        Capture("camera-equipment");
                        Click(cameraPage, "Camera Equipment Back");
                        Need(Inventory() == null && todoRoot.activeSelf && session.Revision == revision &&
                            beforeCamera == JsonConvert.SerializeObject(session.ScenarioState.CaptureSnapshot()),
                            "Camera Back must reopen My Data without publishing the staged card outside Lover Home.");
                    }
                    // Restore this isolated fixture between aspect-ratio iterations.
                    var originalInventory = JsonConvert.DeserializeObject<LovePlusLoverItemInventory>(inventoryBefore);
                    session.Progression.LoverMode.CommitShopPurchase(originalInventory, session.Progression.LoverMode.Wallet);
                    session.ScenarioState.RestoreSnapshot(originalState);
                    camera.targetTexture = null;
                    UnityEngine.Object.DestroyImmediate(target); target = null;
                    UnityEngine.Object.DestroyImmediate(pixels); pixels = null;
                }
                Need(errors.Count == 0, "Unexpected UI errors: " + string.Join("; ", errors.Take(3)));
                Debug.Log("LOVEPLUS_MYDATA_PRESENTATION_OK: Friend/Lover titles, live wallet, six inventory tabs, three aspect ratios, original/HD.");

                void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(demo, value);
                void Invoke(string name) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(demo, null);
                GameObject Inventory() => (GameObject)typeof(LovePlusDemoBootstrap).GetField("loverInventoryRoot", Private).GetValue(demo);
                void CheckList()
                {
                    var page = Inventory(); var panel = Find(page, "Inventory Scroll Content").GetComponent<RectTransform>();
                    foreach (var row in page.GetComponentsInChildren<RectTransform>().Where(t => t.name.StartsWith("Inventory Gift ") || t.name.StartsWith("Inventory Stock ") || t.name.StartsWith("Food Collection ")))
                    {
                        var min = panel.InverseTransformPoint(row.TransformPoint(row.rect.min));
                        var max = panel.InverseTransformPoint(row.TransformPoint(row.rect.max));
                        Need(min.x >= panel.rect.xMin && max.x <= panel.rect.xMax && min.y >= panel.rect.yMin && max.y <= panel.rect.yMax, "Item rows must stay inside the continuous scroll content.");
                        foreach (var text in row.parent.GetComponentsInChildren<Text>())
                            if (!text.canvasRenderer.cull) CheckText(text);
                    }
                }
                void Capture(string name)
                {
                    foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                    File.WriteAllBytes(Path.Combine(output, name + "-" + heightForFile() + (LovePlusHighDefinitionUi.Enabled ? "-hd" : "-original") + ".png"), pixels.EncodeToPNG());
                }
                int heightForFile() => Mathf.RoundToInt(((RectTransform)root.transform).rect.height);
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
                LovePlusHighDefinitionUi.SetEnabled(previousHd); RenderTexture.active = previousTarget;
                cameraRoot.GetComponent<Camera>().targetTexture = null;
                if (target != null) UnityEngine.Object.DestroyImmediate(target);
                if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(host); UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(cameraRoot);
                if (Directory.Exists(saves)) Directory.Delete(saves, true);
            }
        }

        private static GameObject Find(GameObject root, string name) => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name)?.gameObject;
        private static void Click(GameObject root, string name) => Find(root, name).GetComponentInChildren<Button>().onClick.Invoke();
        private static void ClickLabel(GameObject root, string label) => root.GetComponentsInChildren<Button>().Single(b => b.transform.parent.name == label).onClick.Invoke();
        private static void CheckText(Text text)
        {
            var mesh = text.canvasRenderer.GetMesh();
            try
            {
                Need(mesh != null && mesh.vertexCount > 0, "Text must have rendered glyphs: " + text.text);
                Need(text.cachedTextGenerator.characterCountVisible >= text.text.Length,
                    "Text must not truncate the amount or item name: " + text.text);
            }
            finally { if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh); }
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
