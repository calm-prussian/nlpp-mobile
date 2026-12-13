using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTitleBackgroundStressSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public static void RunFromCommandLine()
        {
            var folder = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_STRESS_OUTPUT") ??
                "build/title-finish-20261116");
            Directory.CreateDirectory(folder);
            var samples = new List<object>();
            string failure = null;
            var holder = new GameObject("Title extension stress fixture"); holder.SetActive(false);
            var viewport = new GameObject("Title stress viewport", typeof(RectTransform)).GetComponent<RectTransform>();
            var layer = new GameObject("Title stress extension", typeof(RectTransform));
            layer.transform.SetParent(viewport, false);
            var extension = layer.AddComponent<LovePlusTitleBackgroundExtension>();
            try
            {
                var bootstrap = holder.AddComponent<LovePlusDemoBootstrap>();
                var title = holder.AddComponent<LovePlusTitlePresentationController>();
                var flow = (LovePlusTitleNativeFlow)typeof(LovePlusTitlePresentationController).GetField("flow", Private).GetValue(title);
                var pack = JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(File.ReadAllText("unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json"));
                viewport.sizeDelta = new Vector2(240, 320);
                extension.Initialize(viewport, title, pack.state_a.native_height);
                foreach (var asset in pack.backgrounds)
                {
                    var args = new object[] { asset, viewport, "Stress BG" + asset.variant, null };
                    typeof(LovePlusDemoBootstrap).GetMethod("CreateOriginalTitleBackgroundVariantVisual", Private).Invoke(bootstrap, args);
                    extension.RegisterTheme(asset, (GameObject)args[3]);
                }
                var tilesField = typeof(LovePlusTitleBackgroundExtension).GetField("tiles", Private);
                int PoolCount() => ((List<UnityEngine.UI.Image>)tilesField.GetValue(extension)).Count;
                var shapes = new[] { new Vector2(240, 320), new Vector2(240, 426.6667f), new Vector2(240, 520),
                    new Vector2(240, 533.3333f), new Vector2(240, 560), new Vector2(240, 240),
                    new Vector2(240, 200), new Vector2(480, 1800) };
                foreach (var asset in pack.backgrounds)
                {
                    flow.Enter(new DateTime(2026, 5, 18), false, asset.variant);
                    foreach (var shape in shapes)
                    {
                        viewport.sizeDelta = shape; viewport.ForceUpdateRectTransforms(); extension.RefreshNow();
                        Need(extension.ActiveVariant == asset.variant, "Theme has no fullscreen extension: BG" + asset.variant);
                        Need(Mathf.Abs(extension.BackdropArea - shape.x * shape.y) < 1f, "Backdrop leaves uncovered area.");
                        Need(extension.ActiveTileCount > 0, "Backdrop grid is missing.");
                    }
                    var pool = PoolCount();
                    for (var visit = 0; visit < 10; visit++)
                    foreach (var shape in shapes)
                    {
                        viewport.sizeDelta = shape; viewport.ForceUpdateRectTransforms(); extension.RefreshNow();
                    }
                    Need(PoolCount() == pool, "Repeated resize creates new grid objects after warming the largest view.");
                    viewport.sizeDelta = new Vector2(240, 533.3333f); viewport.ForceUpdateRectTransforms();
                    for (var warm = 0; warm < 64; warm++) extension.RefreshNow();
                    var milliseconds = new double[256];
                    var before = GC.GetAllocatedBytesForCurrentThread();
                    for (var index = 0; index < milliseconds.Length; index++)
                    {
                        var start = Stopwatch.GetTimestamp(); extension.RefreshNow();
                        milliseconds[index] = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
                    }
                    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                    Array.Sort(milliseconds);
                    samples.Add(new { variant = asset.variant, shapes = shapes.Length, resizeVisits = 10,
                        pool, activeTiles = extension.ActiveTileCount, calls = milliseconds.Length,
                        allocatedBytes = allocated, medianMilliseconds = milliseconds[128], p95Milliseconds = milliseconds[243] });
                }
                var sprites = ((List<Sprite>)typeof(LovePlusTitleBackgroundExtension).GetField("derivedSprites", Private).GetValue(extension)).ToArray();
                Need(sprites.Length == 18, "Eight Title backgrounds did not share their cropped source sprites.");
                // EditMode fixtures do not run normal MonoBehaviour lifecycle.
                // Invoke disposal explicitly; the PlayMode matrix separately
                // verifies automatic scene-exit retirement.
                typeof(LovePlusTitleBackgroundExtension).GetMethod("OnDestroy", Private).Invoke(extension, null);
                UnityEngine.Object.DestroyImmediate(viewport.gameObject);
                Need(sprites.All(sprite => sprite == null), "Derived grid sprites survived their Title owner.");
            }
            catch (Exception exception) { failure = exception.ToString(); }
            finally
            {
                if (viewport != null) UnityEngine.Object.DestroyImmediate(viewport.gameObject);
                UnityEngine.Object.DestroyImmediate(holder);
            }
            File.WriteAllText(Path.Combine(folder, "background-stress.json"), JsonConvert.SerializeObject(new
            {
                passed = failure == null, failure, samples,
                scope = "Eight production background extensions, repeated viewport changes, pooled tile count and cropped-sprite retirement. Timing/allocations measure synchronous extension layout only in desktop Editor, not model animation, GPU rendering or mobile FPS."
            }, Formatting.Indented));
            UnityEngine.Debug.Log(failure == null ? "LOVEPLUS_TITLE_BACKGROUND_STRESS_OK" : "LOVEPLUS_TITLE_BACKGROUND_STRESS_FAILED: " + failure);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
