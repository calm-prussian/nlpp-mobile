using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static void VerifyDeferredObentoPixels(Transform root, LovePlusLoverFoodManagerState manager,
            string name, bool replay, int width, int height)
        {
            var vm = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime;
            var proof = VerifyObentoPixelPair(host, output, vm, root, manager, name, replay, width, height,
                verifyRestored: LovePlusObentoCompositionProof.Enabled);
            if (replay) deferredObentoReplayPixels++; else deferredObentoLivePixels++;
            deferredObentoPixelProofs.Add(proof);
        }

        internal static JObject VerifyObentoPixelPair(LovePlusDemoBootstrap host, string output, ScenarioRuntime vm,
            Transform root, LovePlusLoverFoodManagerState manager, string name, bool replay, int width, int height,
            bool requireVisible = true, bool verifyRestored = false)
        {
            var before = JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
            var edibleNames = manager.Dishes.SelectMany(d => d.Parts).Where(p => !p.IsBody)
                .Select(p => "Loaded Model - " + LovePlusFoodPresentationResources.Get(p.ModelId).Path).ToArray();
            var edible = root.GetComponentsInChildren<LovePlusModelIdentity>()
                .Where(i => edibleNames.Contains(i.gameObject.name)).SelectMany(i => i.GetComponentsInChildren<Renderer>())
                .Where(r => r.enabled && r.gameObject.activeInHierarchy).Distinct().ToArray();
            Require(edible.Length > 0, "Obento has no actual edible model renderers.");
            var flags = edible.Select(r => r.forceRenderingOff).ToArray();
            var rect = new Rect();
            try
            {
                foreach (var renderer in edible) renderer.forceRenderingOff = true;
                LovePlusScenarioCapture.Capture(host, output, name + "-without-edible", width, height, camera =>
                {
                    var points = edible.SelectMany(r => Enumerable.Range(0, 8).Select(i =>
                    {
                        var b = r.bounds;
                        return camera.WorldToViewportPoint(b.center + Vector3.Scale(b.extents,
                            new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                    })).Where(p => p.z > 0).ToArray();
                    if (requireVisible) Require(points.Length > 0, "Obento is wholly behind the actual camera.");
                    if (points.Length > 0)
                        rect = Rect.MinMaxRect(Mathf.Clamp01(points.Min(p => p.x)) * width,
                            Mathf.Clamp01(points.Min(p => p.y)) * height, Mathf.Clamp01(points.Max(p => p.x)) * width,
                            Mathf.Clamp01(points.Max(p => p.y)) * height);
                });
            }
            finally { for (var i = 0; i < edible.Length; i++) edible[i].forceRenderingOff = flags[i]; }
            if (verifyRestored) LovePlusScenarioCapture.Capture(host, output, name + "-restored", width, height);
            var shown = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var hidden = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            var restored = verifyRestored ? new Texture2D(2, 2, TextureFormat.RGBA32, false) : null;
            var count = 0; var x0 = width; var y0 = height; var x1 = -1; var y1 = -1;
            int? restoredDrift = null;
            try
            {
                Require(shown.LoadImage(File.ReadAllBytes(Path.Combine(output, name + ".png"))) &&
                    hidden.LoadImage(File.ReadAllBytes(Path.Combine(output, name + "-without-edible.png"))) &&
                    shown.width == width && shown.height == height && hidden.width == width && hidden.height == height,
                    "Obento visibility pair is not a matching actual capture.");
                var a = shown.GetPixels32(); var b = hidden.GetPixels32();
                for (var y = Mathf.FloorToInt(rect.yMin); y < Mathf.CeilToInt(rect.yMax); y++)
                for (var x = Mathf.FloorToInt(rect.xMin); x < Mathf.CeilToInt(rect.xMax); x++)
                {
                    var at = y * width + x;
                    if (Math.Abs(a[at].r - b[at].r) + Math.Abs(a[at].g - b[at].g) + Math.Abs(a[at].b - b[at].b) <= 12) continue;
                    count++; x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y);
                }
                if (requireVisible) Require(count >= 64, "Original obento edible models have no visible pixels in the real scene: " + count);
                if (restored != null)
                {
                    Require(restored.LoadImage(File.ReadAllBytes(Path.Combine(output, name + "-restored.png"))) &&
                        restored.width == width && restored.height == height, "Restored obento capture is not the same viewport.");
                    var c = restored.GetPixels32(); var drift = 0;
                    for (var index = 0; index < a.Length; index++)
                        if (Math.Abs(a[index].r - c[index].r) + Math.Abs(a[index].g - c[index].g) + Math.Abs(a[index].b - c[index].b) > 12)
                            drift++;
                    Require(drift == 0, "Restoring edible renderers changed the same-frame scene: " + drift);
                    restoredDrift = drift;
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shown); UnityEngine.Object.DestroyImmediate(hidden);
                if (restored != null) UnityEngine.Object.DestroyImmediate(restored);
            }
            Require(before == JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot()), "Obento pixel capture changed VM/RNG state.");
            return JObject.FromObject(new { replay, name, width, height, edibleRenderers = edible.Length,
                changedPixels = count, visibleBounds = new[] { x0, y0, x1, y1 },
                expectedBounds = new[] { rect.xMin, rect.yMin, rect.xMax, rect.yMax },
                restorationChecked = verifyRestored, restoredDrift });
        }
    }
}
