using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusMyroomSharedMenuSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public static void RunFeedbackReproFromCommandLine() => Run(true);
        public static void RunFromCommandLine() => Run(false);
        public static void RunMotionFromCommandLine() => Run(false, true);
        public static void RunRegressionFromCommandLine()
        {
            LovePlus.Scenario.Editor.FriendConditionDatabaseSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.LoverSleepEventResolverSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.LoverSchedulePlanningSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.LoverOfflineScheduleSmokeTest.RunFromCommandLine();
            LovePlusModeBadgePreflight.Validate();
            Run(false, true);
            LovePlus.Scenario.Editor.HomeSdRulesSmokeTest.RunFromCommandLine();
            LovePlusLoverHomeAvailabilitySmokeTest.RunFromCommandLine();
            LovePlusMyroomUiSmokeTest.RunTelephoneFromCommandLine();
        }
        private static void Run(bool feedbackOnly, bool motion = false)
        {
            var holder = new GameObject("Shared Home Fixture"); holder.SetActive(false);
            var canvasObject = new GameObject("Shared Home Canvas", typeof(RectTransform), typeof(Canvas));
            var directory = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_MYROOM_UI_OUTPUT") ??
                "build/myroom-refinement-20261118");
            var saveRoot = Path.Combine(directory, "saves-" + Guid.NewGuid().ToString("N"));
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            try
            {
                Directory.CreateDirectory(directory);
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(240, 530);
                Set(host, "canvas", canvas); Set(host, "safeAreaRoot", (RectTransform)canvas.transform);
                Set(host, "uiFont", LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(saveRoot));
                persistent.StartNewGame();
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2026, 10, 1, LovePlusOriginalCalendarDateSeed.Id));
                persistent.StoryMode.CompleteFriendMode();
                persistent.Progression.OpeningProfile.SetRoomStyle(1); Set(host, "persistentSession", persistent);
                var session = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                    persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
                Set(host, "storyModeSession", session);
                Call(host, "CreateLoverOriginalHome");
                var home = (GameObject)Get(host, "loverHomeRoot"); home.SetActive(true);
                var panel = home.GetComponentInChildren<LovePlusHomeActionPanel>();
                panel.Show("日程未输入", 0);
                Set(host, "loverEditorClock", (Func<DateTime>)(() => throw new InvalidOperationException("HOME_TEST_TRANSIENT_RESOURCE_NOT_READY")));
                Call(host, "UpdateLoverResultMail");
                Call(panel, "LateUpdate");
                Require(!panel.Feedback.text.Contains("HOME_TEST_TRANSIENT_RESOURCE_NOT_READY") &&
                    panel.transform.Find("Artwork").gameObject.activeSelf,
                    "Transient background poll exposed the internal error and covered the current schedule: " + panel.Feedback.text);
                if (feedbackOnly) { Debug.Log("LOVEPLUS_HOME_FEEDBACK_REPRO_FIXED"); return; }
                Set(host, "loverEditorClock", (Func<DateTime>)(() => new DateTime(2026, 11, 18, 19, 15, 0)));
                session.InitializeLoverHome(enterHome: false, observedTime: new DateTime(2026, 11, 18, 19, 15, 0));
                var watch = Stopwatch.StartNew();
                Call(host, "RefreshLoverHomeCurrentAction", new DateTime(2026, 11, 18, 19, 15, 0));
                watch.Stop();
                var coldMs = watch.Elapsed.TotalMilliseconds;
                watch.Restart();
                for (var attempt = 0; attempt < 100; attempt++)
                    Call(host, "RefreshLoverHomeCurrentAction", new DateTime(2026, 11, 18, 19, 15, 0));
                watch.Stop();
                Require(panel.transform.Find("Artwork").gameObject.activeSelf && panel.Message.text.Length > 0,
                    "Empty schedule did not render without an SD presenter.");
                Require(Get(host, "loverHomeSd") == null, "Schedule fixture accidentally started SD.");
                Require(panel.Feedback.text == "", "Schedule retained stale feedback.");
                var bars = home.GetComponentsInChildren<LovePlusIconMenuItem>(true);
                Require(bars.Length == 5 && bars.Count(item => item.name == "Shared Icon Menu") == 3,
                    "Home must use three shared standard and two compact menus.");
                Require(bars.All(item => item.IconTransform.localScale == Vector3.one * .85f),
                    "Room glyphs must shrink inside the unchanged circular badges.");
                var mail = bars.Single(item => item.Label.text == "邮 件");
                var phone = bars.Single(item => item.Label.text == "电 话");
                Require(bars.Any(item => item.Label.text == "日 程") && bars.Where(item => item.name == "Shared Icon Menu")
                    .All(item => item.Label.fontSize == 14 && item.Label.resizeTextMaxSize == 14),
                    "Home primary menu lettering must use 14 and one ASCII space between each pair of glyphs.");
                foreach (var item in bars.Where(item => item.name == "Shared Icon Menu"))
                    Require(Mathf.Approximately(((RectTransform)item.transform).rect.height, 56) &&
                        Mathf.Abs(item.Label.rectTransform.offsetMin.x) < .001f &&
                        Mathf.Abs(item.Label.rectTransform.offsetMax.x) < .001f,
                        "Room menu lettering must be centered across the full item width: " + item.Label.text +
                        " height=" + ((RectTransform)item.transform).rect.height + " min=" + item.Label.rectTransform.offsetMin +
                        " max=" + item.Label.rectTransform.offsetMax);
                foreach (var item in new[] { mail, phone })
                {
                    var notice = item.GetComponent<LovePlusHomeMenuNotification>(); notice.Attention = true;
                    var badge = notice.GetComponentsInChildren<Image>(true).Single(image => image.name == "NEW");
                    Require(badge.gameObject.activeSelf && !badge.raycastTarget &&
                        badge.rectTransform.anchoredPosition - item.IconTransform.anchoredPosition == new Vector2(0, 21),
                        "NEW must sit above the icon on the same centerline without eating taps.");
                    notice.Advance(LovePlusHomeMenuNotification.BlinkPeriod / 2f);
                    Require(badge.color.a > .5f && badge.color.a < .65f, "NEW must dim without disappearing.");
                    notice.Advance(LovePlusHomeMenuNotification.BlinkPeriod / 2f);
                    Require(badge.color.a > .99f, "NEW must brighten again on its own clock.");
                    notice.Attention = false; notice.Attention = true;
                    foreach (var angle in new[] { 10f, 0f, -10f, 0f, 10f })
                    {
                        notice.Advance(5f / (60f * LovePlusHomeMenuNotification.ShakeSpeed));
                        Require(Mathf.Abs(Mathf.DeltaAngle(item.IconTransform.localEulerAngles.z, angle)) < .02f,
                            "Native 20-frame attention curve diverged.");
                    }
                    item.interactable = false; notice.Advance(.1f);
                    Require(!notice.IsPlaying && Mathf.Abs(Mathf.DeltaAngle(item.IconTransform.localEulerAngles.z, 0)) < .02f,
                        "Disabled icon retained a rotation.");
                    item.interactable = true;
                    item.gameObject.SetActive(false); item.gameObject.SetActive(true);
                    notice.Advance(5f / 60);
                    Require(notice.IsPlaying, "Reopened menu lost attention state.");
                }
                var secondary = (LovePlusIconMenuItem)Get(host, "loverSleepButton");
                VerifyRoomArt(secondary, "Sleep");
                var youth = (Texture2D)typeof(LovePlusDemoBootstrap).GetMethod("LoadLoverHomeMenuIcon", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { "main_icon_special_top_RGBA4" });
                foreach (var item in bars.Where(item => item != secondary))
                {
                    var name = item.Label.text == "日 程" ? "Schedule" : item == mail ? "Mail" : item == phone ? "Telephone" : "Love";
                    VerifyRoomArt(item, name);
                }
                secondary.Label.text = "青春之夜";
                secondary.SetIcon(youth);
                VerifyRoomArt(secondary, "Youth");
                foreach (var item in new[] { secondary, bars.Single(bar => bar.Label.text == "爱相随") })
                {
                    var labelRect = item.Label.rectTransform;
                    Require(Mathf.Approximately(((RectTransform)item.transform).rect.width, 92) &&
                        Mathf.Approximately(labelRect.offsetMin.x, 29.2f) && Mathf.Approximately(labelRect.offsetMax.x, -3.2f),
                        "Compact room text must center in the body to the right of the medallion.");
                }
                foreach (var name in new[] { "Room Icon btn05", "Room Icon btn07" })
                {
                    Call(host, "SetLoverNew", name, true);
                    var badge = (RectTransform)home.GetComponentsInChildren<Transform>(true)
                        .Single(t => t.name == name).Find("NEW");
                    Require(badge.anchoredPosition == new Vector2(0, 24) && !badge.GetComponent<Image>().raycastTarget,
                        "Grid NEW is offset from the icon or intercepts its input.");
                }
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    CaptureRefinement(host, canvas, directory, mail, phone);
                if (motion)
                {
                    if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                        CaptureModeBadges(directory, (Font)Get(host, "uiFont"));
                    ProbeMotion(host, canvas, directory, bars);
                }
                Debug.Log("LOVEPLUS_MYROOM_SHARED_MENU_OK firstScheduleMs=" + coldMs + " warmScheduleMeanMs=" + watch.Elapsed.TotalMilliseconds / 100 +
                    " sharedCreate=3 compact=2 fasterShake=0.3s blink=0.87s feedbackFault=hidden SD=absent");
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previousHd);
                UnityEngine.Object.DestroyImmediate(canvasObject); UnityEngine.Object.DestroyImmediate(holder);
                if (Directory.Exists(saveRoot)) Directory.Delete(saveRoot, true);
            }
        }

        private static void VerifyRoomArt(LovePlusIconMenuItem item, string name)
        {
            var texture = item.IconTransform.GetComponent<RawImage>().texture;
            var expected = name == "Mail" ? new Vector2Int(1402, 1122) :
                name == "Love" || name == "Youth" ? new Vector2Int(1280, 1152) : new Vector2Int(1254, 1254);
            Require(texture != null && texture.name == name && texture.width == expected.x && texture.height == expected.y,
                "Room icon did not load the approved artwork at its original dimensions: " + name);
        }

        private static void ProbeMotion(LovePlusDemoBootstrap host, Canvas canvas, string directory,
            LovePlusIconMenuItem[] items)
        {
            var home = (GameObject)Get(host, "loverHomeRoot");
            var transition = (LovePlusMyroomMenuTransition)Get(host, "roomMenuTransition");
            var animators = home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>(true)
                .Where(animator => animator.name.StartsWith("Room Bar ", StringComparison.Ordinal)).ToArray();
            var main = items.Where(item => item.name == "Shared Icon Menu").ToArray();
            var compact = items.Except(main).ToArray();
            var cache = (System.Collections.IDictionary)typeof(LovePlusBclanPanePlayer)
                .GetField("DocumentCache", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            var speed = (float)typeof(LovePlusDemoBootstrap)
                .GetField("MyroomMainMenuExitSpeed", BindingFlags.NonPublic | BindingFlags.Static).GetRawConstantValue();
            Canvas.ForceUpdateCanvases();
            var card = (RectTransform)home.GetComponentInChildren<LovePlusHomeActionPanel>(true).transform;
            var cardOrigin = card.anchoredPosition;
            var sdArea = (RectTransform)Get(host, "loverHomeSdArea");
            var beforeCache = cache.Count;
            var allocationStart = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            var completed = 0;
            transition.Play(() => completed++, speed);
            watch.Stop();
            var clickMs = watch.Elapsed.TotalMilliseconds;
            var clickBytes = GC.GetAllocatedBytesForCurrentThread() - allocationStart;
            var newActs = cache.Count - beforeCache;
            var compactStillVisible = compact.Count(item => item.gameObject.activeInHierarchy);
            var clipping = main.All(item => item.GetComponentInParent<RectMask2D>() != null);
            Require(!sdArea.gameObject.activeSelf, "SD remains visible during room exit.");
            var cardOffsets = new float[18];
            var positions = new float[18][];
            var stepMs = new double[18];
            var completedAt = 0f;
            for (var frame = 0; frame < positions.Length; frame++)
            {
                watch.Restart();
                if (frame > 0)
                    foreach (var animator in animators) animator.Advance(1f / 60f);
                Canvas.ForceUpdateCanvases();
                watch.Stop(); stepMs[frame] = watch.Elapsed.TotalMilliseconds;
                positions[frame] = main.Select(item => ((RectTransform)item.transform).anchoredPosition.y).ToArray();
                cardOffsets[frame] = card.anchoredPosition.y - cardOrigin.y;
                Require(positions[frame].All(y => Mathf.Abs(y - cardOffsets[frame]) < .01f),
                    "Schedule card and main rows do not move upward together.");
                if (completed > 0 && completedAt == 0) completedAt = frame / 60f;
                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                    Capture(canvas, directory, "exit-" + frame.ToString("D2"), 720, 1592);
            }
            var report = new { clickMs, clickBytes, newActs, compactStillVisible, clipping, speed, completedAt,
                completed, positions, cardOffsets, stepMs };
            File.WriteAllText(Path.Combine(directory, "motion-probe.json"),
                Newtonsoft.Json.JsonConvert.SerializeObject(report, Newtonsoft.Json.Formatting.Indented));
            var content = (RectTransform)sdArea.parent;
            var lastItem = (RectTransform)main[2].transform;
            var bottom = content.InverseTransformPoint(lastItem.TransformPoint(new Vector3(0, lastItem.rect.yMin))).y;
            Require(bottom >= content.rect.yMax - 44, "Tall-phone exit leaves the last row below the header.");
            transition.Reset();
            Require(card.anchoredPosition == cardOrigin && sdArea.gameObject.activeSelf,
                "Returning Home did not reset the schedule card and SD area.");
            Debug.Log("LOVEPLUS_MYROOM_MOTION_PROBE " + Newtonsoft.Json.JsonConvert.SerializeObject(report));
            Require(clipping && compactStillVisible == 0,
                "Phone exit must clip below the header and hide compact menus.");
            Require(newActs == 0, "First Home click synchronously loads exit animation documents.");
            Require(Mathf.Abs(completedAt - 14f / 60f) < .001f && completed == 1,
                "Home exit must retain the original fourteen 60Hz ticks and finish once.");
            // A conditionally absent secondary menu must remain absent after
            // cancellation; a retired transition must never deliver its callback.
            compact[1].gameObject.SetActive(false);
            var cancelledCallback = false;
            transition.Play(() => cancelledCallback = true, speed);
            Require(!transition.Play(() => { }, speed), "Repeated input restarted a running Home exit.");
            foreach (var animator in animators) animator.Advance(1f / 60f);
            transition.Reset();
            foreach (var animator in animators) animator.Advance(1);
            Require(!cancelledCallback && compact[0].gameObject.activeSelf && !compact[1].gameObject.activeSelf &&
                main.All(item => ((RectTransform)item.transform).anchoredPosition == Vector2.zero),
                "Cancelled Home exit published a stale callback or changed conditional menu visibility.");
            compact[1].gameObject.SetActive(true);
            var layout = content.GetComponent<LovePlusHomeMenuLayout>();
            foreach (var height in new[] { 426f, 530f, 650f })
                foreach (var skip in new[] { false, true })
                {
                    ((RectTransform)canvas.transform).sizeDelta = new Vector2(240, height);
                    layout.SetSkipMode(skip);
                    transition.Play(() => { }, speed);
                    foreach (var animator in animators) animator.Advance(1);
                    var edge = content.InverseTransformPoint(lastItem.TransformPoint(new Vector3(0, lastItem.rect.yMin))).y;
                    Require(edge >= content.rect.yMax - 44 &&
                        Mathf.Abs(card.anchoredPosition.y - cardOrigin.y - lastItem.anchoredPosition.y) < .01f,
                        "Exit travel/card synchronization failed at height=" + height + " skip=" + skip);
                    transition.Reset();
                }
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(240, 530);
            layout.SetSkipMode(false);
        }

        private static void CaptureModeBadges(string directory, Font font)
        {
            var root = new GameObject("Mode Badge Review", typeof(RectTransform), typeof(Canvas));
            var cameraObject = new GameObject("Mode Badge Camera", typeof(Camera));
            var target = new RenderTexture(680, 840, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(680, 840, TextureFormat.RGBA32, false);
            var previous = RenderTexture.active;
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            try
            {
                var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
                ((RectTransform)root.transform).sizeDelta = new Vector2(34, 42);
                canvas.scaleFactor = 20;
                var camera = cameraObject.GetComponent<Camera>(); camera.orthographic = true;
                camera.orthographicSize = 21; camera.transform.position = new Vector3(0, 0, -10);
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
                camera.targetTexture = target; camera.cullingMask = 1 << 29; canvas.worldCamera = camera;
                var badgeObject = new GameObject("Current Mode Badge", typeof(RectTransform));
                badgeObject.transform.SetParent(root.transform, false);
                ((RectTransform)badgeObject.transform).sizeDelta = new Vector2(30, 37);
                var badge = badgeObject.AddComponent<LovePlusHudBadgeGraphic>(); badge.InitializeFriend(font);
                LovePlusHighDefinitionUi.SetEnabled(true);
                foreach (var mode in new[] { "FRIEND", "SKIP", "RT", "MEMORY" })
                {
                    badge.SetModeLabel(mode);
                    foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 29;
                    Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 680, 840), 0, 0); pixels.Apply();
                    File.WriteAllBytes(Path.Combine(directory, "mode-" + mode.ToLowerInvariant() + ".png"), pixels.EncodeToPNG());
                }
            }
            finally
            {
                RenderTexture.active = previous; LovePlusHighDefinitionUi.SetEnabled(previousHd);
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(pixels); UnityEngine.Object.DestroyImmediate(target);
            }
        }

        private static void CaptureRefinement(LovePlusDemoBootstrap host, Canvas canvas, string directory,
            LovePlusIconMenuItem mail, LovePlusIconMenuItem phone)
        {
            var background = (Image)Call(host, "CreateRoomBackdrop", canvas.transform);
            background.transform.parent.SetAsFirstSibling();
            background.sprite = LovePlusResources.Load<Sprite>("LovePlusDemo/HighDefinition/Backgrounds/bg_0001_22");
            Require(background.sprite != null, "Missing room backdrop for preview.");
            background.rectTransform.localRotation = Quaternion.identity;
            canvas.scaleFactor = 3;
            Call(host, "ResizeRoomBackdrops");
            Call(host, "RefreshLoverUiClock", Get(host, "loverHomeHud"), new DateTime(2026, 11, 18, 19, 48, 0));
            ((Text)Get(host, "loverHomeActive")).text = "行动点数： <color=#359ED6>42</color>/42";
            var mailNotice = mail.GetComponent<LovePlusHomeMenuNotification>();
            var phoneNotice = phone.GetComponent<LovePlusHomeMenuNotification>();
            mailNotice.Attention = false; mailNotice.Attention = true;
            phoneNotice.Attention = false; phoneNotice.Attention = true;
            Capture(canvas, directory, "room-review", 720, 1592);
            // One whole blink with separate timings for each icon and its badge.
            for (var frame = 0; frame < 27; frame++)
            {
                Capture(canvas, directory, "attention-" + frame.ToString("D2"), 720, 1592);
                mailNotice.Advance(1f / 30f);
                phoneNotice.Advance(1f / 30f);
            }
        }

        private static void Capture(Canvas canvas, string directory, string name, int width, int height)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var target = new RenderTexture(width, height, 24);
            var cameraObject = new GameObject("Shared Home Capture", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>(); camera.orthographic = true;
            camera.orthographicSize = 530 * .5f; camera.transform.position = new Vector3(0, 0, -10);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.78f, .87f, .88f);
            camera.targetTexture = target; camera.cullingMask = 1 << 30;
            foreach (var child in canvas.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
            canvas.worldCamera = camera;
            var previous = RenderTexture.active;
            Texture2D image = null;
            try
            {
                Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                image = new Texture2D(width, height, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply();
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                if (image != null) UnityEngine.Object.DestroyImmediate(image);
                UnityEngine.Object.DestroyImmediate(cameraObject); UnityEngine.Object.DestroyImmediate(target);
            }
        }
        private static object Get(object target, string name) => target.GetType().GetField(name, Private).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Private).Invoke(target, args);
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
