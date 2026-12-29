using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusRenewalFeedbackHdSmokeTest
    {
        private static int checks;
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            try
            {
                Run();
                Debug.Log("LOVEPLUS_RENEWAL_FEEDBACK_HD_OK checks=" + checks + " natural_scene=0");
                EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        private static void Run()
        {
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            var previousTarget = RenderTexture.active;
            var output = Path.GetFullPath("Builds/Validation/renewal-hd-adapters");
            Directory.CreateDirectory(output);
            try
            {
                foreach (var height in new[] { 1280, 1600 })
                {
                    var root = new GameObject("Renewal feedback fixture", typeof(RectTransform), typeof(Canvas));
                    var cameraHost = new GameObject("Renewal feedback camera", typeof(Camera));
                    var target = new RenderTexture(720, height, 24);
                    var pixels = new Texture2D(720, height, TextureFormat.RGB24, false);
                    try
                    {
                        var camera = cameraHost.GetComponent<Camera>();
                        camera.transform.position = new Vector3(0, 0, -10);
                        camera.orthographic = true; camera.orthographicSize = height / 6f;
                        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.35f, .43f, .50f);
                        camera.targetTexture = target; camera.cullingMask = 1 << 30;
                        var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
                        ((RectTransform)root.transform).sizeDelta = new Vector2(240, height / 3f);
                        for (var girl = 0; girl < 3; girl++)
                        {
                            var viewRoot = new GameObject("Renewal feedback", typeof(RectTransform), typeof(LovePlusRenewalFeedbackUi));
                            viewRoot.transform.SetParent(root.transform, false);
                            try
                            {
                                var view = viewRoot.GetComponent<LovePlusRenewalFeedbackUi>();
                                var voices = new LovePlusRenewalVoiceCatalog(2);
                                var sounds = new List<uint>();
                                view.Initialize(voices, sounds.Add);
                                var touch = new LovePlusRenewalTouchOwner(girl, 0, 0, false, voices);
                                var romantic = new LovePlusRenewalTutorialRomanticSession(girl, 2, 0, voices);
                                var tutorialKiss = new LovePlusRenewalTutorialKissSession(girl, voices);
                                var context = new LovePlusRenewalOrdinaryContext(0, false, true, new DateTime(2026, 10, 30, 12, 0, 0), 10, 100, 0);
                                var ordinaryKiss = new LovePlusRenewalOrdinaryKissSession(girl, 3, 0, touch.Score, romantic.Gauge, context, voices);
                                var snapshot = JsonConvert.SerializeObject(new { touch = touch.Snapshot, romantic, tutorialKiss, ordinaryKiss, rng = voices.RandomState });
                                for (var stage = 0; stage < 4; stage++)
                                {
                                    view.Present(2, girl, touch, stage == 1 ? romantic : null, stage == 2 ? tutorialKiss : stage == 3 ? ordinaryKiss : null);
                                    var hearts = viewRoot.GetComponentsInChildren<RawImage>(true).Where(image => image.name.StartsWith("Original heart ")).ToArray();
                                    Need(hearts.Count(image => image.gameObject.activeSelf) == (stage == 0 ? 0 : stage == 1 ? romantic.Kisses : stage == 2 ? 1 : ordinaryKiss.Budget),
                                        "Texture adapter changed native heart visibility.");
                                    var graphics = viewRoot.GetComponentsInChildren<RawImage>(true);
                                    Need(graphics.Length == 5 && graphics.All(image => image is LovePlusHighDefinitionUiRawImage && !image.raycastTarget),
                                        "Renewal heart icons bypass the shared HD adapter.");
                                    VerifyQuality(graphics.Cast<Graphic>().ToArray());
                                    Need(JsonConvert.SerializeObject(new { touch = touch.Snapshot, romantic, tutorialKiss, ordinaryKiss, rng = voices.RandomState }) == snapshot,
                                        "A display/quality refresh advanced a session, consumed voice RNG or fabricated a result.");
                                    Capture("girl" + girl + "-stage" + stage);
                                }
                                if (girl == 0)
                                {
                                    VerifyTouchFeedback(view, touch, voices, sounds, camera, Capture);
                                    VerifyRomanticFeedback(view, romantic, camera, Capture);
                                    VerifyKissFeedback(view, romantic, sounds, camera, Capture);
                                }
                            }
                            finally { UnityEngine.Object.DestroyImmediate(viewRoot); }
                        }
                        VerifyTutorialArrows(root.transform);
                        Capture("tutorial-arrows");

                        void Capture(string name)
                        {
                            foreach (var node in root.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
                            Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                            File.WriteAllBytes(Path.Combine(output, name + "-720x" + height + ".png"), pixels.EncodeToPNG());
                        }
                    }
                    finally
                    {
                        cameraHost.GetComponent<Camera>().targetTexture = null; RenderTexture.active = previousTarget;
                        UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(cameraHost);
                        UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
                    }
                }
            }
            finally { RenderTexture.active = previousTarget; LovePlusHighDefinitionUi.SetEnabled(previousHd); }
        }

        private static void VerifyRomanticFeedback(LovePlusRenewalFeedbackUi view,
            LovePlusRenewalTutorialRomanticSession romantic, Camera camera, Action<string> capture)
        {
            var sessionType = typeof(LovePlusRenewalTutorialRomanticSession);
            var viewType = typeof(LovePlusRenewalFeedbackUi);
            var elapsed = sessionType.GetField("elapsed", Private);
            var finalSeconds = sessionType.GetField("finalSeconds", Private);
            var advance = viewType.GetMethod("AdvanceRomanticHud", Private);
            var art = view.GetComponent<LovePlusOriginalLayoutUi>();
            void Advance(float seconds)
            {
                art.Advance(seconds);
                advance.Invoke(view, new object[] { seconds });
            }
            RectTransform Pane(string name) => view.GetComponentsInChildren<RectTransform>(true)
                .Single(node => node.name == name);
            void Present() => view.Present(0, 0, null, romantic, null);
            elapsed.SetValue(romantic, (double)romantic.DurationSeconds * .38);
            sessionType.GetProperty(nameof(romantic.Gauge)).SetValue(romantic, 246f);
            view.ResetStage();
            Present();
            Advance(1.2f);
            var fill = Pane("time_gauge_ba_01");
            var reserve = Pane("f_gauge_bar");
            var pin = Pane("time_gauge_pin_0");
            var liquid = Pane("skinship_obj_gau").GetComponent<Image>();
            Need(fill.pivot == new Vector2(0, .5f) && reserve.pivot == new Vector2(1, .5f) &&
                fill.anchoredPosition.y == reserve.anchoredPosition.y &&
                pin.localScale.y > 1 && view.GetComponentsInChildren<Text>().Length == 0,
                "The blue fill, reserve or heart pin did not follow the original clock interior.");
            Need(((Color32)liquid.color).Equals(new Color32(252, 148, 155, 255)),
                "Two earned lips did not select the original pink palette.");
            capture("romantic-clock");

            var before = reserve.sizeDelta.x;
            finalSeconds.SetValue(romantic, romantic.FinalSeconds + 5f);
            view.ShowTimeBonus(5);
            Present();
            Advance(.47f);
            var star = Pane("romantic_pts_time_00");
            var number = Pane("bonus_10_ani");
            Need(star.anchoredPosition == new Vector2(176, -14) && reserve.sizeDelta.x == before &&
                Mathf.Abs(star.parent.InverseTransformPoint(number.position).y - star.anchoredPosition.y) < 2,
                "The reserve grew before the star finished at the clock cap.");
            capture("romantic-clock-bonus");
            Advance(.8f);
            Need(!star.gameObject.activeSelf && reserve.sizeDelta.x > before,
                "The reserve failed to extend after the bonus star was absorbed.");

            sessionType.GetField("finalPeriod", Private).SetValue(romantic, true);
            Present();
            var color = pin.GetComponent<Image>();
            var phase = (Color32)color.color;
            Advance(1f / 30f);
            Need(!phase.Equals((Color32)color.color) && ((Color32)color.color).Equals((Color32)fill.GetComponent<Image>().color) &&
                Mathf.Abs(Pane("kira_all").position.x - Pane("time_gauge_waku0").position.x) < .01f,
                "Golden Time did not flash the fill and pin in sync with the dial sparkles.");
            var bubbles = Pane("sk_pts_shabon");
            Advance(.63f);
            viewType.GetMethod("FitRomanticBubbles", Private).Invoke(view, null);
            var viewport = (RectTransform)view.GetComponentInParent<Canvas>().rootCanvas.transform;
            Need(bubbles.gameObject.activeSelf && bubbles.GetComponentsInChildren<Image>(true)
                .Count(image => image.name.StartsWith("skin_shabon") && image.rectTransform.pivot == Vector2.one * .5f) == 28 &&
                Vector3.Distance(bubbles.position, viewport.TransformPoint(viewport.rect.center)) < .01f,
                "Golden bubble quadrants are off-center in the viewport.");
            capture("romantic-clock-golden");

            var point = RectTransformUtility.WorldToScreenPoint(camera, view.transform.TransformPoint(new Vector3(0, -140)));
            int ActiveParticles(string texture) => view.GetComponentsInChildren<Image>()
                .Count(image => image.name == "eff_heart" && image.sprite != null && image.sprite.texture.name == texture);
            view.PlayRomanticTouchEffect(point, 4, 7);
            Advance(1f / 30f);
            Need(ActiveParticles("touch_eff_h01") == 1, "The positive stream did not emit one native red heart on its first update.");
            Advance(.2f);
            Need(ActiveParticles("touch_eff_h01") == 7, "The positive stream did not emit all seven red hearts.");
            view.PlayRomanticTouchEffect(point, 3, 1);
            Need(ActiveParticles("touch_eff_h03") == 1, "The warning did not use the original purple heart.");
            view.PlayRomanticTouchEffect(point, 5, 2);
            Advance(2f / 30f);
            Need(ActiveParticles("touch_eff_h02") == 2, "The negative stream did not use the original cracked blue hearts.");
            capture("romantic-heart-effects");
        }

        private static void VerifyKissFeedback(LovePlusRenewalFeedbackUi view,
            LovePlusRenewalTutorialRomanticSession romantic, List<uint> sounds, Camera camera, Action<string> capture)
        {
            var art = view.GetComponent<LovePlusOriginalLayoutUi>();
            var point = RectTransformUtility.WorldToScreenPoint(camera, view.transform.TransformPoint(new Vector3(0, -140)));
            int TouchEffects() => view.GetComponentsInChildren<RectTransform>().Count(node => node.name == "sk_pts_kiss_touch");
            view.PlayKissTouchEffect(point, 2);
            view.PlayKissTouchEffect(point, 0);
            Need(TouchEffects() == 2, "Charge and result effects did not start.");
            view.ClearKissChargeEffect();
            Need(TouchEffects() == 1, "Hand-off must clear only the looping kiss charge effect.");
            view.ClearKissChargeEffect();
            Need(TouchEffects() == 1, "Repeated release removed the result effect.");

            var icons = view.GetComponentsInChildren<RectTransform>().Where(node => node.name == "sk_pts_kiss_icon").ToArray();
            Need(icons.Length == romantic.Kisses && icons.Length > 0, "The decline fixture has no Romantic lips.");

            // Issue #37 regression: Romantic success interlude (1154, slot=6, gauge act06)
            // must hide synthesized heart backing + liquid once h_gauge_waku hits CLVI=0 at frame 50,
            // and FinishNativeRomanticSuccessInterlude must retire heartHud/romanticHud while keeping
            // earned kiss-lip icons active for the subsequent choice / decline (1177).
            var heartHud = view.GetComponentsInChildren<RectTransform>(true).Single(node => node.name == "Retail emotion gauge");
            var romanticHud = view.GetComponentsInChildren<RectTransform>(true).Single(node => node.name == "Retail Romantic HUD");
            var heartFrameWaku = view.GetComponentsInChildren<RectTransform>(true).Single(node => node.name == "h_gauge_waku");
            var heartMaskObj = heartHud.GetComponentsInChildren<RectTransform>(true)
                .Single(node => node.name == "skinship_obj" && node.parent != null && node.parent.parent != null && node.parent.parent.name == "sk_pts_gauge_mask");
            var viewType = typeof(LovePlusRenewalFeedbackUi);
            var playNativeGaugeExit = viewType.GetMethod("PlayNativeGaugeExit", Private);
            var finishRomanticSuccess = viewType.GetMethod("FinishNativeRomanticSuccessInterlude", Private);
            var syncGaugeVisibility = viewType.GetMethod("SyncGaugeExitVisibility", Private);
            var nativeTransitionReady = viewType.GetProperty("NativeKissTransitionReady", Private);
            var nativeDeclineReady = viewType.GetProperty("NativeKissDeclineReady", Private);
            bool IsNativeTransitionReady() => (bool)nativeTransitionReady.GetValue(view);
            bool IsNativeDeclineReady() => (bool)nativeDeclineReady.GetValue(view);
            view.PlayNativeTransition(6);
            playNativeGaugeExit.Invoke(view, new object[] { 6 });
            Need(!IsNativeTransitionReady() && heartFrameWaku.gameObject.activeSelf && heartMaskObj.gameObject.activeSelf,
                "Gauge exit act06 must start visible before reaching frame 50.");
            art.Advance(52f / 60f);
            syncGaugeVisibility.Invoke(view, null);
            Need(!heartFrameWaku.gameObject.activeSelf && !heartMaskObj.gameObject.activeSelf,
                "Synthesized heart backing/liquid remained visible as a thin vertical sliver after h_gauge_waku hid at frame 50.");
            Need(!IsNativeTransitionReady(), "Transition slot 6 must wait until both screen transition (98f) and gauge exit finish.");
            art.Advance(50f / 60f);
            syncGaugeVisibility.Invoke(view, null);
            Need(IsNativeTransitionReady(), "Transition slot 6 + gauge exit act06 did not become ready at final frame.");
            finishRomanticSuccess.Invoke(view, null);
            Need(!heartHud.gameObject.activeSelf && !romanticHud.gameObject.activeSelf,
                "Romantic success interlude left heartHud or romanticHud active during kiss choice prompt.");
            var postInterludeIcons = view.GetComponentsInChildren<RectTransform>().Where(node => node.name == "sk_pts_kiss_icon").ToArray();
            Need(postInterludeIcons.Length == romantic.Kisses,
                "FinishNativeRomanticSuccessInterlude hid earned kiss-lip icons needed for the choice prompt.");

            sounds.Clear();
            view.PlayNativeKissDecline();
            Need(!view.KissTransitionReady && !IsNativeDeclineReady() && sounds.SequenceEqual(new[] { 0x010003c9u }),
                "Decline must start the native lip acts and emit one group sound.");
            art.Advance(.15f);
            capture("kiss-decline");
            art.Advance(3f);
            Need(view.KissTransitionReady && IsNativeDeclineReady(), "The native decline acts did not release the barrier.");
        }

        private static void VerifyTouchFeedback(LovePlusRenewalFeedbackUi view, LovePlusRenewalTouchOwner touch,
            LovePlusRenewalVoiceCatalog voices, List<uint> sounds, Camera camera, Action<string> capture)
        {
            var advance = typeof(LovePlusRenewalFeedbackUi).GetMethod("AdvanceTouchFeedback", Private);
            var state = (LovePlusRenewalTouchState)typeof(LovePlusRenewalTouchOwner).GetField("state", Private).GetValue(touch);
            var frame = view.GetComponentsInChildren<RectTransform>(true).Single(node => node.name == "sk_pts_gauge_waku");
            var leftBacking = view.GetComponentsInChildren<RectTransform>(true).Single(node => node.name == "Heart backing left");
            var liquid = view.GetComponentsInChildren<Image>(true).Single(image => image.name == "skinship_obj_gau");
            var crowd = view.GetComponentsInChildren<Image>(true).Single(image => image.name == "hitome_08_00");
            var root = (RectTransform)view.transform;
            sounds.Clear();
            state.Budget = 5;
            view.ResetStage();
            foreach (var environment in new[] { 0, 1, 2 })
            {
                view.Present(4, environment, touch, null, null);
                var expected = new[] { new Color32(241, 81, 81, 255), new Color32(241, 159, 64, 255),
                    new Color32(118, 215, 136, 255) }[environment];
                var actual = (Color32)crowd.color;
                Need(actual.r == expected.r && actual.g == expected.g && actual.b == expected.b,
                    "The live crowd indicator did not select the original environment palette.");
            }
            var destination = (Vector2)root.InverseTransformPoint(frame.TransformPoint(new Vector3(0, -135)));
            Need(Mathf.Abs(root.InverseTransformPoint(leftBacking.position).y - destination.y) < 2f,
                "The heart backing separated vertically from the frame.");
            var art = view.GetComponent<LovePlusOriginalLayoutUi>();
            var finishStars = typeof(LovePlusRenewalFeedbackUi).GetMethod("FinishStarEntrances", Private);
            void Advance(float seconds)
            {
                art.Advance(seconds);
                finishStars.Invoke(view, null);
                advance.Invoke(view, new object[] { seconds, destination });
            }
            Need(sounds.SequenceEqual(new[] { 0x010003c6u }), "The star entrance did not open with one group cue.");
            Advance(.42f);
            Need(sounds.SequenceEqual(new[] { 0x010003c6u, 0x010003c8u }), "The first star did not settle separately.");
            Advance(1.8f);
            Need(sounds.Count == 6 && sounds.Skip(1).All(value => value == 0x010003c8),
                "Each of the five stars must emit its own settling cue once.");
            sounds.Clear();
            state.Score = 79;
            view.Present(2, 2, touch, null, null);
            Advance(2.7f);
            Need(sounds.Count == 0 && ((Color32)liquid.color).Equals(new Color32(255, 183, 76, 255)),
                "Sub-threshold gold gauge emitted a shake or used the wrong tint.");
            state.Score = 80;
            view.Present(2, 2, touch, null, null);
            Advance(1f / 30f);
            Need(sounds.SequenceEqual(new[] { 0x4100000bu }), "The first 80-point update failed to shake.");
            state.Score = 90;
            view.Present(2, 2, touch, null, null);
            Advance(1.4f);
            Need(sounds.Count == 1, "The 90-point tier reset the ongoing shake timer.");
            Advance(.11f);
            Need(sounds.Count == 2, "The higher shake tier failed to repeat.");
            capture("touch-gold");
            state.Score = 40;
            view.Present(2, 2, touch, null, null);
            Advance(1f / 30f);
            Need(((Color32)liquid.color).Equals(new Color32(180, 223, 250, 255)), "Falling gauge did not use the drain palette.");

            var screen = RectTransformUtility.WorldToScreenPoint(camera, root.TransformPoint(new Vector3(0, -140)));
            var randomBefore = voices.RandomState;
            state.State = 10;
            state.Reaction = 0;
            view.AnimateInitialTouch(screen, state);
            RectTransform[] Ring() => root.GetComponentsInChildren<RectTransform>()
                .Where(node => node.name == "skinship_pts_cmn").ToArray();
            Need(Ring().Length == 8 && voices.RandomState == randomBefore, "Best touch did not allocate its eight-heart ring without drawing early.");
            Advance(.27f);
            Need(Ring().Select(node => node.anchoredPosition).Distinct().Count() == 8 && voices.RandomState == randomBefore,
                "Touch hearts failed to expand around the tap before the hold draws.");
            Need(Ring().All(node => node.GetComponentInChildren<Image>().color.a > .5f),
                "The positive ring remained transparent after it expanded.");
            capture("touch-heart-ring");
            Advance(.65f);
            Need(Ring().Length == 0 && voices.RandomState != randomBefore, "Touch hearts did not fly out and retire.");
            state.Reaction = 2;
            view.AnimateInitialTouch(screen, state);
            Need(Ring().Length == 4, "Ordinary positive touch did not allocate a four-heart ring.");
        }

        private static void VerifyTutorialArrows(Transform parent)
        {
            var root = new GameObject("Tutorial arrows fixture", typeof(RectTransform), typeof(LovePlusRenewalTutorialUi));
            var owner = new LovePlusRenewalTutorialUiState();
            root.transform.SetParent(parent, false);
            var view = root.GetComponent<LovePlusRenewalTutorialUi>();
            view.Initialize(owner);
            Need(view.IsReady && owner.IsReady && owner.Phase == 0, "Cached original tutorial arrow did not initialize synchronously.");
            for (var i = 0; i < 3; i++) owner.SetVisible(i, true);
            var update = typeof(LovePlusRenewalTutorialUi).GetMethod("Update", Private);
            update.Invoke(view, null);
            var phase = owner.Phase;
            var images = root.GetComponentsInChildren<Image>(true);
            Need(images.Length == 3 && images.All(image => image is LovePlusHighDefinitionUiImage && !image.raycastTarget &&
                image.rectTransform.sizeDelta == new Vector2(32, 32)), "Tutorial arrows lost original size, HD adapter or input passthrough.");
            view.Paused = true; update.Invoke(view, null);
            VerifyQuality(images.Cast<Graphic>().ToArray());
            Need(owner.Phase == phase && Enumerable.Range(0, 3).All(owner.IsVisible), "Quality/paused refresh restarted tutorial phase or visibility.");
            // The parent owns this view until its capture and cleanup. Exercise
            // listener release separately without destroying the captured view.
            UnityEngine.Object.DestroyImmediate(view);
            owner.SetVisible(0, false);
            Need(owner.IsVisible(1) && owner.IsVisible(2), "Tutorial view release changed the owner.");
            owner.Dispose();
        }

        internal static void VerifyQuality(Graphic[] graphics)
        {
            const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
            var entriesField = typeof(LovePlusHighDefinitionUi).GetField("entries", StaticPrivate);
            var resourceEntriesField = typeof(LovePlusHighDefinitionUi).GetField("resourceEntries", StaticPrivate);
            var entriesByNameField = typeof(LovePlusHighDefinitionUi).GetField("entriesByName", StaticPrivate);
            var contentRootField = typeof(LovePlusHighDefinitionUi).GetField("contentRoot", StaticPrivate);
            var savedEntries = entriesField.GetValue(null);
            var savedResourceEntries = resourceEntriesField.GetValue(null);
            var savedEntriesByName = entriesByNameField.GetValue(null);
            var savedContentRoot = contentRootField.GetValue(null);
            var synthetic = new Texture2D(4, 4);
            var originals = graphics.Select(SourceTexture).ToArray();
            var matrices = graphics.Select(graphic => graphic.rectTransform.localToWorldMatrix).ToArray();
            var sizes = graphics.Select(graphic => graphic.rectTransform.sizeDelta).ToArray();
            var bounds = new LovePlusHighDefinitionUi.UvBounds { width = 1, height = 1 };
            var mappings = new Dictionary<Texture, LovePlusHighDefinitionUi.Entry>();
            foreach (var texture in originals) mappings[texture] = new LovePlusHighDefinitionUi.Entry { sourceBounds = bounds, targetBounds = bounds, Texture = synthetic };
            try
            {
                // No production asset is overwritten. Only the resolver's
                // in-memory fixture map is replaced and always restored.
                contentRootField.SetValue(null, LovePlus.Content.LovePlusResources.MountedRoot);
                resourceEntriesField.SetValue(null, new Dictionary<string, LovePlusHighDefinitionUi.Entry>(StringComparer.Ordinal));
                entriesByNameField.SetValue(null, new Dictionary<string, List<LovePlusHighDefinitionUi.Entry>>(StringComparer.Ordinal));
                entriesField.SetValue(null, mappings);
                for (var i = 0; i < 6; i++)
                {
                    var enabled = i % 2 == 0; LovePlusHighDefinitionUi.SetEnabled(enabled);
                    for (var image = 0; image < graphics.Length; image++)
                        Need(graphics[image].mainTexture == (enabled ? synthetic : originals[image]) && SourceTexture(graphics[image]) == originals[image] &&
                            graphics[image].rectTransform.localToWorldMatrix == matrices[image] && graphics[image].rectTransform.sizeDelta == sizes[image],
                            "Global HD selection changed original resource identity, logical dimensions or transform.");
                }
                entriesField.SetValue(null, new Dictionary<Texture, LovePlusHighDefinitionUi.Entry>());
                LovePlusHighDefinitionUi.SetEnabled(true);
                Need(graphics.Select(graphic => graphic.mainTexture).SequenceEqual(originals), "Missing HD did not fall back to original interaction art.");
            }
            finally
            {
                contentRootField.SetValue(null, savedContentRoot);
                resourceEntriesField.SetValue(null, savedResourceEntries);
                entriesByNameField.SetValue(null, savedEntriesByName);
                entriesField.SetValue(null, savedEntries);
                LovePlusHighDefinitionUi.SetEnabled(false);
                UnityEngine.Object.DestroyImmediate(synthetic);
            }
        }

        private static Texture SourceTexture(Graphic graphic) => graphic is RawImage raw ? raw.texture : ((Image)graphic).sprite.texture;
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
