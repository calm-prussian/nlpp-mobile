using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusChoiceButtonSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_CHOICE_UI_OUTPUT") ??
                "build/choice-component-20261123");
            Directory.CreateDirectory(output);
            var root = new GameObject("Choice Verification Canvas", typeof(RectTransform), typeof(Canvas));
            var cameraObject = new GameObject("Choice Verification Camera", typeof(Camera));
            var events = new GameObject("Choice Verification Events", typeof(EventSystem));
            var previousTarget = RenderTexture.active;
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            var previousFonts = new LovePlusGameSettingsState {
                InterfaceFontId = LovePlusFonts.SelectedId(LovePlusFontRole.Interface),
                StoryFontId = LovePlusFonts.SelectedId(LovePlusFontRole.Story) };
            try
            {
                var canvas = root.GetComponent<Canvas>();
                var camera = cameraObject.GetComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.cullingMask = 1 << 30;
                camera.backgroundColor = new Color32(82, 103, 108, 255);
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                canvas.scaleFactor = 3;
                var font = LovePlusFonts.Current(LovePlusFontRole.Story);
                Verify(root.transform, font, events.GetComponent<EventSystem>());

                foreach (var height in new[] { 1280, 1600 })
                {
                    ((RectTransform)root.transform).sizeDelta = new Vector2(240, height / 3f);
                    var fixture = new GameObject("Choice Fixture", typeof(RectTransform));
                    fixture.transform.SetParent(root.transform, false);
                    try
                    {
                        BuildSamples(fixture.transform, font);
                        Capture(720, height, "choice-buttons-720x" + height);
                        LovePlusHighDefinitionUi.SetEnabled(!previousHd);
                        Capture(720, height, "choice-buttons-hd-toggle-720x" + height);
                        LovePlusHighDefinitionUi.SetEnabled(previousHd);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(fixture); }
                }

                ((RectTransform)root.transform).sizeDelta = new Vector2(480, 360);
                var comparison = new GameObject("Choice Comparison", typeof(RectTransform));
                comparison.transform.SetParent(root.transform, false);
                Label(comparison.transform, "宽松型", new Vector2(-120, 151), 16);
                Label(comparison.transform, "紧凑型", new Vector2(120, 151), 16);
                foreach (var style in new[] { LovePlusChoiceStyle.Spacious, LovePlusChoiceStyle.Compact })
                for (var i = 0; i < 4; i++)
                {
                    var text = new[] { "咱也一起去不行吗？", "按住时的反馈", "当前选中项", "当前不可选择" }[i];
                    var item = LovePlusChoiceButton.Create(comparison.transform, font, style + " " + i, text,
                        new Vector2(style == LovePlusChoiceStyle.Spacious ? -120 : 120, 99 - i * 74), number: i + 1,
                        style: style, size: new Vector2(216, style == LovePlusChoiceStyle.Spacious ? 50 : 30));
                    if (i == 1) item.OnPointerDown(new PointerEventData(events.GetComponent<EventSystem>()) { button = PointerEventData.InputButton.Left });
                    if (i == 2) item.Selected = true;
                    if (i == 3) item.interactable = false;
                }
                Capture(1440, 1080, "choice-buttons-comparison");
                UnityEngine.Object.DestroyImmediate(comparison);
                ((RectTransform)root.transform).sizeDelta = new Vector2(240, 1280f / 3);
                var stress = new GameObject("Choice Typography", typeof(RectTransform));
                stress.transform.SetParent(root.transform, false);
                try
                {
                    Label(stress.transform, "换行、窄行与自定义字号", new Vector2(0, 145), 15);
                    foreach (var style in new[] { LovePlusChoiceStyle.Spacious, LovePlusChoiceStyle.Compact })
                    {
                        LovePlusChoiceButton.Create(stress.transform, font, "Multiline " + style, "好吧，\n不过下次我来请",
                            new Vector2(0, style == LovePlusChoiceStyle.Spacious ? 80 : 0), number: 12,
                            style: style, size: new Vector2(186, 52), fontSize: 13, autoFit: false);
                    }
                    Capture(720, 1280, "choice-buttons-multiline");
                    foreach (var item in stress.GetComponentsInChildren<LovePlusChoiceButton>())
                        Require(item.Label.cachedTextGenerator.lineCount >= 2 && item.Label.cachedTextGenerator.characterCountVisible >= 10,
                            "Multiline labels were truncated or not laid out.");
                }
                finally { UnityEngine.Object.DestroyImmediate(stress); }

                var overlayHost = new GameObject("Choice Preview Overlay Host");
                var previousRoots = root.GetComponentsInChildren<Transform>(true).ToHashSet();
                try
                {
                    var overlay = overlayHost.AddComponent<LovePlusGameSettingsOverlay>();
                    overlay.Initialize(root.transform, LovePlusFonts.Current(LovePlusFontRole.Interface), new LovePlusGameSettingsState(), _ => { });
                    overlay.ShowDebugMenu(LovePlusGameSettingsHost.Title, null, null, null, null, null);
                    Button Find(string name) => root.GetComponentsInChildren<Button>(true).Single(b => b.name == name);
                    Find("Debug UI Components").onClick.Invoke();
                    Find("Option Menu Preview Tab").onClick.Invoke();
                    Find("Show Choice Button Samples").onClick.Invoke();
                    var samples = root.GetComponentsInChildren<LovePlusChoiceButton>().ToArray();
                    Require(samples.Length == 5, "The choice preview must show both styles and the disabled example");
                    var first = samples.Single(s => s.name == "Choice Preview Compact First");
                    first.onClick.Invoke();
                    Require(first.Selected && samples.Count(s => s.Selected) == 1, "Preview choice selection did not transfer");
                    Capture(720, 1280, "choice-buttons-settings-preview");
                    Find("Show Choice Menu Return").onClick.Invoke();
                    Require(!first.gameObject.activeInHierarchy && Find("Show Choice Button Samples").gameObject.activeInHierarchy,
                        "Returning from choices must restore the normal option samples");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(overlayHost);
                    foreach (Transform child in root.transform.Cast<Transform>().ToArray())
                        if (!previousRoots.Contains(child)) UnityEngine.Object.DestroyImmediate(child.gameObject);
                }
                Debug.Log("LOVEPLUS_CHOICE_BUTTON_OK geometry, states, callback guards, independent fonts/sizes, legacy adapter; captures=" + output);
                EditorApplication.Exit(0);

                void Capture(int width, int height, string name)
                {
                    var target = new RenderTexture(width, height, 24);
                    var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
                    try
                    {
                        foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 30;
                        camera.orthographicSize = height / 6f;
                        camera.aspect = (float)width / height;
                        camera.targetTexture = target;
                        Canvas.ForceUpdateCanvases();
                        camera.Render();
                        foreach (var item in root.GetComponentsInChildren<LovePlusChoiceButton>())
                        {
                            Require(item.Label.cachedTextGenerator.vertexCount > 4, "Choice label has no glyph geometry: " + item.name);
                            Require(item.NumberLabel.cachedTextGenerator.vertexCount > 0, "Choice number has no glyph geometry: " + item.name);
                            var mesh = item.targetGraphic.canvasRenderer.GetMesh();
                            Require(mesh != null && mesh.vertexCount > 100, "Choice frame has no geometry");
                        }
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                        File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
                    }
                    finally
                    {
                        camera.targetTexture = null;
                        RenderTexture.active = previousTarget;
                        UnityEngine.Object.DestroyImmediate(target);
                        UnityEngine.Object.DestroyImmediate(pixels);
                    }
                }

                Text Label(Transform parent, string value, Vector2 position, int size)
                {
                    var rect = new GameObject(value, typeof(RectTransform)).GetComponent<RectTransform>();
                    rect.SetParent(parent, false); rect.anchoredPosition = position; rect.sizeDelta = new Vector2(220, 28);
                    var text = rect.gameObject.AddComponent<Text>();
                    LovePlusFonts.Bind(text, font); text.text = value; text.fontSize = size; text.color = Color.white;
                    text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
                    return text;
                }

                void BuildSamples(Transform parent, Font currentFont)
                {
                    Label(parent, "通用编号选择框", new Vector2(0, 182), 18);
                    Label(parent, "宽松型 · 弧形端部／内嵌编号", new Vector2(0, 150), 11);
                    LovePlusChoiceButton.Create(parent, currentFont, "Loose 1", "咱也一起去不行吗？", new Vector2(0, 102),
                        number: 1, size: new Vector2(216, 50));
                    var selected = LovePlusChoiceButton.Create(parent, currentFont, "Loose 2", "加油哦", new Vector2(0, 35),
                        number: 2, size: new Vector2(216, 50));
                    selected.Selected = true;
                    Label(parent, "紧凑型 · 细长底板／圆形编号", new Vector2(0, -16), 11);
                    LovePlusChoiceButton.Create(parent, currentFont, "Compact 1", "咱也一起去不行吗？", new Vector2(0, -48),
                        number: 1, style: LovePlusChoiceStyle.Compact, size: new Vector2(216, 30));
                    LovePlusChoiceButton.Create(parent, currentFont, "Compact 2", "加油哦", new Vector2(0, -86),
                        number: 2, style: LovePlusChoiceStyle.Compact, size: new Vector2(216, 30));
                    var disabled = LovePlusChoiceButton.Create(parent, currentFont, "Compact Disabled", "当前不可选择", new Vector2(0, -124),
                        number: 3, style: LovePlusChoiceStyle.Compact, size: new Vector2(216, 30));
                    disabled.interactable = false;
                    Label(parent, "边框、底板、阴影及编号圆片均为网格", new Vector2(0, -174), 10);
                }
            }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
            finally
            {
                RenderTexture.active = previousTarget;
                LovePlusHighDefinitionUi.SetEnabled(previousHd);
                LovePlusFonts.Configure(previousFonts);
                UnityEngine.Object.DestroyImmediate(events);
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void Verify(Transform parent, Font font, EventSystem events)
        {
            var fixture = new GameObject("Choice Contract Fixture", typeof(RectTransform));
            fixture.transform.SetParent(parent, false);
            try
            {
                var clicks = 0;
                var loose = LovePlusChoiceButton.Create(fixture.transform, font, "Loose", "第一项", Vector2.zero, () => clicks++,
                    fontSize: 17, autoFit: false);
                var compact = LovePlusChoiceButton.Create(fixture.transform, font, "Compact", "第二项", Vector2.zero,
                    number: 12, style: LovePlusChoiceStyle.Compact);
                Require(loose.Label != compact.Label && loose.Label.fontSize == 17 && !loose.Label.resizeTextForBestFit,
                    "Labels and typography must be per instance.");
                Require(fixture.GetComponentsInChildren<Image>().Length == 0 && fixture.GetComponentsInChildren<RawImage>().Length == 0,
                    "Choice skins must not allocate raster sprites or textures.");
                Require(((RectTransform)loose.transform).sizeDelta == new Vector2(240, 56) &&
                    ((RectTransform)compact.transform).sizeDelta == new Vector2(240, 34), "Style defaults changed");
                Require(compact.Label.fontSize == 11 && compact.NumberLabel.fontSize == 14 &&
                    compact.NumberLabel.fontStyle == FontStyle.Bold && loose.NumberLabel.fontStyle == FontStyle.Bold,
                    "Compact label/number reductions and bold numbers must be applied locally.");
                VerifySpaciousGeometry(loose);
                var secondSize = ((RectTransform)compact.transform).sizeDelta;
                ((RectTransform)loose.transform).sizeDelta = new Vector2(186, 48);
                Canvas.ForceUpdateCanvases();
                Require(((RectTransform)compact.transform).sizeDelta == secondSize && loose.Label.fontSize == 17,
                    "Resizing one instance changed another instance or reset its font.");
                var previousFonts = new LovePlusGameSettingsState {
                    InterfaceFontId = LovePlusFonts.SelectedId(LovePlusFontRole.Interface),
                    StoryFontId = LovePlusFonts.SelectedId(LovePlusFontRole.Story) };
                var localTypeface = loose.Label.font;
                try
                {
                    LovePlusFonts.Configure(new LovePlusGameSettingsState { InterfaceFontId = previousFonts.InterfaceFontId,
                        StoryFontId = previousFonts.StoryFontId == "noto-original" ? "lxgw-wenkai" : "noto-original" });
                    Require(loose.Label.font == localTypeface && loose.Label.fontSize == 17 && !loose.Label.resizeTextForBestFit,
                        "Global font changes must not replace the spacious style's local rounded sans or typography.");
                }
                finally { LovePlusFonts.Configure(previousFonts); }
                var right = loose.Label.rectTransform.offsetMax.x;
                loose.Number = null;
                Require(loose.Label.rectTransform.offsetMax.x > right && !loose.NumberLabel.gameObject.activeInHierarchy,
                    "A hidden badge must give its space to text.");
                loose.Number = 3;
                Require(loose.NumberLabel.text == "3" && loose.NumberLabel.gameObject.activeInHierarchy, "Number rebind failed");
                var pointer = new PointerEventData(events) { button = PointerEventData.InputButton.Left };
                var position = ((RectTransform)loose.transform).anchoredPosition;
                loose.OnPointerDown(pointer);
                Require(((RectTransform)loose.transform.Find("Choice Visual")).anchoredPosition == new Vector2(1, -1) &&
                    ((RectTransform)loose.transform).anchoredPosition == position, "Press must move visuals, not the hit area.");
                loose.OnPointerUp(pointer); loose.OnPointerClick(pointer);
                Require(clicks == 1, "One click must invoke the callback once");
                var enabledText = loose.Label.color;
                loose.interactable = false; loose.OnPointerClick(pointer);
                Require(clicks == 1, "Disabled choices must reject clicks");
                Require(loose.Label.color.a == 1f && loose.Label.color.r < enabledText.r &&
                    loose.transform.Find("Choice Visual").GetComponent<CanvasGroup>() == null,
                    "Disabled styling must gray the text without fading the whole choice.");
                loose.interactable = true; loose.Selected = true;
                var populate = typeof(LovePlusChoiceGraphic).GetMethod("OnPopulateMesh", BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(VertexHelper) }, null);
                using (var mesh = new VertexHelper())
                {
                    populate.Invoke(loose.targetGraphic, new object[] { mesh });
                    var vertices = new System.Collections.Generic.List<UIVertex>(); mesh.GetUIVertexStream(vertices);
                    Require(vertices.Any(v => v.color.r == 119 && v.color.g == 255 && v.color.b == 255),
                        "A persistent selection must retain the accent after pointer release.");
                    Require(vertices.Any(v => v.color.r == 2 && v.color.a == 225), "The center must retain source-like transparency.");
                }
                loose.gameObject.SetActive(false); loose.onClick.Invoke();
                Require(clicks == 1, "Retired UI must not invoke the factory callback");
                var legacy = LovePlusDialogueChoiceButton.Create(fixture.transform, font, "Legacy", 1, "旧调用", Vector2.zero, new Vector2(236, 35));
                Require(legacy is LovePlusChoiceButton choice && choice.Style == LovePlusChoiceStyle.Compact && choice.Number == 2 &&
                    choice.Label.supportRichText && choice.Label.fontSize == 11 && ((RectTransform)legacy.transform).pivot == new Vector2(.5f, 1),
                    "The existing story/free-time factory must retain compact geometry and zero-based numbering.");
                ExpectInvalid(() => LovePlusChoiceButton.Create(parent, font, "Invalid", "", Vector2.zero, size: new Vector2(float.NaN, 30)));
                ExpectInvalid(() => compact.Number = 0);
            }
            finally { UnityEngine.Object.DestroyImmediate(fixture); }
        }

        private static void ExpectInvalid(Action action)
        {
            try { action(); } catch (ArgumentOutOfRangeException) { return; }
            throw new Exception("Invalid choice arguments were accepted");
        }

        private static void VerifySpaciousGeometry(LovePlusChoiceButton choice)
        {
            var populate = typeof(LovePlusChoiceGraphic).GetMethod("OnPopulateMesh", BindingFlags.NonPublic | BindingFlags.Instance,
                null, new[] { typeof(VertexHelper) }, null);
            using var mesh = new VertexHelper();
            populate.Invoke(choice.targetGraphic, new object[] { mesh });
            var vertices = new System.Collections.Generic.List<UIVertex>(); mesh.GetUIVertexStream(vertices);
            var rect = choice.targetGraphic.rectTransform.rect;
            Require(!BlackContains(new Vector2(rect.xMin + 7, rect.center.y)) &&
                BlackContains(new Vector2(rect.xMin + 18, rect.center.y)), "The spacious inner white stroke must be slightly wider along the sides.");
            Require(!BlackContains(new Vector2(rect.xMin + 10, rect.yMax - 8)) &&
                BlackContains(new Vector2(rect.xMin + 10, rect.center.y)),
                "The black side must retain the blue outline's outward bow, without an inward indentation.");
            Require(!BlackContains(new Vector2(rect.center.x, rect.yMax - 6)) &&
                BlackContains(new Vector2(rect.center.x, rect.yMax - 8)),
                "The top inner white stroke must have visible thickness.");
            var tabColor = LastColor(new Vector2(rect.xMax - 20, rect.center.y + 6));
            Require(tabColor.r > .95f && tabColor.g > .95f && tabColor.b > .95f,
                "The rounded white number tab must wrap the disk and merge into the inner white stroke.");
            Require(choice.NumberLabel.fontStyle == FontStyle.Bold && choice.NumberLabel.GetComponent<Outline>() != null,
                "The spacious number must use bold glyphs and a local weight pass.");

            bool BlackContains(Vector2 point)
            {
                for (var i = 0; i < vertices.Count; i += 3)
                    if (vertices[i].color.r == 2 && vertices[i].color.a == 225 && Weights(i, point, out _)) return true;
                return false;
            }

            Color LastColor(Vector2 point)
            {
                var result = Color.clear;
                for (var i = 0; i < vertices.Count; i += 3)
                {
                    if (!Weights(i, point, out var w)) continue;
                    var tint = (Color)vertices[i].color * w.x + (Color)vertices[i + 1].color * w.y + (Color)vertices[i + 2].color * w.z;
                    result = tint * tint.a + result * (1 - tint.a);
                }
                return result;
            }

            bool Weights(int i, Vector2 point, out Vector3 weights)
            {
                Vector2 a = vertices[i].position, b = vertices[i + 1].position, c = vertices[i + 2].position;
                var area = Cross(b - a, c - a); weights = Vector3.zero;
                if (Mathf.Abs(area) < .00001f) return false;
                weights.x = Cross(b - point, c - point) / area;
                weights.y = Cross(c - point, a - point) / area;
                weights.z = 1 - weights.x - weights.y;
                return weights.x >= 0 && weights.y >= 0 && weights.z >= 0;
            }
            float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
        }
        private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    }
}
