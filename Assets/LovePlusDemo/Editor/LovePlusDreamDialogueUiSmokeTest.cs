using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Real game template, portrait camera raycasts and independently owned callbacks.</summary>
    public static class LovePlusDreamDialogueUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static string oldSaveRoot, output, failure;
        private static bool oldStartup, oldOptionsEnabled, stopping;
        private static EnterPlayModeOptions oldOptions;
        private static double deadline;
        private static LovePlusDemoBootstrap host;
        private static LovePlusDreamDialogueUi dialogue;
        private static Canvas canvas;
        private static Camera camera;
        private static RenderTexture target;
        private static GameObject overlay;
        private static int advanced;

        // Run without -quit or -nographics; exits after its isolated PlayMode lifecycle.
        public static void RunFromCommandLine()
        {
            output = Path.GetFullPath("build/dream-dialogue-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldSaveRoot = Environment.GetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT");
            Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", Path.Combine(output, "saves"));
            oldStartup = LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests;
            // Frame-budgeted model imports need the normal asynchronous
            // startup; a synchronous smoke shortcut stalls EnterPlayMode.
            LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.OpenScene("Assets/LovePlusDemo/Scenes/LovePlusDemo.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            host = null; stopping = false; failure = null;
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                deadline = EditorApplication.timeSinceStartup + 110;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                Environment.SetEnvironmentVariable("LOVEPLUS_DEMO_SAVE_ROOT", oldSaveRoot);
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = oldStartup;
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                File.WriteAllText(Path.Combine(output, "report.txt"), failure ??
                    "PASS: story and subtitle settings speed, fixed subtitle glyph positions and wrapping, inline cursor motion, raycast advance, AUTO, collapse, pause and disposal.");
                Debug.Log((failure == null ? "LOVEPLUS_DREAM_DIALOGUE_UI_OK: " :
                    "LOVEPLUS_DREAM_DIALOGUE_UI_FAILED: " + failure + "\n") + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup >= deadline)
            {
                failure = "Dialogue UI test timed out.";
                Finish();
                return;
            }
            if (host != null) return;
            var candidate = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
            if (candidate == null || !Get<bool>(candidate, "demoInitialized")) return;
            host = candidate;
            host.StartCoroutine(Guarded(RunAssertions()));
        }

        private static IEnumerator Guarded(IEnumerator routine)
        {
            while (true)
            {
                object pending;
                try
                {
                    if (!routine.MoveNext()) break;
                    pending = routine.Current;
                }
                catch (Exception error)
                {
                    failure = error.ToString();
                    break;
                }
                yield return pending;
            }
            Finish();
        }

        private static IEnumerator RunAssertions()
        {
            canvas = Get<Canvas>(host, "canvas");
            target = new RenderTexture(720, 1592, 24);
            camera = new GameObject("Dream Dialogue Portrait Capture", typeof(Camera)).GetComponent<Camera>();
            camera.enabled = false;
            camera.targetTexture = target;
            camera.transform.position = new Vector3(0, 0, -10);
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = 1;
            overlay = new GameObject("Dream Dialogue Fixture", typeof(RectTransform), typeof(Image), typeof(AudioSource));
            var rect = (RectTransform)overlay.transform;
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            overlay.GetComponent<Image>().color = new Color(.12f, .22f, .28f);
            overlay.GetComponent<Image>().raycastTarget = false;
            Render();
            dialogue = host.CreateDreamDialogueUi(rect, overlay.GetComponent<AudioSource>());
            dialogue.Fit(rect.rect.width, 4f);
            var template = Get<GameObject>(host, "dialogueRoot");
            var original = Get<LovePlusDialoguePresenter>(host, "dialoguePresenter");
            var settings = Get<LovePlusGameSettingsState>(host, "gameSettings");
            var sharedSettings = Get<LovePlusGameSettingsOverlay>(host, "settingsOverlay");
            var onChangedField = typeof(LovePlusGameSettingsOverlay).GetField("changed", Private);
            var onChanged = onChangedField.GetValue(sharedSettings);
            var oldCgQuality = settings.UseHighDefinitionCg;
            var cg = Get<LovePlusEventSpritePresentationController>(host, "eventSpritePresentation");
            onChangedField.SetValue(sharedSettings, (Action<LovePlusGameSettingsState>)(_ =>
                typeof(LovePlusDemoBootstrap).GetMethod("ApplyGameSettings", Private).Invoke(host, null)));
            sharedSettings.Show(LovePlusGameSettingsHost.Title, null);
            cg.StartEventSprite(0u, 0u, true);
            foreach (var choice in new[] { "CG Original", "CG Redrawn", "CG Original" })
            {
                Get<GameObject>(sharedSettings, "overlayRoot").GetComponentsInChildren<Button>()
                    .Single(button => button.name == choice).onClick.Invoke();
                var waitUntil = Time.realtimeSinceStartup + 20;
                while (cg.IsLoading && Time.realtimeSinceStartup < waitUntil) yield return null;
                Require(!cg.IsLoading && cg.IsUsingHighDefinitionAsset == settings.UseHighDefinitionCg && cg.IsVisible,
                    "CG radio did not replace the actual CG 0 image: " + choice);
            }
            Debug.Log("LOVEPLUS_SETTINGS_CG_OUTPUT_OK: actual original/HD/original CG through settings buttons");
            cg.EndEventSprite();
            sharedSettings.HideImmediately();
            settings.UseHighDefinitionCg = oldCgQuality;
            onChangedField.SetValue(sharedSettings, onChanged);
            var originalSpeed = settings.TextSpeed;
            var lengths = new List<int>();
            var rates = new List<float>();
            foreach (var speed in new[] { 0, 4 })
            {
                settings.TextSpeed = speed;
                typeof(LovePlusDemoBootstrap).GetMethod("ApplyGameSettings", Private).Invoke(host, null);
                using var subtitle = host.CreateDreamDialogueUi(rect, overlay.GetComponent<AudioSource>(), subtitles: true);
                var sample = Line(new string('文', 120));
                original.ShowScenarioLine(sample, () => { });
                subtitle.ShowLine(sample, () => { });
                var started = Time.realtimeSinceStartup;
                yield return new WaitForSecondsRealtime(.55f);
                lengths.Add(Get<Text>(host, "dialogueLineText").text.Length);
                rates.Add(lengths.Last() / (Time.realtimeSinceStartup - started));
                Require(lengths.Last() > 1 && Mathf.Abs(Get<int>(subtitle.LineText, "visibleCharacterCount") - lengths.Last()) <= 1,
                    "subtitle typing matches the story at setting " + speed);
                Require(!Get<bool>(subtitle.LineText, "cursorVisible"), "subtitle cursor waits for the completed text");
                Debug.Log($"LOVEPLUS_SETTINGS_TYPING_SAMPLE: speed={speed}, characters={lengths.Last()}, elapsed={Time.realtimeSinceStartup-started:F3}");
                original.PrepareForScenarioLoad();
            }
            settings.TextSpeed = originalSpeed;
            typeof(LovePlusDemoBootstrap).GetMethod("ApplyGameSettings", Private).Invoke(host, null);
            Require(lengths[0] > 0 && rates[1] > rates[0] * 1.5f,
                "The actual story typewriter did not respond to the configured speed.");
            Debug.Log("LOVEPLUS_SETTINGS_STORY_SPEED_OK: actual Bootstrap and story presenter");
            var originalAuto = original.AutoModeEnabled;
            var templateScroller = template.GetComponentInChildren<LovePlusDialogueTextScroller>(true);
            var clonedScroller = dialogue.Root.GetComponentInChildren<LovePlusDialogueTextScroller>(true);
            Require(Mathf.Approximately(templateScroller.TopPadding, clonedScroller.TopPadding), "text top padding preserved");
            Require(!ReferenceEquals(original, dialogue.Presenter), "presenters are independent");
            yield return null;
            Require(dialogue.Root.childCount == 4, "only TalkWindow, speaker, collapse and options remain");
            advanced = 0;
            dialogue.Presenter.SetTypewriterSpeed(1);
            var text = "这是一段用于验证梦境对话框打字、点击和姓名显示的文字。";
            dialogue.ShowLine(Line(text), () => advanced++);
            yield return null;
            var displayed = dialogue.Root.GetComponentsInChildren<Text>(true).Single(item => item.name == "Line");
            var speaker = dialogue.Root.GetComponentsInChildren<Text>(true).Single(item => item.name == "Speaker");
            Require(speaker.text == "高嶺 愛花", "speaker name uses the game's independent layer");
            Require(displayed.text.Length < text.Length, "typewriter has not already finished");
            Click(dialogue.Root, "Advance Dialogue");
            Require(displayed.text == text && advanced == 0, "first pointer click finishes typing only");
            Capture("expanded");
            Click(dialogue.Root, "Name Plate Chevron Button");
            yield return null;
            Require(dialogue.Root.Find("Collapsed Dialogue Bar").gameObject.activeSelf &&
                !dialogue.Root.Find("Original Dialogue Window").gameObject.activeSelf, "collapse hides content and keeps restore bar");
            Capture("collapsed");
            Click(dialogue.Root, "Collapsed Dialogue Arrow Button");
            yield return null;
            Require(dialogue.Root.Find("Original Dialogue Window").gameObject.activeSelf, "restore shows original content");
            Click(dialogue.Root, "Advance Dialogue");
            Require(advanced == 1, "second pointer click advances once");

            dialogue.ShowLine(Line(text), () => advanced++);
            dialogue.SetPaused(true);
            var pausedText = displayed.text;
            yield return new WaitForSecondsRealtime(.3f);
            Require(displayed.text == pausedText, "pause freezes the typewriter");
            dialogue.SetPaused(false);
            Click(dialogue.Root, "Advance Dialogue");
            Click(dialogue.Root, "Auto Mode Button");
            Require(dialogue.Presenter.AutoModeEnabled && original.AutoModeEnabled == originalAuto, "AUTO is independent from the template");
            dialogue.SetPaused(true);
            yield return new WaitForSecondsRealtime(1.1f);
            Require(advanced == 1, "paused AUTO does not consume callback");
            dialogue.SetPaused(false);
            yield return new WaitForSecondsRealtime(1.1f);
            Require(advanced == 2, "resumed AUTO advances its retained line once");

            dialogue.ShowLine(Line(text), () => advanced++);
            Click(dialogue.Root, "Advance Dialogue");
            dialogue.Hide();
            yield return new WaitForSecondsRealtime(1.1f);
            Require(advanced == 2 && !dialogue.IsVisible, "hidden AUTO cannot call a retired callback");
            var selected = -1;
            dialogue.ShowChoices(new[] { "我绝对不会出轨。", "好吧，\n不过下次我来请", "保持沉默" }, index => selected = index);
            yield return null;
            Require(dialogue.ChoiceScroll.content.GetComponentsInChildren<Button>().Length == 3,
                "text adaptation uses exactly three game select buttons");
            Require(dialogue.ChoiceScroll.content.Find("Scenario Choice 1/Choice Visual/Number Badge") != null &&
                dialogue.ChoiceScroll.content.Find("Scenario Choice 1").GetComponent<LovePlusChoiceButton>()?.targetGraphic
                    is LovePlusChoiceGraphic,
                "text adaptation reuses original select frame and numbered badge");
            Capture("text-choices");
            var multilineLabel = dialogue.ChoiceScroll.content.Find("Scenario Choice 2/Choice Visual/Label").GetComponent<Text>();
            Require(multilineLabel.cachedTextGenerator.lineCount >= 2 &&
                multilineLabel.cachedTextGenerator.characterCountVisible >= multilineLabel.text.Length,
                "select label renders both lines without dropping the second line");
            dialogue.SetPaused(true);
            Click(dialogue.Root, "Scenario Choice 2");
            Require(selected == -1, "paused choice cannot commit");
            dialogue.SetPaused(false);
            Click(dialogue.Root, "Scenario Choice 2");
            Require(selected == 1 && !dialogue.IsVisible, "real pointer selects original zero-based index and hides choice UI");
            yield return null;
            dialogue.ShowChoices(Enumerable.Range(1, 23).Select(index => "选项 " + index).ToArray(), index => selected = index);
            yield return null;
            Require(dialogue.ChoiceScroll.vertical, "long verified dream answer list scrolls");
            dialogue.ChoiceScroll.verticalNormalizedPosition = 0;
            yield return null;
            Capture("text-choices-scrolled");
            Click(dialogue.Root, "Scenario Choice 23");
            Require(selected == 22, "last choice remains reachable by screen raycast after scrolling");
            yield return null;
            dialogue.ShowLine(Line(text), () => advanced++);
            yield return null;
            Click(dialogue.Root, "Advance Dialogue");
            var disposableRoot = dialogue.Root.gameObject;
            dialogue.Dispose();
            dialogue = null;
            yield return new WaitForSecondsRealtime(1.1f);
            Require(advanced == 2 && disposableRoot == null, "disposed UI and pending AUTO are released");

            using (var subtitle = host.CreateDreamDialogueUi(rect, overlay.GetComponent<AudioSource>(), subtitles: true))
            {
                subtitle.ShowLine(Line(text + "\n" + text), () => { advanced++; subtitle.Hide(); });
                var initial = SubtitleGlyphPositions(subtitle.LineText);
                var initialText = subtitle.LineText.text;
                var initialColors = subtitle.LineText.canvasRenderer.GetMesh().colors32;
                Require(subtitle.LineText.cachedTextGenerator.lineCount >= 2 &&
                    initialColors.Count(color => color.a > 0) == 30 && !Get<bool>(subtitle.LineText, "cursorVisible"),
                    "full multiline layout shows only the first glyph before the second typing tick");
                yield return new WaitForSecondsRealtime(.35f);
                var typing = SubtitleGlyphPositions(subtitle.LineText);
                Require(subtitle.LineText.text == initialText && Mathf.Approximately(typing.x, initial.x) &&
                    Mathf.Approximately(typing.y, initial.y) && subtitle.LineText.canvasRenderer.GetMesh().colors32.Count(color => color.a > 0) > 30,
                    "later glyphs appear without recentering the first glyph");
                Click(subtitle.Root, "Subtitle Surface");
                Require(advanced == 2 && Get<bool>(subtitle.LineText, "cursorVisible"),
                    "first pointer click reveals the complete subtitle and inline cursor");
                var rest = SubtitleGlyphPositions(subtitle.LineText);
                Require(subtitle.LineText.text == initialText && Mathf.Approximately(rest.x, initial.x) &&
                    Mathf.Approximately(rest.y, initial.y), "cursor reveal does not change the completed layout");
                Debug.Log($"LOVEPLUS_DREAM_SUBTITLE_LAYOUT_OK: first glyph=({initial.x:F3},{initial.y:F3}), lines={subtitle.LineText.cachedTextGenerator.lineCount}");
                var min = rest.z;
                var max = rest.z;
                var until = Time.realtimeSinceStartup + .4f;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null;
                    var glyphs = SubtitleGlyphPositions(subtitle.LineText);
                    Require(Mathf.Approximately(glyphs.x, rest.x) && Mathf.Approximately(glyphs.y, rest.y),
                        "body glyphs stay stationary during the cursor cycle");
                    min = Mathf.Min(min, glyphs.z);
                    max = Mathf.Max(max, glyphs.z);
                }
                Require(max - min > LovePlusNextIndicatorAnimator.VerticalTravel * .6f,
                    "the rendered triangle moves along the subtitle's vertical axis");
                Debug.Log($"LOVEPLUS_DREAM_SUBTITLE_CURSOR_OK: rendered travel={max - min:F3}");
                Click(subtitle.Root, "Subtitle Surface");
                Require(advanced == 3 && subtitle.LineText.text.Length == 0 && !subtitle.IsVisible,
                    "second pointer click clears the line and advances once");
            }

            overlay.SetActive(false);
            var originalSibling = template.transform.GetSiblingIndex();
            var wasVisible = template.activeSelf;
            template.transform.SetAsLastSibling();
            var originalAdvanced = 0;
            original.SetTypewriterSpeed(1);
            original.ShowScenarioLine(Line(text), () => originalAdvanced++);
            yield return null;
            Click(template.transform, "Advance Dialogue");
            Require(originalAdvanced == 0, "template first click still types");
            Click(template.transform, "Advance Dialogue");
            Require(originalAdvanced == 1, "template buttons still advance after dream disposal");
            original.PrepareForScenarioLoad();
            original.SetTypewriterSpeed(30);
            template.SetActive(wasVisible);
            template.transform.SetSiblingIndex(originalSibling);
        }

        private static Vector3 SubtitleGlyphPositions(Text label)
        {
            Canvas.ForceUpdateCanvases();
            var vertices = label.canvasRenderer.GetMesh().vertices;
            for (var index = vertices.Length - 3; index >= 0; index -= 3)
            {
                var area = Vector3.Cross(vertices[index + 1] - vertices[index], vertices[index + 2] - vertices[index]);
                if (area.sqrMagnitude > .01f) return new Vector3(vertices[0].x, vertices[0].y, vertices[index].y);
            }
            throw new InvalidOperationException("Subtitle has no visible mesh triangles.");
        }

        private static SceneDialogueLine Line(string text)
        {
            // Build through the same public binding API as runtime SceneData.
            // SceneDialogueLine exposes read-only properties outside its assembly.
            var source = new SceneDataObject
            {
                id = "dream-dialogue-ui-fixture",
                texts = new[]
                {
                    new SceneDataText { index = 0, value = "高嶺 愛花" },
                    new SceneDataText { index = 1, value = text }
                },
                records = new[]
                {
                    new SceneDataRecord
                    {
                        id = "line-0", index = 0, kind = "dialogue",
                        speaker_text_index = 0, dialogue_text_index = 1
                    }
                }
            };
            return new SceneDataPresentationBinding(source).RequireDialogueRecord(0);
        }

        private static void Click(Transform root, string name)
        {
            Render();
            var button = root.GetComponentsInChildren<Button>().Single(item => item.name == name);
            var rect = (RectTransform)button.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Require(hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button,
                "screen raycast hits " + name + "; actual=" + string.Join(",", hits.Select(hit => hit.gameObject.name)));
            Require(button.IsInteractable(), name + " is interactable");
            pointer.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }

        private static void Render()
        {
            typeof(CanvasScaler).GetMethod("Handle", Private).Invoke(canvas.GetComponent<CanvasScaler>(), null);
            Canvas.ForceUpdateCanvases();
            camera.Render();
        }

        private static void Capture(string name)
        {
            Render();
            var previous = RenderTexture.active;
            var pixels = new Texture2D(720, 1592, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 720, 1592), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(pixels); }
        }

        private static T Get<T>(object instance, string name) => (T)instance.GetType().GetField(name, Private).GetValue(instance);
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException("Dream dialogue UI: " + message); }

        private static void Finish()
        {
            if (stopping) return;
            stopping = true;
            EditorApplication.update -= Tick;
            dialogue?.Dispose(); dialogue = null;
            if (camera != null) { camera.targetTexture = null; UnityEngine.Object.Destroy(camera.gameObject); }
            if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); }
            if (overlay != null) UnityEngine.Object.Destroy(overlay);
            EditorApplication.isPlaying = false;
        }
    }
}
