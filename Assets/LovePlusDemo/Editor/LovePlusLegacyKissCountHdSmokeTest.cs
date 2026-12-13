using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLegacyKissCountHdSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try
            {
                Run();
                Debug.Log("LOVEPLUS_LEGACY_COUNT_HD_OK configurations=4 target_transitions=28");
                EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        private static void Run()
        {
            VerifyNativeUvContract();
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            var previousTarget = RenderTexture.active;
            var output = Path.GetFullPath("Builds/Validation/legacy-count-hd");
            Directory.CreateDirectory(output);
            try
            {
                foreach (var height in new[] { 1280, 1600 })
                foreach (var firstScreen in new[] { false, true })
                {
                    var canvasHost = new GameObject("Count display fixture", typeof(RectTransform), typeof(Canvas));
                    var cameraHost = new GameObject("Count display camera", typeof(Camera));
                    var viewRoot = new GameObject("Original count display", typeof(RectTransform), typeof(LovePlusLegacyKissCountPresenter));
                    var target = new RenderTexture(720, height, 24);
                    var pixels = new Texture2D(720, height, TextureFormat.RGB24, false);
                    try
                    {
                        var camera = cameraHost.GetComponent<Camera>();
                        camera.transform.position = new Vector3(0, 0, -10);
                        camera.orthographic = true; camera.orthographicSize = height / 6f;
                        camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.35f, .43f, .50f);
                        camera.targetTexture = target; camera.cullingMask = 1 << 30;
                        var canvas = canvasHost.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
                        ((RectTransform)canvasHost.transform).sizeDelta = new Vector2(240, height / 3f);
                        var view = viewRoot.GetComponent<LovePlusLegacyKissCountPresenter>();
                        view.Initialize(canvas, firstScreen, () => throw new InvalidOperationException("Display fixture must not poll player points."), () => true);
                        var render = typeof(LovePlusLegacyKissCountPresenter).GetMethod("Render", BindingFlags.NonPublic | BindingFlags.Instance);
                        var steps = new ushort[] { 0, 99, 100, 499, 500, 250, 0 };
                        for (var step = 0; step < steps.Length; step++)
                        {
                            var points = steps[step]; view.State.SetTarget(points);
                            for (var frame = 0; frame < 620; frame++) view.State.Tick(1000f / 60);
                            render.Invoke(view, null);
                            Need(view.State.Current == points && view.UsesFirstOriginalScreen == firstScreen && view.State.Alpha == 1,
                                "Point/visibility state or selected original screen changed.");
                            var images = viewRoot.GetComponentsInChildren<RawImage>();
                            Need(images.Length == 10 && images.All(image => image is LovePlusHighDefinitionUiRawImage && !image.raycastTarget),
                                "Count-window artwork bypasses the public HD component or consumes input.");
                            var state = JsonConvert.SerializeObject(view.State);
                            LovePlusRenewalFeedbackHdSmokeTest.VerifyQuality(images.Cast<Graphic>().ToArray());
                            Need(JsonConvert.SerializeObject(view.State) == state && view.State.Hearts.Count(value => value) == points / 100,
                                "HD refresh altered count/heart/flip/alpha state.");
                            var scale = viewRoot.transform.localScale;
                            Need(scale == new Vector3(.6f, .6f, 1), "Texture quality changed the native 400-wide viewport adaptation.");
                            var fill = images.Single(image => image.name == "Original count layer 2");
                            Need(fill.uvRect == new Rect(0, 0, .25f, 1), "Gauge fill sampled transparent TEXI padding.");
                            if (points == 100 || points == 500 || points == 250) Capture(points);
                        }
                        view.State.SetTarget(99);
                        for (var frame = 0; frame < 620; frame++) view.State.Tick(1000f / 60);
                        view.State.SetTarget(100);
                        for (var frame = 0; frame < 12; frame++)
                        {
                            view.State.Tick(1000f / 60); render.Invoke(view, null);
                            var heart = viewRoot.GetComponentsInChildren<RawImage>().Single(image => image.name == "Original count layer 3").rectTransform;
                            Need(Mathf.Abs(heart.anchoredPosition.x + heart.sizeDelta.x * heart.localScale.x / 2 - 13) < .0001f,
                                "Original heart flip drifted away from its fixed center.");
                        }

                        void Capture(ushort points)
                        {
                            foreach (var node in canvasHost.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
                            Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                            File.WriteAllBytes(Path.Combine(output, "screen" + (firstScreen ? 1 : 0) + "-points" + points + "-720x" + height + ".png"), pixels.EncodeToPNG());
                        }
                    }
                    finally
                    {
                        cameraHost.GetComponent<Camera>().targetTexture = null; RenderTexture.active = previousTarget;
                        UnityEngine.Object.DestroyImmediate(viewRoot); UnityEngine.Object.DestroyImmediate(canvasHost);
                        UnityEngine.Object.DestroyImmediate(cameraHost); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
                    }
                }
            }
            finally { RenderTexture.active = previousTarget; LovePlusHighDefinitionUi.SetEnabled(previousHd); }
        }

        private static void VerifyNativeUvContract()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/native_sprite_uv.json"));
            foreach (var texture in proof["textures"])
            {
                var id = (uint)texture["resource"]; var size = texture["dimensions"];
                var original = new Texture2D((int)size[0], (int)size[1]);
                try
                {
                    var uv = proof["native_uv"].First(row => (uint)row["resource"] == id &&
                        row["input"].Values<float>().SequenceEqual(new float[] { 0, 0, 1, 1 }))["uv"].Values<float>().ToArray();
                    var native = new Rect(uv[0], 1 - uv[3], uv[4] - uv[0], uv[3] - uv[1]);
                    Need(LovePlusNativeSpriteUv.For(id, original) == native, "Generated sprite crop differs from original ARM UV submission.");
                }
                finally { UnityEngine.Object.DestroyImmediate(original); }
            }
        }
        private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
