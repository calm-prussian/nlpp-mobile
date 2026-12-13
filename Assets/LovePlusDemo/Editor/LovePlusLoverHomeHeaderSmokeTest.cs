using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Builds the production Home hierarchy without loading a player's save.</summary>
    public static class LovePlusLoverHomeHeaderSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly Type HostType = typeof(LovePlusDemoBootstrap);

        public static void RunFromCommandLine()
        {
            try
            {
                Verify();
                Debug.Log("LOVEPLUS_LOVER_HOME_HEADER_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void Verify()
        {
            var holder = new GameObject("Home Header Fixture");
            holder.SetActive(false);
            var canvasObject = new GameObject("Home Header Canvas", typeof(Canvas));
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(240, 240f * 1592 / 720);
                Set(host, "canvas", canvas);
                Set(host, "uiFont", LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                var safeArea = new GameObject("Fixture Safe Area", typeof(RectTransform));
                safeArea.transform.SetParent(canvas.transform, false);
                Set(host, "safeAreaRoot", (RectTransform)safeArea.transform);
                Call(host, "CreateLoverOriginalHome");
                Call(host, "EnsureLoverRoomShell", new object[] { null });
                var root = (GameObject)Get(host, "loverHomeRoot");
                var backdrop = ((GameObject)Get(host, "loverRoomShellRoot")).GetComponentsInChildren<Image>()
                    .First(x => x.name == "Room Background (rotated source)");
                backdrop.sprite = LovePlus.Content.LovePlusResources.Load<Sprite>("LovePlusDemo/Backgrounds/Recovered/Package_00000/bg_0000_00");
                backdrop.rectTransform.sizeDelta = new Vector2(600, 240);
                var hud = Get(host, "loverHomeHud");
                var date = (Text)Get(host, "loverHomeDate");
                Call(host, "RefreshLoverUiClock", hud, new DateTime(2026, 10, 25, 0, 6, 0));
                var active = (string)HostType.GetMethod("FormatLoverHomeActive", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { 6, 34 });
                ((Text)Get(host, "loverHomeActive")).text = active;
                var panel = (LovePlusHomeActionPanel)Get(host, "loverHomeActionPanel");
                panel.Show("日程未输入", 0);
                Capture(canvas, 1592, "header-current");
                var failures = new List<string>();
                var timeText = root.transform.Find("Original Top Bar/Scenario Time").GetComponent<Text>();
                VerifyRoundTwo(host, root, date, timeText, failures);
                Check(date.text == "25日（<color=#E86F78>日</color>）" && timeText.text == "AM 00:06",
                    "Date row must split left day/red weekday and right AM/padded clock time.", failures);
                Check(date.alignment == TextAnchor.MiddleLeft && timeText.alignment == TextAnchor.MiddleRight,
                    "Date must align left and time must align right.", failures);
                Check(root.transform.Find("Original Top Bar/Scene Caption").GetComponent<Text>().text == "自　宅",
                    "Clock must not overwrite the location caption.", failures);
                Check(root.transform.Find("Lover Myroom Content/Lover Main Menu/Current Action Panel") != null,
                    "Home must construct the original two-row current-action panel.", failures);
                var lplus = (Button)Get(host, "loverHomeLplusButton");
                Check(lplus.transform.Find("Mode Icon") != null, "Lplus button must contain its heart badge.", failures);
                Check(root.transform.Find("Active Footer/Status Plus Animation") != null,
                    "Active footer must include the original plus decoration.", failures);
                Check(active == "行动点数： <color=#359ED6>6</color>/34", "Only the current Active value must be blue.", failures);
                foreach (var sample in new[] { new DateTime(2026, 10, 25, 12, 4, 0), new DateTime(2026, 10, 25, 23, 7, 0) })
                {
                    Call(host, "RefreshLoverUiClock", hud, sample);
                    Check(timeText.text == (sample.Hour == 12 ? "PM 00:04" : "PM 11:07"), "Noon/evening clock format failed.", failures);
                }
                var caption = root.transform.Find("Original Top Bar/Scene Caption").GetComponent<Text>();
                Check(caption.text == "自　宅", "Clock refresh changed location.", failures);
                var icon = panel.transform.Find("Artwork/Action Icon").GetComponent<Image>();
                foreach (var hd in new[] { false, true, false, true })
                {
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    foreach (var height in new[] { 1280, 1592 })
                    {
                        panel.Show("日程未输入", 0);
                        Capture(canvas, height, "notice-" + (hd ? "hd" : "original"));
                        Check(panel.Message.text == "日程未输入", "HD switch changed the notice.", failures);
                        panel.Show("文科", 8, "剩余时间 01:12");
                        Capture(canvas, height, "action-" + (hd ? "hd" : "original"));
                        Check(panel.Message.text == "文科", "HD switch changed the current action.", failures);
                        Check(icon.sprite != null, "Current-action artwork is missing.", failures);
                    }
                }
                panel.Hide();
                panel.Feedback.text = "进度未能保存，请检查存储空间后重新进入。";
                typeof(LovePlusHomeActionPanel).GetMethod("LateUpdate", Private).Invoke(panel, null);
                Check(panel.Feedback.gameObject.activeSelf, "Night/hidden card swallowed Home error feedback.", failures);
                panel.Show("很长的日程提示文字用于检查缩放与布局", 0);
                Capture(canvas, 1280, "long-notice-hd");
                var sourceIcon = panel.GetComponentsInChildren<LovePlusHighDefinitionUiImage>()
                    .Single(x => x.name == "Frame");
                var replacement = LovePlusHighDefinitionUi.Resolve(sourceIcon.sprite.texture);
                Check(replacement != null, "Home panel HD frame mapping did not resolve.", failures);
                if (replacement != null)
                {
                    var path = replacement.highDefinition;
                    var texture = replacement.Texture;
                    try
                    {
                        replacement.highDefinition = "LovePlusDemo/HighDefinition/UI/MissingHomeFixture";
                        replacement.Texture = null;
                        Check(sourceIcon.mainTexture == sourceIcon.sprite.texture,
                            "Missing Home HD texture did not fall back to the original.", failures);
                    }
                    finally { replacement.highDefinition = path; replacement.Texture = texture; }
                }
                LovePlus.Scenario.Editor.HomeSdRulesSmokeTest.RunFromCommandLine();
                LovePlusHighDefinitionUiSmokeTest.RunAll();
                if (failures.Count != 0) throw new InvalidOperationException(string.Join("\n", failures));
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previousHd);
                UnityEngine.Object.DestroyImmediate(canvasObject);
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        private static void Capture(Canvas canvas, int height, string name)
        {
            const int width = 720;
            var logicalHeight = 240f * height / width;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(240f, logicalHeight);
            Canvas.ForceUpdateCanvases();
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var cameraObject = new GameObject("Home Header Camera", typeof(Camera));
            var target = new RenderTexture(width, height, 24);
            var previous = RenderTexture.active;
            Texture2D png = null;
            try
            {
                var camera = cameraObject.GetComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = logicalHeight / 2;
                camera.transform.position = new Vector3(0, 0, -10);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.gray;
                camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                png = new Texture2D(width, height, TextureFormat.RGB24, false);
                png.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                png.Apply();
                Directory.CreateDirectory("Builds/tmp/v12-home-fix");
                File.WriteAllBytes("Builds/tmp/v12-home-fix/" + name + "-" + height + ".png", png.EncodeToPNG());
                File.WriteAllText("Builds/tmp/v12-home-fix/" + name + "-" + height + "-geometry.json",
                    Newtonsoft.Json.JsonConvert.SerializeObject(canvas.GetComponentsInChildren<Image>()
                        .Select(x => new { x.name, parent = x.transform.parent.name, sprite = x.sprite?.name,
                            size = x.rectTransform.rect.size.ToString(), position = x.rectTransform.position.ToString(), color = x.color.ToString() }),
                        Newtonsoft.Json.Formatting.Indented));
            }
            finally
            {
                RenderTexture.active = previous;
                if (png != null) UnityEngine.Object.DestroyImmediate(png);
                cameraObject.GetComponent<Camera>().targetTexture = null;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        private static void VerifyRoundTwo(LovePlusDemoBootstrap host, GameObject root, Text date, Text timeText, List<string> failures)
        {
            Check(date.text == "25日（<color=#E86F78>日</color>）" && timeText.text == "AM 00:06",
                "Date needs 日 and original parentheses; time needs right-side AM/PM clock.", failures);
            Check(date.rectTransform.anchoredPosition.x - date.rectTransform.sizeDelta.x / 2 <= -67,
                "Date must sit next to the month ring.", failures);
            Check(timeText.rectTransform.anchoredPosition.x + timeText.rectTransform.sizeDelta.x / 2 >= 80,
                "Time must sit next to the right RT badge.", failures);
            var badge = root.transform.Find("Original Top Bar/Season Badge");
            Check(badge.Find("Original Month Unit") != null, "Month unit 月 is missing.", failures);
            Check(badge.Find("Original Month Glyph").GetComponent<LovePlusHighDefinitionUiImage>() != null,
                "Month glyph bypasses the shared HD image component.", failures);
            var mode = root.transform.Find("Original Top Bar/Mode Friend Icon/Original RT Icon");
            Check(mode != null && mode.GetComponent<LovePlusHighDefinitionUiImage>() != null,
                "RT icon bypasses shared HD replacement.", failures);
            var bars = root.GetComponentsInChildren<Transform>(true).Where(x =>
                x.name == "Room Bar main_btn00" || x.name == "Room Bar main_btn01" || x.name == "Room Bar main_btn02")
                .OrderByDescending(x => x.position.y).ToArray();
            var spacing = (float)HostType.GetField("MyroomMainBarSpacing", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
            Check(bars.Length == 3 && Mathf.Abs(bars[0].position.y - bars[1].position.y - spacing) < .01f &&
                Mathf.Abs(bars[1].position.y - bars[2].position.y - spacing) < .01f,
                "Lover menu spacing differs from Friend mode.", failures);
            var lplus = (Button)Get(host, "loverHomeLplusButton");
            Check(lplus.transform.Find("Base").GetComponent<Image>().sprite.name == "main_flame_RGBA4",
                "Lplus does not reuse the main menu's native shadow surface.", failures);
            var footer = root.transform.Find("Active Footer");
            var animation = footer.Find("Status Plus Animation");
            Check(animation != null && animation.GetComponent<LovePlusSpriteFrameAnimation>() != null,
                "Lover footer does not share the Friend animation.", failures);
            var backing = footer.Find("Status Opaque Backing");
            Check(backing != null && Mathf.Abs(backing.GetComponent<Image>().color.a - .20f) < .001f,
                "Lover footer backing opacity differs from Friend mode.", failures);
            var area = root.transform.Find("Lover Myroom Content/Lover SD Activity Area") as RectTransform;
            Check(area != null && area.rect.width >= 239 && area.rect.height >= 70,
                "SD needs the full-width space above the current-action panel.", failures);
            var seasonBadge = badge.GetComponent<LovePlusHudBadgeGraphic>();
            for (var month = 1; month <= 12; month++)
            {
                seasonBadge.SetMonth(month);
                var number = badge.Find("Original Month Glyph").GetComponent<LovePlusHighDefinitionUiImage>();
                var unit = badge.Find("Original Month Unit").GetComponent<LovePlusHighDefinitionUiImage>();
                Check(number.sprite.name == "main_left_tex_month" + month && unit.sprite.name == "main_left_marutuki_mounth",
                    "Incorrect original month identity: " + month, failures);
                LovePlusHighDefinitionUi.SetEnabled(true);
                Check(number.mainTexture != number.sprite.texture && unit.mainTexture != unit.sprite.texture,
                    "Month is not HD: " + month, failures);
                LovePlusHighDefinitionUi.SetEnabled(false);
                Check(number.mainTexture == number.sprite.texture && unit.mainTexture == unit.sprite.texture,
                    "Month original fallback failed: " + month, failures);
            }
            seasonBadge.SetMonth(10);
            LovePlusHighDefinitionUi.SetEnabled(true);
        }

        private static void Check(bool value, string message, List<string> failures) { if (!value) failures.Add(message); }
        private static object Get(object host, string field) => HostType.GetField(field, Private).GetValue(host);
        private static void Set(object host, string field, object value) => HostType.GetField(field, Private).SetValue(host, value);
        private static object Call(object host, string method, params object[] values) => HostType.GetMethod(method, Private).Invoke(host, values);
    }
}
