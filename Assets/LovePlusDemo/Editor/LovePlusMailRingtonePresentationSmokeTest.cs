using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusMailRingtonePresentationSmokeTest
    {
        // Isolated sessions and disk saves, never the player's files. Graphics required.
        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                throw new InvalidOperationException("Ringtone presentation smoke requires graphics.");
            var output = Path.GetFullPath("Builds/Validation/mail-ringtones");
            Directory.CreateDirectory(output);
            var saves = Path.Combine(Path.GetTempPath(), "loveplus-ring-" + Guid.NewGuid().ToString("N"));
            var root = new GameObject("Ringtone Presentation", typeof(RectTransform), typeof(Canvas));
            var cameraRoot = new GameObject("Ringtone Camera", typeof(Camera));
            var previous = LovePlusHighDefinitionUi.Enabled;
            var previousTarget = RenderTexture.active;
            RenderTexture target = null;
            Texture2D pixels = null;
            try
            {
                var camera = cameraRoot.GetComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true; camera.cullingMask = 1 << 30;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.55f, .67f, .72f);
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera; canvas.scaleFactor = 3;
                var font = LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
                LovePlusPersistentSession session = null;
                LovePlusJsonSaveStore store = null;
                var persisted = 0;
                var previewed = new List<int>();
                var ui = root.AddComponent<LovePlusFriendMailUi>();
                var initialized = false;
                foreach (var height in new[] { 320, 426, 530 })
                foreach (var hd in new[] { false, true })
                {
                    store = new LovePlusJsonSaveStore(Path.Combine(saves, height + "-" + hd));
                    session = new LovePlusPersistentSession(store);
                    session.Progression.Relationship(0).SetCharacterType(0);
                    session.Progression.LoverMode.CompleteConfession(0, session.Progression.Relationship(0),
                        new LovePlusOriginalCalendarDate(2012, 4, 8, LovePlusOriginalCalendarDateSeed.Id));
                    if (!initialized)
                    {
                        ui.Initialize(session, font, _ =>
                        {
                            persisted++;
                            store.Save("ringtone", LovePlusSaveCodec.Capture(session.Progression, session.ScenarioState, 1));
                        }, () => { });
                        ui.ConfigureLover(tone => previewed.Add(tone), null, null);
                        initialized = true;
                    }
                    else ui.BindSession(session);
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    ((RectTransform)root.transform).sizeDelta = new Vector2(240, height);
                    camera.orthographicSize = height / 2f;
                    target = new RenderTexture(720, height * 3, 24);
                    pixels = new Texture2D(720, height * 3, TextureFormat.RGB24, false);
                    camera.targetTexture = target;
                    ui.ShowRingtoneCategories(); Capture("categories");
                    for (var category = 0; category < 5; category++)
                    {
                        var button = Find("Ringtone Category " + category);
                        var label = button.GetComponentInChildren<Text>();
                        Need(button.GetComponent<LovePlusOptionMenuItem>() != null &&
                            button.GetComponentInChildren<LovePlusOptionMenuFrame>() != null &&
                            button.GetComponentsInChildren<RawImage>().Any(image => image.name == "Interior Pattern" &&
                                image.texture.name == "Quest_Btn01_base") && button.sizeDelta == new Vector2(218, 44),
                            "Category must use the shared patterned option and original interior texture.");
                        Need(label.font == (LovePlusFonts.Current(LovePlusFontRole.Interface) ?? font) && label.fontSize == 13 && label.alignment == TextAnchor.MiddleCenter && label.alignByGeometry,
                            "Ringtone categories must use the compact, geometrically centered variant of the shared menu. " +
                            $"font={label.font?.name}/{font?.name} size={label.fontSize} alignment={label.alignment} geometry={label.alignByGeometry}");
                        var glyphs = label.canvasRenderer.GetMesh();
                        try { Need(glyphs.bounds.center.magnitude < 1 && label.rectTransform.anchoredPosition == new Vector2(0, 3.5f), "Category glyphs must center on the original white button face."); }
                        finally { UnityEngine.Object.DestroyImmediate(glyphs); }
                    }
                    ui.ShowRingtones(0); Capture("default");
                    Need(Find("确认") == null, "Confirm must stay hidden until a row is selected.");
                    CheckLayoutAndPixels();
                    CheckPlaySwitch();
                    var beforeDefault = persisted;
                    Click("Ringtone 0"); Need(Find("确认") != null, "The default tone must also be explicitly selectable.");
                    Click("Pts_BtnPlay"); Need(previewed.Last() == 0, "Preview must dispatch the native default tone ID.");
                    Click("返回"); Need(persisted == beforeDefault, "Cancelling the default selection must not save.");
                    var special = new LovePlusLoverSpecialItemState(session.ScenarioState);
                    special.Acquire(148); special.Enable(148); // Explicit reward fixture, not a natural unlock claim.
                    ui.ShowRingtoneCategories();
                    var tones = new LovePlusMailRingtoneState(session.ScenarioState);
                    Need(tones.Available().SequenceEqual(new[] { 0, 1, 2 }), "Only the actually enabled reward tones may be shown.");
                    for (var category = 0; category < 5; category++)
                    {
                        Click("Ringtone Category " + category);
                        var before = tones.Selected(category);
                        var saveCount = persisted;
                        Click("Ringtone 1");
                        if (category == 0) CheckPlaySwitch();
                        Need(tones.Selected(category) == before && persisted == saveCount, "Row selection must not save the ringtone.");
                        Click("Pts_BtnPlay"); Click("Pts_BtnPlay");
                        Need(previewed.Last() == 1 && tones.Selected(category) == before && persisted == saveCount, "Repeated previews must stay effect-free.");
                        Capture("selected-" + category);
                        Need(Find("Ringtone 1").Find("Selection").gameObject.activeSelf && Find("确认") != null, "Selection feedback and bottom-right confirm are missing.");
                        ui.SelectRingtone(2); Click("返回");
                        Need(tones.Selected(category) == before && persisted == saveCount && tones.IsNew(2), "Back must discard a temporary choice without clearing its NEW state.");
                        Click("Ringtone Category " + category); ui.SelectRingtone(33);
                        Need(Find("确认") == null, "Locked/out-of-range tones cannot enable confirmation.");
                        Click("Ringtone 1"); Click("确认"); ui.ConfirmRingtone();
                        Need(tones.Selected(category) == 1 && persisted == saveCount + 1 && !tones.IsNew(1), "Confirm must publish exactly once and return to categories.");
                        Need(ui.CurrentPage == LovePlusFriendMailUi.Page.RingtoneCategories, "Confirm must return to the category menu.");
                        var restored = LovePlusSaveCodec.Restore(store.Load("ringtone"));
                        for (var other = 0; other < 5; other++)
                            Need(new LovePlusMailRingtoneState(restored.ScenarioState).Selected(other) == (other <= category ? 1 : 0), "Saved ringtone categories were mixed or lost after disk reload.");
                    }
                    for (uint id = 149; id < 164; id++) { special.Acquire(id); special.Enable(id); }
                    ui.ShowRingtoneCategories(); ui.ShowRingtones(0);
                    var scroll = root.GetComponentInChildren<ScrollRect>();
                    Canvas.ForceUpdateCanvases(); scroll.verticalNormalizedPosition = 0;
                    Click("Ringtone 32");
                    Need(ReferenceEquals(scroll, root.GetComponentInChildren<ScrollRect>()) && Mathf.Abs(scroll.verticalNormalizedPosition) < .01f, "Selecting a lower tone must not rebuild/reset the scroll view.");
                    Capture("scroll-bottom");
                    Click("返回"); Need(tones.Selected(0) == 1, "Returning from a long list must keep the confirmed choice.");
                    camera.targetTexture = null;
                    UnityEngine.Object.DestroyImmediate(target); target = null;
                    UnityEngine.Object.DestroyImmediate(pixels); pixels = null;
                }
                LovePlusTodoUiSmokeTest.RunAll(); // Actual second caller of the shared menu.
                Debug.Log("LOVEPLUS_MAIL_RINGTONE_PRESENTATION_OK: 3 ratios, original/HD, My Data menu, default/reward/33-tone lists, temporary selection, repeated previews, Back, five confirms and disk reload.");

                RectTransform Find(string name) => root.GetComponentsInChildren<RectTransform>().FirstOrDefault(t => t.name == name);
                void Click(string name)
                {
                    var part = Find(name);
                    Need(part != null, "Missing UI control: " + name);
                    var button = part.GetComponent<Button>() ?? part.GetComponentInChildren<Button>();
                    Need(button != null && button.interactable, "Unavailable UI control: " + name);
                    button.onClick.Invoke();
                }
                void CheckPlaySwitch()
                {
                    var play = Find("Pts_BtnPlay");
                    var original = play.Find("Pic_BtnPlay");
                    var hd = play.Find("HD Play");
                    var rect = play.rect;
                    var position = play.anchoredPosition;
                    var selected = Find("确认");
                    var enabledBefore = LovePlusHighDefinitionUi.Enabled;
                    foreach (var enabled in new[] { false, true, false, true })
                    {
                        LovePlusHighDefinitionUi.SetEnabled(enabled);
                        Need(original.gameObject.activeSelf != enabled && hd.gameObject.activeSelf == enabled,
                            "Play artwork must refresh between original pixels and ready HD geometry.");
                        Need(play.rect == rect && play.anchoredPosition == position && ReferenceEquals(Find("Pts_BtnPlay"), play) && ReferenceEquals(Find("确认"), selected),
                            "HD toggle must preserve the button, bounds, position and pending ringtone choice.");
                    }
                    var label = hd.Find("Play Label").GetComponent<Text>();
                    Need(label.text == "播 放" && hd.Find("Play Triangle").GetComponent<LovePlusPlayTriangleGraphic>() != null,
                        "HD play artwork must use live text and a geometry symbol rather than the old texture.");
                    LovePlusHighDefinitionUi.SetEnabled(enabledBefore);
                }
                void CheckLayoutAndPixels()
                {
                    var panel = Find("Ringtone Panel");
                    var play = Find("Pts_BtnPlay");
                    var playTop = panel.InverseTransformPoint(play.TransformPoint(new Vector2(0, play.rect.yMax))).y;
                    Need(Mathf.Abs(play.position.x - panel.position.x) < .01f && panel.rect.yMin - playTop >= 8, "Play must be centered below the frame with padding.");
                    var background = camera.backgroundColor;
                    try
                    {
                        camera.backgroundColor = Color.black; Read();
                        var dark = Sample(0, 0);
                        foreach (var x in new[] { -111.5f, -110.5f })
                        {
                            var c = Sample(x, 0);
                            Need(Mathf.Abs(c.r - 186f / 255) < .02f && Mathf.Abs(c.g - c.r) < .01f && Mathf.Abs(c.b - c.r) < .01f, "The two-pixel ringtone border must be #BABABA.");
                        }
                        Need(dark.r > .02f, "The ringtone surface must retain a faint fill.");
                        camera.backgroundColor = Color.white; Read();
                        Need(Sample(0, 0).r - dark.r > .85f, "The ringtone panel must remain very transparent.");
                    }
                    finally { camera.backgroundColor = background; }
                    void Read()
                    {
                        camera.Render(); RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                    }
                    Color Sample(float x, float y)
                    {
                        var p = camera.WorldToScreenPoint(panel.TransformPoint(new Vector2(x, y)));
                        return pixels.GetPixel(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y));
                    }
                }
                void Capture(string name)
                {
                    foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                    foreach (var text in root.GetComponentsInChildren<Text>().Where(t => !t.canvasRenderer.cull && !string.IsNullOrWhiteSpace(t.text)))
                    {
                        var mesh = text.canvasRenderer.GetMesh();
                        try
                        {
                            Need(mesh != null && mesh.vertexCount > 0, "Text must actually render: " + text.text);
                            if (text.transform.parent.name.StartsWith("Ringtone ") && text.name == "Text")
                                Need(text.cachedTextGenerator.characterCountVisible >= text.text.Length,
                                    "Ringtone names must render completely: " + text.text);
                        }
                        finally { if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh); }
                    }
                    pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                    File.WriteAllBytes(Path.Combine(output, name + "-" + (int)((RectTransform)root.transform).rect.height + "-" + (LovePlusHighDefinitionUi.Enabled ? "hd" : "original") + ".png"), pixels.EncodeToPNG());
                }
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previous); RenderTexture.active = previousTarget;
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(cameraRoot);
                if (target != null) UnityEngine.Object.DestroyImmediate(target);
                if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
                if (Directory.Exists(saves)) Directory.Delete(saves, true);
            }
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
