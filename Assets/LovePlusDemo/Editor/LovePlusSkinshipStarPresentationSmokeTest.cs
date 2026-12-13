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
    /// <summary>Original star textures on an isolated model viewport; no character/gameplay substitution.</summary>
    public static class LovePlusSkinshipStarPresentationSmokeTest
    {
        private static int checks;
        private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            try
            {
                Run();
                Debug.Log("LOVEPLUS_STAR_PRESENTATION_OK checks=" + checks + " original_art=1 natural_scene=0");
                EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        private static void Run()
        {
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            var previousTarget = RenderTexture.active;
            var output = Path.GetFullPath("Builds/Validation/skinship-star");
            Directory.CreateDirectory(output);
            try
            {
                foreach (var height in new[] { 1280, 1600 })
                {
                    var cameraHost = new GameObject("Star fixture camera", typeof(Camera));
                    var canvasHost = new GameObject("Star fixture canvas", typeof(RectTransform), typeof(Canvas));
                    var target = new RenderTexture(720, height, 24);
                    var capture = new Texture2D(720, height, TextureFormat.RGB24, false);
                    try
                    {
                        var camera = cameraHost.GetComponent<Camera>();
                        camera.clearFlags = CameraClearFlags.SolidColor;
                        camera.backgroundColor = new Color(.16f, .19f, .24f);
                        camera.cullingMask = 1 << 30;
                        camera.targetTexture = target;
                        var canvas = canvasHost.GetComponent<Canvas>();
                        canvas.renderMode = RenderMode.ScreenSpaceCamera;
                        canvas.worldCamera = camera;
                        canvas.planeDistance = 1;
                        canvas.scaleFactor = 3;
                        var viewport = new Rect(36, height * .3f, 648, height * .66f);
                        var panel = new GameObject("Model viewport fixture", typeof(RectTransform), typeof(Image));
                        panel.transform.SetParent(canvasHost.transform, false);
                        var panelRect = (RectTransform)panel.transform;
                        panelRect.anchorMin = panelRect.anchorMax = Vector2.zero;
                        panelRect.pivot = Vector2.zero;
                        panelRect.anchoredPosition = viewport.position / canvas.scaleFactor;
                        panelRect.sizeDelta = viewport.size / canvas.scaleFactor;
                        panel.GetComponent<Image>().color = new Color(.35f, .43f, .50f);
                        panel.GetComponent<Image>().raycastTarget = false;
                        Canvas.ForceUpdateCanvases();

                        for (short variant = 0; variant <= 6; variant++)
                        {
                            var root = new GameObject("Original star presentation fixture", typeof(RectTransform), typeof(LovePlusSkinshipStarPresenter));
                            try
                            {
                                var presenter = root.GetComponent<LovePlusSkinshipStarPresenter>();
                                var paused = false;
                                var sounds = new List<uint>();
                                presenter.Initialize(canvas, () => viewport, () => paused, id => sounds.Add(id));
                                var game = new ScenarioGameState();
                                if (variant == 0) VerifyInvalidTextureBeforeState(presenter, game, sounds);
                                LovePlusHighDefinitionUi.SetEnabled(false);
                                var effect = presenter.Present(game, variant, false, -75, 113);
                                var expectedCount = variant <= 2 ? 1 : 3;
                                Need(presenter.ActiveEffects == 1 && root.GetComponentsInChildren<RawImage>().Length == expectedCount && sounds.Count == 0,
                                    "Star command did not create the expected particles or played disabled sound.");
                                var snapshot = JsonConvert.SerializeObject(game.CaptureSnapshot());
                                presenter.Advance(250);
                                var particles = effect.Particles.Where(p => p != null).ToArray();
                                var images = root.GetComponentsInChildren<RawImage>();
                                for (var i = 0; i < images.Length; i++)
                                {
                                    var image = images[i]; var particle = particles[i];
                                    var point = RectTransformUtility.WorldToScreenPoint(camera, image.rectTransform.position);
                                    var expected = viewport.position + new Vector2((.5f + particle.X / 240) * viewport.width, (.5f + particle.Y / 320) * viewport.height);
                                    Need(Vector2.Distance(point, expected) < .02f, "Particle screen position lost the model viewport transform.");
                                    var corners = new Vector3[4]; image.rectTransform.GetWorldCorners(corners);
                                    var width = Vector2.Distance(RectTransformUtility.WorldToScreenPoint(camera, corners[0]), RectTransformUtility.WorldToScreenPoint(camera, corners[3]));
                                    var expectedWidth = particle.Width * viewport.width / 240 * particle.Scale;
                                    Need(Mathf.Abs(width - expectedWidth) < .02f && image is LovePlusHighDefinitionUiRawImage && !image.raycastTarget,
                                        "Particle logical dimensions, HD adapter or input passthrough changed.");
                                    Need(image.uvRect == LovePlusNativeSpriteUv.For(particle.Texture, (Texture2D)image.texture),
                                        "Star texture sampling includes TEXI power-of-two padding.");
                                }
                                var original = Capture("variant" + variant + "-original");
                                var transforms = images.Select(image => image.rectTransform.localToWorldMatrix).ToArray();
                                paused = true; presenter.Advance(500);
                                Need(effect.Seconds == .25f, "Pause advanced the star lifetime.");
                                LovePlusHighDefinitionUi.SetEnabled(true);
                                Need(effect.Seconds == .25f && JsonConvert.SerializeObject(game.CaptureSnapshot()) == snapshot &&
                                    images.Select(image => image.rectTransform.localToWorldMatrix).SequenceEqual(transforms),
                                    "HD refresh changed particle time, transform or game RNG.");
                                Need(images.All(image => LovePlusHighDefinitionUi.Resolve(image.texture) == null && image.mainTexture == image.texture),
                                    "This original-art fallback fixture unexpectedly has an HD mapping.");
                                var fallback = Capture("variant" + variant + "-hd-fallback");
                                Need(original.SequenceEqual(fallback), "Missing HD mapping changed original star pixels.");
                                VerifyMappedRefresh(images[0], effect, game, snapshot);
                                paused = false; presenter.Advance(750);
                                Need(effect.IsComplete && presenter.ActiveEffects == 0 && root.GetComponentsInChildren<RawImage>().Length == 0,
                                    "Exactly-one-second completion retained particles.");
                                var beforeInvalid = JsonConvert.SerializeObject(game.CaptureSnapshot());
                                Need(presenter.Present(game, short.MaxValue, true, 0, 0).IsComplete && sounds.SequenceEqual(new uint[] { 0x01000349 }) &&
                                    JsonConvert.SerializeObject(game.CaptureSnapshot()) == beforeInvalid, "Invalid variant changed RNG, particles or original sound semantics.");
                                presenter.Release(); presenter.Advance(100);
                                var rejected = false;
                                try { presenter.Present(game, 0, true, 0, 0); } catch (ObjectDisposedException) { rejected = true; }
                                Need(rejected && JsonConvert.SerializeObject(game.CaptureSnapshot()) == beforeInvalid,
                                    "Released presenter accepted another effect or consumed RNG.");
                            }
                            finally { UnityEngine.Object.DestroyImmediate(root); }
                        }

                        byte[] Capture(string name)
                        {
                            foreach (var node in canvasHost.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
                            Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                            capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); capture.Apply();
                            var bytes = capture.EncodeToPNG();
                            File.WriteAllBytes(Path.Combine(output, name + "-720x" + height + ".png"), bytes);
                            return bytes;
                        }
                    }
                    finally
                    {
                        cameraHost.GetComponent<Camera>().targetTexture = null;
                        RenderTexture.active = previousTarget;
                        UnityEngine.Object.DestroyImmediate(canvasHost);
                        UnityEngine.Object.DestroyImmediate(cameraHost);
                        UnityEngine.Object.DestroyImmediate(target);
                        UnityEngine.Object.DestroyImmediate(capture);
                    }
                }
            }
            finally { RenderTexture.active = previousTarget; LovePlusHighDefinitionUi.SetEnabled(previousHd); }
        }

        private static void VerifyMappedRefresh(RawImage image, LovePlusSkinshipStarEffect effect, ScenarioGameState game, string snapshot)
        {
            var field = typeof(LovePlusHighDefinitionUi).GetField("entries", PrivateStatic);
            var previousEntries = field.GetValue(null);
            var synthetic = new Texture2D(4, 4);
            try
            {
                var bounds = new LovePlusHighDefinitionUi.UvBounds { width = 1, height = 1 };
                field.SetValue(null, new Dictionary<Texture, LovePlusHighDefinitionUi.Entry> {
                    [image.texture] = new LovePlusHighDefinitionUi.Entry { sourceBounds = bounds, targetBounds = bounds, Texture = synthetic } });
                var transform = image.rectTransform.localToWorldMatrix;
                LovePlusHighDefinitionUi.SetEnabled(false);
                LovePlusHighDefinitionUi.SetEnabled(true);
                Need(image.mainTexture == synthetic && image.texture != synthetic && image.rectTransform.localToWorldMatrix == transform &&
                    effect.Seconds == .25f && JsonConvert.SerializeObject(game.CaptureSnapshot()) == snapshot,
                    "A supplied HD mapping reset particles, replaced the original identity or changed RNG.");
                LovePlusHighDefinitionUi.SetEnabled(false);
                Need(image.mainTexture == image.texture, "Global off did not restore original star texture.");
            }
            finally { field.SetValue(null, previousEntries); UnityEngine.Object.DestroyImmediate(synthetic); }
        }

        private static void VerifyInvalidTextureBeforeState(LovePlusSkinshipStarPresenter presenter, ScenarioGameState game, List<uint> sounds)
        {
            var cache = (Dictionary<uint, Texture2D>)typeof(LovePlusSkinshipStarPresenter)
                .GetField("textures", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(presenter);
            var bad = new Texture2D(1, 1); cache[0x550011] = bad;
            var before = JsonConvert.SerializeObject(game.CaptureSnapshot()); var rejected = false;
            try
            {
                try { presenter.Present(game, 0, true, 0, 0); } catch (InvalidOperationException) { rejected = true; }
                Need(rejected, "A texture with wrong original storage dimensions was accepted.");
                Need(JsonConvert.SerializeObject(game.CaptureSnapshot()) == before && sounds.Count == 0 && presenter.ActiveEffects == 0 &&
                    presenter.GetComponentsInChildren<RawImage>().Length == 0, "Invalid artwork consumed RNG, published sound or leaked a partial effect.");
            }
            finally { cache.Remove(0x550011); UnityEngine.Object.DestroyImmediate(bad); }
        }

        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
