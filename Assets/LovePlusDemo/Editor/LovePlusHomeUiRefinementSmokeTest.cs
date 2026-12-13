using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.IO;
using LovePlus.Scenario;
using LovePlus.UiAnimation;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusHomeUiRefinementSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static bool captureVisual;

        public static void RunVisualFromCommandLine()
        {
            captureVisual = true;
            RunFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            var owner = new GameObject("Home Refinement Fixture");
            owner.SetActive(false);
            var canvasObject = new GameObject("Home Refinement Canvas", typeof(Canvas));
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            try
            {
                var host = owner.AddComponent<LovePlusDemoBootstrap>();
                var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(240, 530);
                Set(host, "canvas", canvas);
                Set(host, "uiFont", LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                var safeArea = new GameObject("Safe Area", typeof(RectTransform));
                safeArea.transform.SetParent(canvas.transform, false);
                Set(host, "safeAreaRoot", (RectTransform)safeArea.transform);
                Call(host, "CreateLoverOriginalHome");
                Call(host, "RefreshLoverUiClock", Get(host, "loverHomeHud"), new DateTime(2026, 10, 28, 16, 19, 0));
                ((Text)Get(host, "loverHomeActive")).text = "行动点数： <color=#359ED6>6</color>/34";
                ((Button)Get(host, "loverSleepButton")).gameObject.SetActive(false);
                var root = (GameObject)Get(host, "loverHomeRoot");
                var failures = new List<string>();
                var badge = root.transform.Find("Original Top Bar/Season Badge").GetComponent<LovePlusHudBadgeGraphic>();
                foreach (var hd in new[] { false, true })
                {
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    for (var month = 1; month <= 12; month++)
                    {
                        badge.SetMonth(month);
                        var number = badge.transform.Find("Original Month Glyph").GetComponent<RectTransform>();
                        var unit = badge.transform.Find("Original Month Unit").GetComponent<RectTransform>();
                        var bounds = CombinedBounds(number, unit);
                        Check(Mathf.Abs(number.rect.height - 17.3f) < .01f,
                            "Month must shrink by 2.5 logical pixels: " + month, failures);
                        Check(bounds.center.sqrMagnitude < .0001f,
                            "Month and unit must be centered together: " + month, failures);
                    }
                }
                var panel = (LovePlusHomeActionPanel)Get(host, "loverHomeActionPanel");
                var card = (RectTransform)panel.transform;
                Check(Mathf.Abs(card.rect.width - 220) < .01f && Mathf.Abs(card.anchoredPosition.x) < .01f,
                    "Current action card must be four pixels narrower and centered.", failures);
                var artworkBounds = CombinedBounds(panel.transform.Find("Artwork/Action Icon").GetComponent<RectTransform>(),
                    panel.transform.Find("Artwork/Frame").GetComponent<RectTransform>());
                Check(Mathf.Abs(artworkBounds.width - 217) < .01f && Mathf.Abs(artworkBounds.center.x) < .01f,
                    "Visible action composition must shrink from 221 to 217 pixels and stay centered.", failures);
                var stripe = panel.transform.Find("Artwork/Message Stripe").GetComponent<RectTransform>();
                var heading = panel.transform.Find("Artwork/Remaining Time").GetComponent<Text>();
                Check(heading.alignment == TextAnchor.MiddleCenter && panel.Message.alignment == TextAnchor.MiddleCenter &&
                    Mathf.Abs(heading.rectTransform.anchoredPosition.x - stripe.anchoredPosition.x) < .01f &&
                    Mathf.Abs(panel.Message.rectTransform.anchoredPosition.x - stripe.anchoredPosition.x) < .01f,
                    "Both action rows must center on the message stripe.", failures);
                var lplus = (Button)Get(host, "loverHomeLplusButton");
                var size = ((RectTransform)lplus.transform).rect.size;
                var heart = lplus.transform.Find("Mode Icon").GetComponent<RectTransform>();
                var circle = lplus.transform.Find("Mode Badge").GetComponent<RectTransform>();
                Check(size == new Vector2(84, 40), "Lplus must shrink another 16px and grow 8px.", failures);
                Check(heart.rect.size == new Vector2(20, 20), "Heart must shrink by six pixels without resizing its badge.", failures);
                Check(circle.rect.size == new Vector2(44, 44), "Lplus badge must grow by another eight pixels.", failures);
                Check(circle.anchoredPosition == new Vector2(-32, 4) &&
                    lplus.GetComponent<RectTransform>().anchoredPosition == new Vector2(-58, -80),
                    "Move the button right by eight, and its badge left by three and up by two.", failures);
                var fill = circle.Find("White Fill");
                Check(fill != null && fill.GetComponent<Graphic>().color == Color.white,
                    "Lplus badge needs an opaque white inner disc.", failures);
                var caption = lplus.transform.Find("Label").GetComponent<Text>();
                Check(caption.font == LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular") &&
                    caption.color == (Color)new Color32(0x44, 0x44, 0x44, 0xFF),
                    "Lplus caption must use the Sans font and #444444.", failures);
                Check(caption.alignment == TextAnchor.MiddleLeft,
                    "Lplus caption must align left.", failures);
                var settings = caption.GetGenerationSettings(caption.rectTransform.rect.size);
                caption.cachedTextGenerator.Populate(caption.text, settings);
                var vertices = caption.cachedTextGenerator.verts.Take(Mathf.Max(0, caption.cachedTextGenerator.vertexCount - 4)).ToArray();
                var units = 1f / caption.pixelsPerUnit;
                var labelLeft = caption.rectTransform.anchoredPosition.x + (vertices.Min(x => x.position.x) + 2.5f) * units;
                var labelMiddle = caption.rectTransform.anchoredPosition.y +
                    ((vertices.Min(x => x.position.y) + vertices.Max(x => x.position.y)) * .5f - .5f) * units;
                Check(Mathf.Abs(labelLeft - (heart.anchoredPosition.x + heart.rect.width * .5f) - 10) < .05f,
                    "Caption ink must start 10px after the icon's right edge.", failures);
                Check(Mathf.Abs(labelMiddle - 2) < .05f,
                    "Caption ink must remain vertically centered on the button body.", failures);
                // The original 20x18 heart has one transparent row at the bottom.
                var heartInkMiddle = heart.anchoredPosition + new Vector2(0, .5f);
                Check((heartInkMiddle - circle.anchoredPosition).sqrMagnitude < .0001f,
                    "Heart ink must sit at the ring's actual center.", failures);
                VerifyAnimation(panel, failures);
                if (captureVisual) Capture(canvas, panel, badge);
                if (failures.Count > 0) throw new InvalidOperationException(string.Join("\n", failures.Distinct()));
                Debug.Log("LOVEPLUS_HOME_UI_REFINEMENT_OK: 12 months, 40 available action categories, preview animation parity, centered geometry");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previousHd);
                UnityEngine.Object.DestroyImmediate(canvasObject);
                UnityEngine.Object.DestroyImmediate(owner);
            }
        }

        private static void VerifyAnimation(LovePlusHomeActionPanel panel, List<string> failures)
        {
            var image = panel.transform.Find("Artwork/Action Icon").GetComponent<Image>();
            var player = image.GetComponent<LovePlusStoryScheduleIconPlayer>();
            Check(image is LovePlusHighDefinitionUiImage, "Home action animation must resolve registered HD schedule textures.", failures);
            for (var category = 0; category <= 40; category++)
            {
                // Category 1 is absent from the original selectable directories;
                // its mapped icon 39 has no source animation. Do not fabricate it
                // or count that missing resource as animation coverage.
                if (category == 1) continue;
                panel.Show("Action", category, "Remaining 01:12");
                var clock = (LovePlusUiAnimationClock)Get(player, "clock");
                Check(player.enabled && clock != null && clock.Playing && image.sprite != null,
                    "Home action animation is stopped or unavailable: " + category, failures);
            }
            var previewObject = new GameObject("Schedule Selected Preview", typeof(RectTransform), typeof(Image));
            try
            {
                var previewImage = previewObject.GetComponent<Image>();
                var preview = previewObject.AddComponent<LovePlusStoryScheduleIconPlayer>();
                preview.Initialize(previewImage);
                foreach (var category in new[] { 0, 8, 12 })
                {
                    panel.Show("Action", category, "Remaining 01:12");
                    preview.Show(new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal,
                        new LovePlusScheduleAction((byte)category)), true);
                    var homeClock = (LovePlusUiAnimationClock)Get(player, "clock");
                    var previewClock = (LovePlusUiAnimationClock)Get(preview, "clock");
                    if (homeClock == null || previewClock == null) continue;
                    var frames = new HashSet<Sprite>();
                    for (var step = 0; step < 24; step++)
                    {
                        homeClock.Advance(.1f);
                        previewClock.Advance(.1f);
                        Call(player, "ApplyFrame");
                        Call(preview, "ApplyFrame");
                        frames.Add(image.sprite);
                        Check(image.sprite == previewImage.sprite && Mathf.Abs(homeClock.Frame - previewClock.Frame) < .01f,
                            "Home and selected schedule preview diverged: " + category, failures);
                        var beforeRefresh = homeClock.Frame;
                        panel.Show("Action", category, "Remaining 01:11");
                        Check(Mathf.Abs(homeClock.Frame - beforeRefresh) < .01f,
                            "Refreshing current action restarted its animation.", failures);
                    }
                    Check(frames.Count > 1, "Icon did not change actual original frames: " + category, failures);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(previewObject); }
        }

        private static void Capture(Canvas canvas, LovePlusHomeActionPanel panel, LovePlusHudBadgeGraphic badge)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Visual verification needs an available graphics device.");
            var cameraObject = new GameObject("Refinement Camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            var previous = RenderTexture.active;
            try
            {
                camera.orthographic = true;
                camera.transform.position = new Vector3(0, 0, -10);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.77f, .85f, .85f);
                badge.SetMonth(10);
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                foreach (var height in new[] { 1280, 1592 })
                foreach (var hd in new[] { false, true })
                {
                    const int width = 720;
                    var logicalHeight = 240f * height / width;
                    ((RectTransform)canvas.transform).sizeDelta = new Vector2(240, logicalHeight);
                    camera.orthographicSize = logicalHeight / 2;
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    foreach (var category in new[] { 0, 8, 12 })
                    {
                        panel.Show(category == 0 ? text.Resolve(0xb200, 0x13) : text.Resolve(0x500, category), category,
                            category == 0 ? null : "剩余时间 01:42");
                        var player = panel.GetComponentInChildren<LovePlusStoryScheduleIconPlayer>();
                        var clock = (LovePlusUiAnimationClock)Get(player, "clock");
                        clock.Restart();
                        foreach (var frame in new[] { 0, 36 })
                        {
                            clock.Seek(frame);
                            Call(player, "ApplyFrame");
                            Canvas.ForceUpdateCanvases();
                            var target = RenderTexture.GetTemporary(width, height, 24);
                            var png = new Texture2D(width, height, TextureFormat.RGB24, false);
                            try
                            {
                                camera.targetTexture = target;
                                camera.Render();
                                RenderTexture.active = target;
                                png.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                                png.Apply();
                                Directory.CreateDirectory("Builds/tmp/v12-home-round3/visual");
                                File.WriteAllBytes($"Builds/tmp/v12-home-round3/visual/{height}-{(hd ? "hd" : "original")}-{category}-{frame}.png", png.EncodeToPNG());
                            }
                            finally
                            {
                                camera.targetTexture = null;
                                RenderTexture.active = previous;
                                UnityEngine.Object.DestroyImmediate(png);
                                RenderTexture.ReleaseTemporary(target);
                            }
                        }
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        private static Rect CombinedBounds(RectTransform left, RectTransform right)
        {
            var min = Vector2.Min(left.anchoredPosition + left.rect.min, right.anchoredPosition + right.rect.min);
            var max = Vector2.Max(left.anchoredPosition + left.rect.max, right.anchoredPosition + right.rect.max);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static void Check(bool value, string message, List<string> failures) { if (!value) failures.Add(message); }
        private static object Get(object host, string field) => host.GetType().GetField(field, Private).GetValue(host);
        private static void Set(object host, string field, object value) => host.GetType().GetField(field, Private).SetValue(host, value);
        private static object Call(object host, string method, params object[] args) => host.GetType().GetMethod(method, Private).Invoke(host, args);
    }
}
