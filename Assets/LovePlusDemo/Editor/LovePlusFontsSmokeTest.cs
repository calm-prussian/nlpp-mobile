using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Isolated preferences and actual UI; never reads/writes a player's save.</summary>
    public static class LovePlusFontsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try
            {
                VerifyPreferences();
                VerifyBindings();
                VerifyDialoguePresenter();
                VerifyOverlayAndCapture();
                Debug.Log("LOVEPLUS_FONTS_OK: preferences, independent roles, reuse, fallback, catalog, captures");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void VerifyPreferences()
        {
            var ints = new Dictionary<string, int>();
            var floats = new Dictionary<string, float>();
            var strings = new Dictionary<string, string>();
            var commits = 0;
            var methods = typeof(LovePlusGameSettingsStore).GetMethods(BindingFlags.NonPublic | BindingFlags.Static);
            LovePlusGameSettingsState Load() => (LovePlusGameSettingsState)methods.Single(m => m.Name == "Load").Invoke(null, new object[]
            {
                new Func<string, int, int>((key, value) => ints.TryGetValue(key, out var found) ? found : value),
                new Func<string, float, float>((key, value) => floats.TryGetValue(key, out var found) ? found : value),
                new Func<string, bool>(key => ints.ContainsKey(key)),
                new Func<string, string, string>((key, value) => strings.TryGetValue(key, out var found) ? found : value)
            });
            var old = Load();
            Require(old.InterfaceFontId == LovePlusFonts.DefaultInterface && old.StoryFontId == LovePlusFonts.DefaultStory && commits == 0,
                "Old preferences must pick defaults without being written during loading.");
            old.InterfaceFontId = "jf-openhuninn";
            old.StoryFontId = "line-seed-jp";
            old.TextSpeed = 4;
            methods.Single(m => m.Name == "Save").Invoke(null, new object[] { old,
                new Action<string, int>((key, value) => ints[key] = value),
                new Action<string, float>((key, value) => floats[key] = value),
                new Action<string>(key => ints.Remove(key)), new Action(() => commits++),
                new Action<string, string>((key, value) => strings[key] = value) });
            var loaded = Load();
            Require(loaded.InterfaceFontId == old.InterfaceFontId && loaded.StoryFontId == old.StoryFontId && loaded.TextSpeed == 4 && commits == 1,
                "The two font identities and existing settings did not round-trip independently.");
            loaded.InterfaceFontId = "future-font";
            loaded.Clamp();
            Require(loaded.InterfaceFontId == "future-font", "Unknown identities must survive temporarily missing content.");
            loaded.ResetToDefaults();
            Require(loaded.InterfaceFontId == LovePlusFonts.DefaultInterface && loaded.StoryFontId == LovePlusFonts.DefaultStory,
                "Reset did not restore font defaults.");
        }

        private static void VerifyBindings()
        {
            var root = new GameObject("Font binding fixture");
            var state = new LovePlusGameSettingsState();
            try
            {
                var original = LovePlusResources.Load<Font>(LovePlusFonts.FallbackResource);
                Require(original != null, "Original CJK fallback missing.");
                LovePlusFonts.Configure(state, original);
                Require(LovePlusFonts.Entries.Count >= 13, "Supplied families missing from font catalog.");
                foreach (var entry in LovePlusFonts.Entries)
                    Require(LovePlusResources.Load<Font>(entry.resource) != null, "Font asset missing: " + entry.id);
                var ui = Label(root.transform, "GUI", "邮件 / 日程 / 設定 ABC 0123");
                var story = Label(root.transform, "Story", "今天也想见到你。こんにちは♪");
                LovePlusFonts.Bind(ui);
                LovePlusFonts.Bind(story, null, LovePlusFontRole.Story);
                var uiFont = ui.font;
                var text = story.text;
                state.StoryFontId = "chill-round-m";
                LovePlusFonts.Configure(state);
                Require(ui.font == uiFont && story.font == LovePlusFonts.Current(LovePlusFontRole.Story) && story.text == text,
                    "Story selection changed GUI font or line contents.");
                story.gameObject.SetActive(false);
                state.InterfaceFontId = "jf-openhuninn";
                state.StoryFontId = "lxgw-wenkai";
                LovePlusFonts.Configure(state);
                story.gameObject.SetActive(true);
                LovePlusFonts.Bind(story, null, LovePlusFontRole.Story);
                Require(story.GetComponents<LovePlusFontBinding>().Length == 1 && story.font == LovePlusFonts.Current(LovePlusFontRole.Story),
                    "Inactive/reused text did not refresh or accumulated bindings.");
                state.InterfaceFontId = "not-installed";
                LovePlusFonts.Configure(state);
                Require(ui.font == original && story.font != original && state.InterfaceFontId == "not-installed",
                    "Missing font did not fall back independently while keeping its identity.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                LovePlusFonts.Configure(new LovePlusGameSettingsState());
            }
        }

        private static void VerifyDialoguePresenter()
        {
            var root = new GameObject("Presenter font fixture", typeof(RectTransform));
            try
            {
                var window = new GameObject("Window", typeof(RectTransform));
                window.transform.SetParent(root.transform, false);
                var speaker = Label(window.transform, "Speaker", "愛花");
                var line = Label(window.transform, "Line", "今天也想见到你。こんにちは♪");
                var options = new GameObject("Options", typeof(RectTransform));
                options.transform.SetParent(root.transform, false);
                var advance = root.AddComponent<Button>();
                var presenter = root.AddComponent<LovePlusDialoguePresenter>();
                var state = new LovePlusGameSettingsState();
                LovePlusFonts.Configure(state);
                presenter.Initialize(null, root, speaker, line, (RectTransform)options.transform, advance, null,
                    LovePlusFonts.Current(LovePlusFontRole.Interface));
                var originalLine = line.text;
                state.StoryFontId = "chill-round-m";
                LovePlusFonts.Configure(state);
                Require(line.text == originalLine && line.font == LovePlusFonts.Current(LovePlusFontRole.Story) && speaker.font == line.font,
                    "Presenter font refresh modified a line or did not bind the speaker to story typography.");
                var callbacks = 0;
                presenter.ShowTextChoices(new[] { "一起去图书馆吧", "今天先回家" }, _ => callbacks++, 1);
                var children = options.transform.Cast<Transform>().Select(t => t.GetInstanceID()).ToArray();
                state.StoryFontId = "lxgw-wenkai";
                state.InterfaceFontId = "sarasa-ui-sc";
                LovePlusFonts.Configure(state);
                Require(callbacks == 0 && children.SequenceEqual(options.transform.Cast<Transform>().Select(t => t.GetInstanceID())) &&
                    !options.transform.GetChild(1).GetComponent<Button>().interactable,
                    "Font switching rebuilt choices, completed their callback, or unlocked a disabled choice.");
                Require(options.GetComponentsInChildren<Text>().All(text => text.font == LovePlusFonts.Current(LovePlusFontRole.Story)),
                    "Choice labels or numbers did not use the story role.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                LovePlusFonts.Configure(new LovePlusGameSettingsState());
            }
        }

        private static void VerifyOverlayAndCapture()
        {
            var output = Path.GetFullPath("build/font-validation");
            Directory.CreateDirectory(output);
            foreach (var height in new[] { 1280, 1600 })
            foreach (var hd in new[] { false, true })
            {
                var root = new GameObject("Font settings fixture", typeof(RectTransform), typeof(Canvas));
                var cameraHost = new GameObject("Font camera", typeof(Camera));
                var host = new GameObject("Font settings host");
                var target = new RenderTexture(720, height, 24);
                var capture = new Texture2D(720, height, TextureFormat.RGB24, false);
                var previous = RenderTexture.active;
                try
                {
                    var camera = cameraHost.GetComponent<Camera>();
                    camera.enabled = false;
                    camera.transform.position = new Vector3(0, 0, -10);
                    camera.orthographic = true;
                    camera.orthographicSize = height / 6f;
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(.8f, .85f, .9f);
                    camera.cullingMask = 1 << 30;
                    camera.targetTexture = target;
                    var canvas = root.GetComponent<Canvas>();
                    canvas.renderMode = RenderMode.WorldSpace;
                    canvas.worldCamera = camera;
                    ((RectTransform)root.transform).sizeDelta = new Vector2(240, height / 3f);
                    var state = new LovePlusGameSettingsState();
                    LovePlusFonts.Configure(state);
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    var changes = 0;
                    var overlay = host.AddComponent<LovePlusGameSettingsOverlay>();
                    overlay.Initialize(root.transform, LovePlusResources.Load<Font>(LovePlusFonts.FallbackResource), state, _ => changes++);
                    overlay.Show(() => { });
                    Click("Interface Font Settings");
                    Capture("defaults");
                    // Measure each selection against the last rendered state.
                    var fontChanges = changes;
                    var uiBefore = LovePlusFonts.Current(LovePlusFontRole.Interface);
                    Click("Font Option chill-round-m");
                    Require(state.InterfaceFontId == LovePlusFonts.DefaultInterface && changes == fontChanges &&
                            LovePlusFonts.Current(LovePlusFontRole.Interface) == uiBefore,
                        "Font preview published settings before confirmation.");
                    Require(Find("Font Preview").GetComponent<Text>().font ==
                            LovePlusResources.Load<Font>(LovePlusFonts.Entries.First(e => e.id == "chill-round-m").resource),
                        "Draft font did not update only its bilingual preview.");
                    Click("Font Settings Cancel");
                    Require(state.InterfaceFontId == LovePlusFonts.DefaultInterface && changes == fontChanges,
                        "Cancel committed a font.");
                    Click("Interface Font Settings");
                    Require(Find("Font Option " + state.InterfaceFontId).GetComponent<LovePlusOptionMenuItem>().Selected,
                        "Reopening retained a cancelled draft.");
                    Click("Font Option chill-round-m");
                    Click("Font Settings Confirm");
                    Click("Font Settings Confirm");
                    Require(state.InterfaceFontId == "chill-round-m" && state.StoryFontId == LovePlusFonts.DefaultStory &&
                            changes == fontChanges + 1, "Confirmation did not publish the UI font exactly once.");
                    Click("Story Font Settings");
                    Click("Font Option lxgw-marker");
                    Require(state.StoryFontId == LovePlusFonts.DefaultStory && changes == fontChanges + 1,
                        "Draft story font changed the actual dialogue font.");
                    overlay.Back();
                    Require(state.StoryFontId == LovePlusFonts.DefaultStory, "System Back committed a font draft.");
                    Click("Story Font Settings");
                    Click("Font Option lxgw-marker");
                    Click("Font Settings Confirm");
                    Require(state.InterfaceFontId == "chill-round-m" && state.StoryFontId == "lxgw-marker" &&
                            changes == fontChanges + 2, "Story confirmation affected the wrong role.");
                    Click("Story Font Settings");
                    Capture("fonts");
                    Click("Font Settings Confirm");
                    Require(Find("Preview Text").GetComponent<Text>().font ==
                            LovePlusFonts.Current(LovePlusFontRole.Interface), "Speed preview follows the story font.");
                    Capture("settings");
                    overlay.Close();
                    overlay.Show(LovePlusGameSettingsHost.Myroom, () => { });
                    Require(!Find("Font Settings Page").activeSelf, "Reopening settings leaked an old font subpage.");
                    Require(Find("Story Font Name").GetComponent<Text>().font == LovePlusFonts.Current(LovePlusFontRole.Story) &&
                            Find("Interface Font Name").GetComponent<Text>().font == LovePlusFonts.Current(LovePlusFontRole.Interface),
                        "The shared sound/display page did not use each chosen font to render its name.");
                    Click("Interface Font Settings");
                    var list = Find("Font List").GetComponent<ScrollRect>();
                    Require(list.content.rect.height > list.viewport.rect.height, "Additional fonts are not reachable by scrolling.");
                    Capture("myroom-fonts");
                    if (height == 1280 && hd)
                    {
                        Click("Font Settings Confirm");
                        foreach (var entry in LovePlusFonts.Entries)
                        {
                            Click("Interface Font Settings");
                            Click("Font Option " + entry.id);
                            Click("Font Settings Confirm");
                            var uiPreview = LovePlusFonts.Current(LovePlusFontRole.Interface);
                            Click("Story Font Settings");
                            Click("Font Option " + entry.id);
                            Require(Find("Font Preview").GetComponent<Text>().font == uiPreview,
                                "A catalog selection did not update both roles: " + entry.id);
                            Capture("sample-" + entry.id);
                            Click("Font Settings Confirm");
                        }
                    }
                    overlay.Close();

                    GameObject Find(string name) => root.GetComponentsInChildren<Transform>(true).Single(t => t.name == name).gameObject;
                    void Click(string name) => Find(name).GetComponent<Button>().onClick.Invoke();
                    void Capture(string name)
                    {
                        foreach (var item in root.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = 30;
                        Canvas.ForceUpdateCanvases();
                        camera.Render();
                        RenderTexture.active = target;
                        capture.ReadPixels(new Rect(0, 0, 720, height), 0, 0);
                        capture.Apply();
                        File.WriteAllBytes(Path.Combine(output, $"{name}-{height}-hd{hd}.png"), capture.EncodeToPNG());
                    }
                }
                finally
                {
                    RenderTexture.active = previous;
                    UnityEngine.Object.DestroyImmediate(root);
                    UnityEngine.Object.DestroyImmediate(host);
                    UnityEngine.Object.DestroyImmediate(cameraHost);
                    target.Release();
                    UnityEngine.Object.DestroyImmediate(target);
                    UnityEngine.Object.DestroyImmediate(capture);
                }
            }
        }

        private static Text Label(Transform parent, string name, string value)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.text = value;
            return text;
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
