using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Actual answerphone UI builder with explicit display data; never opens a player save.</summary>
    public static class LovePlusAnswerphoneUiCapture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        // Requires graphics. This entry exits itself; do not use -nographics or -quit.
        public static void RunFromCommandLine()
        {
            GameObject holder = null, canvasRoot = null, cameraRoot = null;
            var output = Path.GetFullPath("build/answerphone-ui-20261111");
            Directory.CreateDirectory(output);
            var code = 0;
            try
            {
                if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                    throw new InvalidOperationException("Answerphone UI capture requires graphics.");
                holder = new GameObject("Answerphone UI builder");
                holder.SetActive(false);
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(host, value);
                object Call(string name, params object[] args) => typeof(LovePlusDemoBootstrap).GetMethod(name, Private).Invoke(host, args);

                canvasRoot = new GameObject("Answerphone UI preview", typeof(RectTransform), typeof(Canvas));
                var canvas = canvasRoot.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                var canvasRect = (RectTransform)canvas.transform;
                canvasRect.sizeDelta = new Vector2(240, 426);
                var safe = Rect("Safe Area", canvas.transform, canvasRect.sizeDelta);
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
                Require(font != null, "Preview font is unavailable.");
                Set("canvas", canvas); Set("safeAreaRoot", safe); Set("uiFont", font);
                // Use the production room shell and backdrop geometry. This is
                // a visual fixture, not a simulated Home or telephone transaction.
                Call("EnsureLoverRoomShell", "电话");
                var background = (Image)typeof(LovePlusDemoBootstrap).GetField("loverRoomBackdrop", Private).GetValue(host);
                background.sprite = LovePlusResources.Load<Sprite>(LovePlusFriendModeHomeRoomResolver.ResourceDirectory + "/bg_0000_20");
                Require(background.sprite != null, "Preview room background is unavailable.");
                Call("ResizeRoomBackdrops");

                var page = Rect("Answerphone preview page", safe, canvasRect.sizeDelta);
                var clicks = 0;
                var received = new DateTime(2026, 11, 11, 8, 12, 0);
                var panel = (LovePlusWindowFrame)Call("CreateLoverAnswerphonePanel", page, received, (Action)(() => clicks++));
                var button = panel.GetComponentInChildren<LovePlusTexturedButton>();
                Require(panel.rectTransform.sizeDelta == new Vector2(220, 148), "Panel lost TelephonePlus reference dimensions.");
                Require(panel.transform.Find("Title").GetComponent<Text>().text == "最新的来电", "Title mismatch.");
                var clockText = panel.transform.Find("Received At").GetComponent<Text>();
                Require(clockText.text == "11月11日  AM 08:12" && clockText.alignment == TextAnchor.MiddleCenter &&
                    clockText.fontSize == 14 && panel.transform.Find("Title").GetComponent<Text>().fontSize == 14 &&
                    button.Label.fontSize == 12, "Saved clock line, centering or reduced font sizes mismatch.");
                Require(panel.GetComponentsInChildren<RawImage>(true).Length == 0 &&
                    panel.GetComponentsInChildren<Text>().Length == 3, "Panel has baked title/date/button text.");
                Require(button.Label.text == "播放电话留言" && button.GetComponentInChildren<LovePlusPlayTriangleGraphic>() != null,
                    "Shared textured button or composed icon is missing.");
                Require(!button.GetComponentInChildren<LovePlusPlayTriangleGraphic>().raycastTarget,
                    "Play icon intercepts pointer input.");
                button.onClick.Invoke(); Require(clicks == 1, "Shared play button did not invoke its action exactly once.");
                button.interactable = false; button.onClick.Invoke();
                Require(clicks == 1, "Disabled play button invoked its action."); button.interactable = true;
                var backClicks = 0;
                var back = (Button)Call("CreateScheduleFooterButton", page, "Back Button", false, (Action)(() => backClicks++));
                Require(back is LovePlusTexturedButton && back.GetComponent<LovePlusArcButtonGraphic>() != null,
                    "Return button bypassed the shared arced component.");
                back.onClick.Invoke(); Require(backClicks == 1, "Return action mismatch.");

                cameraRoot = new GameObject("Answerphone UI camera", typeof(Camera));
                var camera = cameraRoot.GetComponent<Camera>();
                camera.enabled = false; camera.orthographic = true;
                camera.transform.position = new Vector3(0, 0, -10);
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.white;
                camera.cullingMask = 1 << 31;
                Capture(camera, canvas, 960, 672, 168, Path.Combine(output, "answerphone-panel.png"));
                button.Selected = true;
                Capture(camera, canvas, 960, 672, 168, Path.Combine(output, "answerphone-panel-pressed.png"));
                button.Selected = false;
                Capture(camera, canvas, 720, 1278, 426, Path.Combine(output, "answerphone-page.png"));
                canvasRect.sizeDelta = safe.sizeDelta = page.sizeDelta = new Vector2(240, 530);
                Call("ResizeRoomBackdrops");
                Capture(camera, canvas, 720, 1590, 530, Path.Combine(output, "answerphone-page-tall.png"));

                foreach (var sample in new[] { new DateTime(2026, 1, 2, 0, 0, 0), new DateTime(2026, 1, 2, 12, 0, 0), new DateTime(2026, 1, 2, 23, 7, 0) })
                {
                    var fixture = Rect("Clock fixture", safe, new Vector2(240, 320));
                    var value = (LovePlusWindowFrame)Call("CreateLoverAnswerphonePanel", fixture, sample, (Action)null);
                    var expected = sample.Hour == 0 ? "AM 00:00" : sample.Hour == 12 ? "PM 00:00" : "PM 11:07";
                    Require(value.transform.Find("Received At").GetComponent<Text>().text == "01月02日  " + expected,
                        "Original 12-hour mapping changed.");
                    UnityEngine.Object.DestroyImmediate(fixture.gameObject);
                }
                var missing = Rect("Unknown clock fixture", safe, new Vector2(240, 320));
                var unknown = (LovePlusWindowFrame)Call("CreateLoverAnswerphonePanel", missing, null, (Action)null);
                Require(unknown.transform.Find("Received At") == null, "Unknown saved clock was fabricated.");
                UnityEngine.Object.DestroyImmediate(missing.gameObject);
                File.WriteAllText(Path.Combine(output, "report.json"),
                    "{\"passed\":true,\"scope\":\"actual page UI builder, explicit clock fixture, common components, no save or device access\",\"sharedComponentsUnchanged\":true,\"clock\":\"2026-11-11T08:12:00\"}");
                Debug.Log("LOVEPLUS_ANSWERPHONE_UI_CAPTURE_OK: " + output);
            }
            catch (Exception error) { code = 1; Debug.LogException(error); }
            finally
            {
                if (holder != null) UnityEngine.Object.DestroyImmediate(holder);
                if (canvasRoot != null) UnityEngine.Object.DestroyImmediate(canvasRoot);
                if (cameraRoot != null) UnityEngine.Object.DestroyImmediate(cameraRoot);
            }
            EditorApplication.Exit(code);
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.sizeDelta = size; return rect;
        }

        private static void Capture(Camera camera, Canvas canvas, int width, int height, float logicalHeight, string path)
        {
            var objects = canvas.GetComponentsInChildren<Transform>(true);
            var layers = objects.Select(item => item.gameObject.layer).ToArray();
            var target = new RenderTexture(width, height, 24);
            var previous = RenderTexture.active;
            var pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                foreach (var item in objects) item.gameObject.layer = 31;
                // Match the pixel density of the production screen-space
                // canvas so dynamic font glyphs are not magnified from 1x.
                canvas.scaleFactor = width / 240f;
                Canvas.ForceUpdateCanvases();
                camera.orthographicSize = logicalHeight / 2; camera.targetTexture = target;
                camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                File.WriteAllBytes(path, pixels.EncodeToPNG());
            }
            finally
            {
                for (var i = 0; i < objects.Length; i++) if (objects[i] != null) objects[i].gameObject.layer = layers[i];
                RenderTexture.active = previous; camera.targetTexture = null; target.Release();
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
