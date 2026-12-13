using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusDateDiningUiSmokeTest
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
        private static LovePlusDemoBootstrap host;
        private static string output, oldRoot, failure;
        private static IEnumerator proof;
        private static int lastFrame;
        private static double deadline;
        private static bool ending, mapOnly, mealOnly, shopOnly;
        private static readonly List<Texture2D> reviewTextures = new List<Texture2D>();
        private static readonly Dictionary<RawImage, Rect> reviewPanels = new Dictionary<RawImage, Rect>();
        private static readonly List<object> observations = new List<object>();
        private static T Get<T>(string field) => (T)typeof(LovePlusDemoBootstrap).GetField(field, Fields).GetValue(host);
        private static void Set(string field, object value) => typeof(LovePlusDemoBootstrap).GetField(field, Fields).SetValue(host, value);
        private static object Call(string name, params object[] args)
        {
            var method = typeof(LovePlusDemoBootstrap).GetMethod(name, Fields);
            return method.Invoke(host, method.GetParameters().Select((p, i) => i < args.Length ? args[i] : p.DefaultValue).ToArray());
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        public static void RunFromCommandLine()
        {
            output = Path.GetFullPath((Environment.GetEnvironmentVariable("LOVEPLUS_DINING_CAPTURE_ROOT") ??
                "build/shop-food-ui-20261116") + "/graphics-" + DateTime.UtcNow.ToString("HHmmss")); Directory.CreateDirectory(output);
            oldRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            failure = null; ending = false; proof = null; host = null; lastFrame = -1; observations.Clear(); reviewPanels.Clear();
            mapOnly = Environment.GetEnvironmentVariable("LOVEPLUS_DINING_MAP_ONLY") == "1";
            mealOnly = Environment.GetEnvironmentVariable("LOVEPLUS_DINING_MEAL_ONLY") == "1";
            shopOnly = Environment.GetEnvironmentVariable("LOVEPLUS_DINING_SHOP_ONLY") == "1";
            deadline = EditorApplication.timeSinceStartup + (mapOnly || mealOnly || shopOnly ? 300 : 700);
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorApplication.playModeStateChanged += State;
            EditorApplication.isPaused = false;
            EditorApplication.isPlaying = true;
        }
        private static void State(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode) EditorApplication.update += Tick;
            if (state != PlayModeStateChange.EnteredEditMode || !ending) return;
            EditorApplication.update -= Tick; EditorApplication.playModeStateChanged -= State;
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldRoot);
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new { passed = failure == null, failure, mapOnly, observations,
                mapCases = LovePlusDateMapWaitSmokeTest.CaseCount, mapChecks = LovePlusDateMapWaitSmokeTest.CheckCount }, Formatting.Indented));
            EditorApplication.Exit(failure == null ? 0 : 1);
        }
        private static void Tick()
        {
            try
            {
                Need(EditorApplication.timeSinceStartup < deadline, "Dining graphics proof timed out.");
                if (lastFrame == Time.frameCount) return; lastFrame = Time.frameCount;
                if (host == null) host = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
                if (host == null || proof == null && (!Get<bool>("demoInitialized") || Get<LovePlusStartupSequenceController>("startupSequence").IsLoading)) return;
                proof ??= RunProof();
                if (proof.MoveNext()) return;
            }
            catch (Exception error) { failure = error.ToString(); Debug.LogError(error); }
            ending = true; EditorApplication.isPlaying = false;
        }
        private static IEnumerator RunProof()
        {
            Call("StopOriginalScenario", true); Call("SetPrimaryPanelsInactive");
            var cameraObject = new GameObject("Dining input camera", typeof(Camera)); var camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(720, 1592, 24); camera.targetTexture = target; camera.enabled = false; camera.transform.position = new Vector3(0, 0, -10);
            var canvas = Get<Canvas>("canvas"); var previousCamera = canvas.worldCamera; var previousMode = canvas.renderMode;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
            var originalDriver = Get<ScenarioRuntimeDriver>("scenarioDriver");
            var fixtureObject = new GameObject("Dining fixture driver"); var driver = fixtureObject.AddComponent<ScenarioRuntimeDriver>();
            var source = Get<LovePlusPersistentSession>("persistentSession"); var before = Snapshot(source);
            try
            {
                if (!mapOnly)
                {
                Set("scenarioDriver", driver);
                if (!shopOnly)
                foreach (var category in new[] { 16, 606 })
                {
                    var background = Enumerable.Range(0, 9001).First(id => LovePlusMapBackgroundRules.IsValidSpot((uint)id) && LovePlusMapBackgroundRules.MainMap((uint)id) == category);
                    Get<LovePlusBackgroundPresentationController>("backgroundPresentation").SetBackground((uint)background, 0);
                    Get<LovePlusBackgroundPresentationController>("backgroundPresentation").SetBackgroundVisible(true);
                    while (Get<LovePlusBackgroundPresentationController>("backgroundPresentation").IsLoading) yield return null;
                    var game = new ScenarioGameState(); LovePlusLoverCouponInventory.InitializeNewPlayer(game);
                    var wallet = LovePlusLoverWallet.CreateNew(); wallet.balance = 50;
                    var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                    var menuIndex = Enumerable.Range(1, 28).First(index => LovePlusLoverFoodMenuCatalog.Foods((uint)index, 11)
                        .Any(food => text.Resolve(0x6300, food).Contains(category == 16 ? "拉面" : "乌冬")));
                    using var menu = new LovePlusLoverFoodMenuSession(game, wallet, new DateTime(2026, 11, 8, 12, 0, 0), null,
                        value => Call("ShowLoverDateFoodMenu", value));
                    var commands = LovePlusNativeCommands.CreateDefault(Get<UnityScenarioPresentationSink>("scenarioPresentation"),
                        createAllWaitTicket: () => (ScenarioAsyncTicket)Call("CreateScenarioAllWaitTicket"));
                    menu.Configure(commands, owner => (ScenarioAsyncTicket)typeof(LovePlusDemoBootstrap).GetMethod("CreateScenarioAllWaitTicketCore", Fields)
                        .Invoke(host, new object[] { owner }));
                    driver.Initialize(game, commands);
                    Need(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(816, (uint)menuIndex, (uint)background),
                        LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended,
                        "Food native did not wait: " + driver.Runtime.Status + "; " + driver.Runtime.Error);
                    yield return null;
                    var panel = Get<LovePlusLoverFoodMenuPanel>("loverDateFoodMenuPanel"); Need(panel != null, "Native food menu did not open.");
                    ApplyHeaderReview(panel, LovePlusFoodMenuUiAssets.Load(category).TextureIndex);
                    Need(!panel.Root.transform.Find("Food Detail Window").gameObject.activeSelf, "Unselected meal showed an empty detail card.");
                    Capture("food-empty-category-" + category);
                    Debug.Log("FOOD_UI_FIXTURE: requested=" + category + ", actual=" + menu.Category + ", menu=" + menu.Menu + ", foods=" + string.Join(",", menu.Candidates.Take(6).Select(id => id + ":" + menu.Price(id))));
                    var food = menu.Candidates.First(menu.CanPurchase); var balance = wallet.balance;
                    Click("Food Menu Item " + food); yield return null;
                    Need(wallet.balance == balance && menu.PendingTicket != null, "Food preview charged before confirmation.");
                    var desc = panel.Root.GetComponentsInChildren<Text>().Single(t => t.name == "Food Detail Description");
                    Need(desc.text == LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x6301, food), "Food description did not use6301.");
                    Capture("food-category-" + category); Click("Food Confirm"); yield return null;
                    Need(menu.PendingTicket == null && wallet.balance == balance - menu.Price(food) && (panel.Root == null || !panel.Root.activeInHierarchy),
                        "Food confirmation did not spend once and retire the UI.");
                    for (var poll = 0; poll < 12 && driver.Runtime.Status == ScenarioRuntimeStatus.Suspended; poll++)
                    {
                        if (Get<ScenarioAllPresentationBarrier>("allPresentationBarrier").IsComplete(driver.Runtime.PendingTicket)) driver.ResumePending();
                        yield return null;
                    }
                    Need(driver.Runtime.Status == ScenarioRuntimeStatus.Completed, "Actual meal wait did not finish after payment.");
                    observations.Add(new { category, background, menuIndex, food, price = menu.Price(food), skin = LovePlusFoodMenuUiAssets.Load(category).TextureIndex });
                    Debug.Log("LOVEPLUS_DINING_GRAPHICS_MEAL_OK: " + category);
                }
                if (shopOnly)
                {
                    var shops = RunShopProof(driver);
                    while (shops.MoveNext()) yield return shops.Current;
                }
                if (!mealOnly && !shopOnly)
                {
                var words = new Func<int, string>(id => (string)Call("ResolveLoverDateMenuText", id));
                using (var panel = new LovePlusLoverFreeTimePanel(Get<RectTransform>("safeAreaRoot"), Get<Font>("uiFont"), words))
                using (var free = new LovePlusLoverFreeTimeSession(panel.Show, panel.Close))
                {
                    var state = new LovePlusLoverDateScriptState().CaptureSnapshot(); state.invite_to_eat_rest = 1; state.extra_spots_remaining = 2;
                    free.Start(LovePlusLoverFreeTimeRequest.ForDate(0, LovePlusLoverDateScriptState.Restore(state), 0)); yield return null;
                    var wait = free.CreateAllWaitTicket(); Capture("free-time-shared-choices"); Click("Free Time Menu 6"); yield return null;
                    Need(free.IsComplete(wait) && free.EndType == 1 && panel.Root == null, "Shared choice did not preserve actual free-time outcome.");
                    Debug.Log("LOVEPLUS_DINING_GRAPHICS_CHOICES_OK");
                }
                }
                }
                Set("scenarioDriver", originalDriver);
                if (!mealOnly && !shopOnly)
                {
                LovePlusDateMapWaitSmokeTest.Capture = Capture;
                var maps = LovePlusDateMapWaitSmokeTest.RunWithHost(host);
                Debug.Log("LOVEPLUS_DINING_GRAPHICS_MAP_START");
                try { while (maps.MoveNext()) yield return null; } finally { (maps as IDisposable)?.Dispose(); LovePlusDateMapWaitSmokeTest.Capture = null; }
                }
                Need(Snapshot(source) == before, "UI proofs changed the source player save.");
                LovePlusLoverFoodMenuPanelSmokeTest.RunFromCommandLine();
            }
            finally
            {
                foreach (var texture in reviewTextures) UnityEngine.Object.Destroy(texture);
                reviewTextures.Clear();
                Set("scenarioDriver", originalDriver); canvas.worldCamera = previousCamera; canvas.renderMode = previousMode;
                UnityEngine.Object.Destroy(fixtureObject); UnityEngine.Object.Destroy(cameraObject); target.Release(); UnityEngine.Object.Destroy(target);
            }
        }
        private static string Snapshot(LovePlusPersistentSession s) => LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(s.Progression, s.ScenarioState,
            s.Revision, new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero), s.StoryMode, s.Guide));
        private static void Click(string name)
        {
            var button = UnityEngine.Object.FindObjectsOfType<Button>().Single(b => b.name == name && b.gameObject.activeInHierarchy);
            Canvas.ForceUpdateCanvases(); var canvas = button.GetComponentInParent<Canvas>().rootCanvas; canvas.worldCamera?.Render();
            var rect = (RectTransform)button.transform;
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, rect.TransformPoint(rect.rect.center)) };
            var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
            Need(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button, "Real pointer missed " + name);
            pointer.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler); ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }
        [Serializable] private sealed class HeaderReviewAsset { public string id, path; public float[] uv; }
        [Serializable] private sealed class HeaderReviewManifest { public int previewSkin; public HeaderReviewAsset[] assets; }
        private static void ApplyHeaderReview(LovePlusLoverFoodMenuPanel panel, int skin)
        {
            // Explicit Editor-only review: no release resource mapping, original
            // texture, candidate or gameplay owner is changed by this fixture.
            var path = Environment.GetEnvironmentVariable("LOVEPLUS_DINING_TITLE_PREVIEW_JSON");
            if (string.IsNullOrEmpty(path)) return;
            var manifest = JsonConvert.DeserializeObject<HeaderReviewManifest>(File.ReadAllText(path));
            if (manifest.previewSkin != skin) return;
            var clip = panel.Root.transform.Find("Food Menu Window/Food Header Clip");
            foreach (var pair in new[] { ("panel", "Food Menu Header"), ("title", "Food Menu Title") })
            {
                var row = manifest.assets.Single(a => a.id == pair.Item1 + skin);
                Need(row.uv?.Length == 4 && row.uv[2] > 0 && row.uv[3] > 0, "Invalid header review UV.");
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Header Review " + row.id,
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                Need(texture.LoadImage(File.ReadAllBytes(Path.GetFullPath(row.path))), "Header review PNG failed to load.");
                reviewTextures.Add(texture);
                var image = clip.Find(pair.Item2).GetComponent<RawImage>();
                image.texture = texture; image.uvRect = new Rect(row.uv[0], row.uv[1], row.uv[2], row.uv[3]);
                if (pair.Item1 == "panel") reviewPanels[image] = image.uvRect;
                if (pair.Item1 == "title") image.rectTransform.sizeDelta = new Vector2(
                    Mathf.Min(100, 20 * texture.width * row.uv[2] / (texture.height * row.uv[3])), 20);
            }
        }
        private static void VerifyFoodLayout()
        {
            foreach (var pair in reviewPanels)
            {
                if (pair.Key == null) continue;
                // Cover by cropping the source UV, never by scaling its axes
                // independently. Recalculate after each capture size change.
                var image = pair.Key; var uv = pair.Value;
                var sourceAspect = image.texture.width * uv.width / (image.texture.height * uv.height);
                var targetAspect = image.rectTransform.rect.width / image.rectTransform.rect.height;
                if (sourceAspect > targetAspect)
                {
                    var width = uv.width * targetAspect / sourceAspect;
                    uv.x += (uv.width - width) / 2; uv.width = width;
                }
                else
                {
                    var height = uv.height * sourceAspect / targetAspect;
                    uv.y += (uv.height - height) / 2; uv.height = height;
                }
                image.uvRect = uv;
                Need(Mathf.Abs(image.rectTransform.rect.width / (image.texture.width * uv.width) -
                    image.rectTransform.rect.height / (image.texture.height * uv.height)) < .0001f,
                    "Reviewed header distorted its source artwork.");
            }
            var panel = Get<LovePlusLoverFoodMenuPanel>("loverDateFoodMenuPanel");
            var root = panel.Root.transform;
            Rect Bounds(string name)
            {
                var corners = new Vector3[4]; ((RectTransform)root.Find(name)).GetWorldCorners(corners);
                var low = root.InverseTransformPoint(corners[0]); var high = root.InverseTransformPoint(corners[2]);
                return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
            }
            var balance = Bounds("Food Balance Window"); var menu = Bounds("Food Menu Window");
            Need(menu.yMin >= ((RectTransform)root).rect.yMin + 40, "Meal menu overlapped the fixed confirmation strip.");
            var card = root.Find("Food Detail Window");
            if (card.gameObject.activeSelf)
            {
                var detail = Bounds("Food Detail Window");
                Need(Mathf.Abs(balance.width - detail.width) < .01f && Mathf.Abs(menu.width - detail.width) < .01f, "Food frames did not share the same visible width.");
                Need(balance.yMin > detail.yMax && detail.yMin > menu.yMax, "Food stack order/spacing is wrong.");
            }
            else Need(balance.yMin > menu.yMax, "Empty detail left a wrongly ordered menu.");
            var money = root.GetComponentsInChildren<Text>().Single(t => t.name == "Balance");
            Need(money.text.All(char.IsDigit) && money.color.b > money.color.r && money.fontSize > 12,
                "Balance number was not separate blue text.");
            foreach (var row in root.GetComponentsInChildren<LovePlusOptionMenuItem>())
            {
                var viewport = row.GetComponentInParent<ScrollRect>().viewport;
                var corners = new Vector3[4]; ((RectTransform)row.transform).GetWorldCorners(corners);
                Need(viewport.InverseTransformPoint(corners[0]).x >= viewport.rect.xMin &&
                    viewport.InverseTransformPoint(corners[2]).x <= viewport.rect.xMax,
                    "Meal row sides were clipped by the scroll viewport.");
                Need(row.targetGraphic is LovePlusMailMenuFrame && row.Label.alignment == TextAnchor.MiddleCenter,
                    "Meal item did not use centered CreateMail.");
            }
            var clip = (RectTransform)root.Find("Food Menu Window/Food Header Clip");
            var title = (RectTransform)clip.Find("Food Menu Header");
            Need(clip.GetComponent<Mask>() != null && clip.GetComponent<CanvasRenderer>() != null &&
                clip.GetComponent<Graphic>() != null && Mathf.Abs(title.rect.width - clip.rect.width) < .01f &&
                Mathf.Abs(title.rect.height - 34.25f) < .01f,
                "Header did not fill its rounded clipping mask.");
            var headerImage = title.GetComponent<RawImage>();
            var headerUv = headerImage.uvRect;
            Need(Mathf.Abs(title.rect.width / (headerImage.texture.width * headerUv.width) -
                title.rect.height / (headerImage.texture.height * headerUv.height)) < .0001f,
                "Production food header stretched its artwork.");
            var lettering = (RectTransform)clip.Find("Food Menu Title");
            var textImage = lettering.GetComponent<RawImage>();
            Need(Mathf.Abs(lettering.rect.width / lettering.rect.height - textImage.texture.width * textImage.uvRect.width /
                (textImage.texture.height * textImage.uvRect.height)) < .001f, "Food title glyphs were stretched.");
            Need(root.GetComponentsInChildren<ScrollRect>().Single().viewport.rect.height >= 45,
                "Short-screen menu has no usable scrolling viewport.");
        }
        private static void Capture(string name)
        {
            foreach (var height in new[] { 1280, 1592 })
                LovePlusScenarioCapture.Capture(host, output, name + "-" + height, 720, height,
                    verify: () =>
                    {
                        if (name.StartsWith("food-", StringComparison.Ordinal)) VerifyFoodLayout();
                        if (name.StartsWith("mode", StringComparison.Ordinal))
                            LovePlusLoverHomeUiSmokeTest.VerifyTownMapRender(Get<GameObject>("loverDateMenu"));
                    });
        }
    }
}
