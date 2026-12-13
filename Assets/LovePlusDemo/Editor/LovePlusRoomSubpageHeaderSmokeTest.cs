using System;
using System.Collections.Generic;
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
    public static class LovePlusRoomSubpageHeaderSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly string[] Pages = { "日程", "电话", "日历", "地图", "相册", "游戏", "WEB" };
        private static readonly List<string> Failures = new List<string>();
        private static string output;

        public static void RunFromCommandLine()
        {
            output = Path.GetFullPath("build/room-subpage-headers/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            try
            {
                Verify();
                File.WriteAllText(Path.Combine(output, "result.txt"), string.Join("\n", Failures));
                if (Failures.Count > 0) throw new InvalidOperationException(string.Join("\n", Failures));
                Debug.Log("LOVEPLUS_ROOM_SUBPAGE_HEADER_OK: " + output);
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(output, "result.txt"), error.ToString());
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        private static void Verify()
        {
            Failures.Clear();
            var holder = new GameObject("Subpage header fixture");
            holder.SetActive(false);
            var canvasObject = new GameObject("Subpage header canvas", typeof(Canvas));
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                var canvasRect = (RectTransform)canvas.transform;
                var safe = Rect("Simulated safe area", canvas.transform);
                Set(host, "canvas", canvas);
                Set(host, "safeAreaRoot", safe);
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
                Set(host, "uiFont", font);
                foreach (var height in new[] { 1280, 1592 })
                foreach (var hd in new[] { false, true, false })
                {
                    canvasRect.sizeDelta = new Vector2(240, 240f * height / 720);
                    ApplyNotch(safe);
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    foreach (var page in Pages)
                    {
                        Call(host, "EnsureLoverRoomShell", page);
                        var header = Get<GameObject>(host, "loverRoomPageHeader");
                        // Reproduce the actual 90px top inset from the supplied
                        // phone captures whenever an ancestor consumes safe area.
                        var owner = header.transform.parent.GetComponent<LovePlusSafeArea>();
                        if (owner != null) ApplyNotch((RectTransform)owner.transform);
                        Canvas.ForceUpdateCanvases();
                        var icon = Get<Image>(host, "loverRoomPageIcon");
                        var expected = page == "日程" || page == "电话" ? 32f : page == "地图" ? 44f : 40f;
                        var padding = new Vector2(page == "游戏" ? 0 : 2, page == "WEB" ? 0 : -2);
                        var label = page + "/" + height + "/" + hd;
                        Check(Mathf.Abs(Top((RectTransform)header.transform) - Top(canvasRect)) < .01f,
                            label + ": header does not touch the viewport top");
                        Check(icon.rectTransform.anchorMin == Vector2.up && icon.rectTransform.anchorMax == Vector2.up &&
                            icon.rectTransform.pivot == Vector2.up && icon.rectTransform.anchoredPosition == padding,
                            label + ": icon needs its page-specific top-left padding");
                        Check(icon.rectTransform.sizeDelta == new Vector2(expected, expected), label + ": wrong icon size");
                        Check(icon.preserveAspect && icon.sprite != null, label + ": original aspect/source missing");
                        if (hd || height == 1280) Capture(canvas, height, page + "-" + (hd ? "hd" : "original"));
                    }
                    VerifyLegacyMyData(host, canvasRect);
                    Call(host, "EnsureLoverRoomShell", (object)null);
                    VerifyMail(canvasRect, font, height, hd);
                }
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previousHd);
                UnityEngine.Object.DestroyImmediate(canvasObject);
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        private static void VerifyLegacyMyData(LovePlusDemoBootstrap host, RectTransform canvas)
        {
            Call(host, "EnsureLoverRoomShell", "我的数据");
            var icon = Get<Image>(host, "loverRoomPageIcon").rectTransform;
            Check(icon.sizeDelta == new Vector2(40, 40) && icon.anchoredPosition == new Vector2(-103, -6),
                "My Data variant must retain its existing icon layout");
            var parent = Get<GameObject>(host, "loverRoomPageHeader").transform.parent;
            Check(parent.GetComponent<LovePlusSafeArea>() != null, "My Data variant must retain its safe-area owner");
        }

        private static void VerifyMail(RectTransform parent, Font font, int height, bool hd)
        {
            var root = Rect("Mail header fixture", parent);
            var savePath = Path.Combine(output, "mail-saves");
            try
            {
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(savePath));
                var mail = root.gameObject.AddComponent<LovePlusFriendMailUi>();
                mail.Initialize(session, font, _ => { }, () => { });
                mail.ShowMenu();
                Canvas.ForceUpdateCanvases();
                var icon = root.GetComponentsInChildren<RawImage>().Single(item => item.name == "Header Icon");
                var label = "Mail/" + height + "/" + hd;
                Check(icon.rectTransform.sizeDelta == new Vector2(34, 27.2f), label + ": mail icon must shrink proportionally by 2px width");
                Check(icon.rectTransform.anchoredPosition == new Vector2(2, -2) && icon.rectTransform.pivot == Vector2.up,
                    label + ": mail icon padding");
                var backing = root.GetComponentsInChildren<Image>().Single(item => item.name == "Header White");
                Check(Mathf.Abs(Top(backing.rectTransform) - Top(parent)) < .01f, label + ": existing mail header top changed");
                Capture(parent.GetComponent<Canvas>(), height, "邮件-" + (hd ? "hd" : "original"));
            }
            finally { UnityEngine.Object.DestroyImmediate(root.gameObject); }
        }

        private static void Capture(Canvas canvas, int height, string name)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var cameraObject = new GameObject("Header capture", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            var target = new RenderTexture(720, height, 24);
            var previous = RenderTexture.active;
            try
            {
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = 240f * height / 720 * .5f;
                camera.transform.position = new Vector3(0, 0, -10);
                camera.backgroundColor = new Color(.5f, .62f, .62f);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.targetTexture = target;
                canvas.worldCamera = camera;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                var texture = new Texture2D(720, 240, TextureFormat.RGBA32, false);
                texture.ReadPixels(new Rect(0, height - 240, 720, 240), 0, 0);
                texture.Apply();
                File.WriteAllBytes(Path.Combine(output, name + "-" + height + ".png"), texture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(texture);
            }
            finally
            {
                RenderTexture.active = previous;
                canvas.worldCamera = null;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var value = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            value.SetParent(parent, false);
            value.anchorMin = Vector2.zero; value.anchorMax = Vector2.one;
            value.offsetMin = value.offsetMax = Vector2.zero;
            return value;
        }
        private static void ApplyNotch(RectTransform rect)
        {
            LovePlusSafeArea.CalculateAnchors(new Rect(0, 0, 1216, 2598), 1216, 2688, out var min, out var max);
            rect.anchorMin = min; rect.anchorMax = max; rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        private static float Top(RectTransform rect) { var corners = new Vector3[4]; rect.GetWorldCorners(corners); return corners[1].y; }
        private static void Check(bool valid, string failure) { if (!valid) Failures.Add(failure); }
        private static T Get<T>(object host, string name) => (T)host.GetType().GetField(name, Private).GetValue(host);
        private static void Set(object host, string name, object value) => host.GetType().GetField(name, Private).SetValue(host, value);
        private static object Call(object host, string name, params object[] args) => host.GetType().GetMethod(name, Private).Invoke(host, args);
    }
}
