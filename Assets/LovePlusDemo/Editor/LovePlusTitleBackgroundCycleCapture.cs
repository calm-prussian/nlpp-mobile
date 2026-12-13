using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Render production original-art backgrounds without the foreground UI.</summary>
    public static class LovePlusTitleBackgroundCycleCapture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int CaptureLayer = 30;
        private static readonly List<object> Samples = new List<object>();

        public static void RunSeamReviewFromCommandLine()
        {
            var output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_SEAM_OUTPUT") ??
                "build/title-spacing-seam-20261117/backgrounds");
            Directory.CreateDirectory(output);
            string failure = null;
            var samples = new List<object>();
            var previous = LovePlusHighDefinitionUi.Enabled;
            try
            {
                var pack = JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(File.ReadAllText(
                    "unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json"));
                foreach (var asset in pack.backgrounds.OrderBy(row => row.variant == 7 ? -1 : row.variant))
                foreach (var size in new[] { new Vector2Int(720, 1600), new Vector2Int(1216, 2688),
                             new Vector2Int(1536, 2048), new Vector2Int(2208, 1840), new Vector2Int(720, 2400) })
                foreach (var hd in new[] { true, false })
                {
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    using var stage = new Stage(asset, size.x, size.y, true, pack.state_a.native_height);
                    var file = $"BG{asset.variant:00}-{size.x}x{size.y}-{(hd ? "hd" : "native")}.png";
                    var frame = stage.Capture(60, Path.Combine(output, file));
                    var mismatches = asset.variant == 7 ? stage.LowerGridPeriodMismatches() : Array.Empty<float>();
                    samples.Add(new { file, frame.Digest, frame.OpaquePixels, mismatches });
                    Require(mismatches.Length == 0, "Original/extended Title grid breaks its five-pixel period: " +
                        file + " at y=" + string.Join(",", mismatches));
                }
            }
            catch (Exception exception) { failure = exception.ToString(); }
            finally { LovePlusHighDefinitionUi.SetEnabled(previous); }
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(
                new { passed = failure == null, failure, samples }, Formatting.Indented));
            Debug.Log(failure == null ? "LOVEPLUS_TITLE_SEAM_OK" : "LOVEPLUS_TITLE_SEAM_FAILED: " + failure);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        public static void RunBg00FinalCycleFromCommandLine()
        {
            var output = Path.GetFullPath("build/title-finish-20261116/bg00-cycle");
            Directory.CreateDirectory(output);
            string failure = null;
            var samples = new List<object>();
            try
            {
                var pack = JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(File.ReadAllText(
                    "unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json"));
                var asset = pack.backgrounds.Single(row => row.variant == 0);
                using var stage = new Stage(asset, 360, 800, true, pack.state_a.native_height);
                for (var frame = 0; frame < asset.animation.sections.pai1.frame_size; frame += 12)
                {
                    var file = $"{frame:0000}.png";
                    var sample = stage.Capture(frame, Path.Combine(output, file));
                    samples.Add(new { frame, file, sample.Digest, sample.OpaquePixels,
                        seconds = Math.Min(12, asset.animation.sections.pai1.frame_size - frame) / 60f });
                }
            }
            catch (Exception exception) { failure = exception.ToString(); }
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                { passed = failure == null, failure, samples }, Formatting.Indented));
            Debug.Log(failure == null ? "LOVEPLUS_TITLE_BG00_CYCLE_OK" : "LOVEPLUS_TITLE_BG00_CYCLE_FAILED: " + failure);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        public static void RunFinishMatrixFromCommandLine()
        {
            var output = Path.GetFullPath("build/title-finish-20261116/background-matrix");
            Directory.CreateDirectory(output);
            var samples = new List<object>();
            string failure = null;
            var previous = LovePlusHighDefinitionUi.Enabled;
            try
            {
                LovePlusHighDefinitionUi.SetEnabled(true);
                var pack = JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(File.ReadAllText(
                    "unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json"));
                var sizes = new[] { new Vector2Int(720, 1280), new Vector2Int(1080, 1920),
                    new Vector2Int(1080, 2340), new Vector2Int(1080, 2400), new Vector2Int(1080, 2520),
                    new Vector2Int(1536, 2048), new Vector2Int(1080, 1080), new Vector2Int(2208, 1840),
                    new Vector2Int(720, 1600) };
                foreach (var asset in pack.backgrounds)
                foreach (var size in sizes)
                {
                    using var stage = new Stage(asset, size.x, size.y, true, pack.state_a.native_height);
                    foreach (var frame in new[] { 60, asset.animation.sections.pai1.frame_size - 1 })
                    {
                        var file = $"BG{asset.variant:00}-{size.x}x{size.y}-{frame:0000}.png";
                        var sample = stage.Capture(frame, Path.Combine(output, file));
                        samples.Add(new { variant = asset.variant, size.x, size.y, frame, file, sample.Digest, sample.OpaquePixels });
                    }
                }
            }
            catch (Exception exception) { failure = exception.ToString(); }
            finally { LovePlusHighDefinitionUi.SetEnabled(previous); }
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            {
                passed = failure == null, failure, samples,
                scope = "Production eight-background renderer over nine physical viewport sizes, including square/fold and two animation phases. Require at least99.9% opaque pixels, rather than the previous95% allowance. No foreground/menu change or device claim."
            }, Formatting.Indented));
            Debug.Log(failure == null ? "LOVEPLUS_TITLE_BACKGROUND_MATRIX_OK" : "LOVEPLUS_TITLE_BACKGROUND_MATRIX_FAILED: " + failure);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        public static void RunOrnamentReviewFromCommandLine()
        {
            var output = Path.GetFullPath("build/title-art-20261116/captures");
            Directory.CreateDirectory(Path.Combine(output, "keyframes"));
            var enabled = LovePlusHighDefinitionUi.Enabled;
            string failure = null;
            var cycles = new List<object>();
            var keys = new List<object>();
            try
            {
                LovePlusTitleOrnamentArtSmokeTest.Validate();
                var pack = JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(File.ReadAllText(
                    "unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json"));
                foreach (var variant in pack.backgrounds.Select(asset => asset.variant).Concat(new[] { -1 }))
                {
                    var asset = pack.backgrounds.Single(row => row.variant == (variant < 0 ? 7 : variant));
                    var common = variant < 0;
                    var tag = common ? "Common" : $"BG{variant:00}";
                    var length = common ? 720 : asset.animation.sections.pai1.frame_size;
                    var folder = Path.Combine(output, "cycles", tag);
                    Directory.CreateDirectory(folder);
                    using (var stage = new Stage(asset, 360, 800, true, pack.state_a.native_height))
                    {
                        if (common) stage.AddCommonMarks(pack.common_background.highlight_marks);
                        for (var frame = 0; frame < length; frame += 12)
                        {
                            var digests = new List<string>();
                            string signature = null;
                            foreach (var hd in new[] { false, true })
                            {
                                LovePlusHighDefinitionUi.SetEnabled(hd);
                                var file = $"{frame:0000}-{(hd ? "hd" : "native")}.png";
                                var result = stage.Capture(frame, Path.Combine(folder, file));
                                digests.Add(result.Digest);
                                if (signature == null) signature = stage.PaneSignature();
                                else Require(signature == stage.PaneSignature(), "HD changed layout, color, alpha or texture-pattern frame: " + tag + "@" + frame);
                            }
                            cycles.Add(new { variant, frame, durationSeconds = Math.Min(12, length - frame) / 60f, digests });
                        }
                    }
                    using (var stage = new Stage(asset, 720, 1600, true, pack.state_a.native_height))
                    {
                        if (common) stage.AddCommonMarks(pack.common_background.highlight_marks);
                        foreach (var frame in new[] { 0, 60, 150, 360, 600, length - 1 }.Distinct())
                        foreach (var hd in new[] { false, true })
                        {
                            LovePlusHighDefinitionUi.SetEnabled(hd);
                            var file = $"{tag}-{frame:0000}-{(hd ? "hd" : "native")}.png";
                            var result = stage.Capture(frame % length, Path.Combine(output, "keyframes", file));
                            keys.Add(new { variant, frame, hd, file, result.Digest, result.OpaquePixels });
                        }
                    }
                }
            }
            catch (Exception exception) { failure = exception.ToString(); }
            finally { LovePlusHighDefinitionUi.SetEnabled(enabled); }
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            {
                passed = failure == null, failure, originalFramesPerSecond = 60, sampleStep = 12,
                scope = "Eight production backgrounds, plus original common highlight component isolated over BG07. HD toggle must preserve pane transforms/colors/alpha/sprite identity at every sampled frame. Complete loops, paired same-frame original/HD pixels; no natural selection or character claim.",
                cycles, keys
            }, Formatting.Indented));
            Debug.Log(failure == null ? "LOVEPLUS_TITLE_ORNAMENT_VISUAL_OK" : "LOVEPLUS_TITLE_ORNAMENT_VISUAL_FAILED: " + failure);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        public static void RunGridReviewFromCommandLine()
        {
            var output = Path.GetFullPath("build/title-grid-20261116/background-review");
            Directory.CreateDirectory(output);
            var enabled = LovePlusHighDefinitionUi.Enabled;
            string failure = null;
            var samples = new List<object>();
            try
            {
                var pack = JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(File.ReadAllText(
                    "unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json"));
                foreach (var asset in pack.backgrounds)
                {
                    var variant = asset.variant;
                    using var stage = new Stage(asset, 720, 1280, true, pack.state_a.native_height);
                    foreach (var hd in new[] { false, true })
                    {
                        LovePlusHighDefinitionUi.SetEnabled(hd);
                        var file = $"BG{variant:00}-{(hd ? "hd" : "native")}.png";
                        var result = stage.Capture(60, Path.Combine(output, file));
                        samples.Add(new { variant, hd, file, result.Digest, result.OpaquePixels });
                    }
                }
            }
            catch (Exception exception) { failure = exception.ToString(); }
            finally { LovePlusHighDefinitionUi.SetEnabled(enabled); }
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(
                new { passed = failure == null, failure, samples }, Formatting.Indented));
            Debug.Log(failure == null ? "LOVEPLUS_TITLE_GRID_VISUAL_OK" : "LOVEPLUS_TITLE_GRID_VISUAL_FAILED: " + failure);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        public static void RunFromCommandLine()
        {
            var output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_TITLE_BACKGROUND_CAPTURE_OUTPUT") ??
                "build/title-completion-20261116/backgrounds");
            Directory.CreateDirectory(output);
            string failure = null;
            Samples.Clear();
            try { Run(output); }
            catch (Exception exception) { failure = exception.ToString(); }
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            {
                passed = failure == null, failure, samples = Samples,
                scope = "Actual production Title background builder/BCLAN and phone extension rendered in an isolated EditMode canvas. Three full loops at 360x800 sampled every12 original60Hz frames; eight native240x320 backgrounds at requested frames0/60/150/360. No TitleGirl, logo, common cross or gameplay source-selection claim."
            }, Formatting.Indented));
            Debug.Log((failure == null ? "LOVEPLUS_TITLE_BACKGROUND_CAPTURE_OK: " :
                "LOVEPLUS_TITLE_BACKGROUND_CAPTURE_FAILED: " + failure + " ") + output);
            EditorApplication.Exit(failure == null ? 0 : 1);
        }

        private static void Run(string output)
        {
            var packPath = "unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json";
            var pack = JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(File.ReadAllText(packPath));
            File.WriteAllText(Path.Combine(output, "source.json"), JsonConvert.SerializeObject(new
            {
                pack = packPath, sha256 = Digest(File.ReadAllBytes(packPath)),
                cycleVariants = new[] { 7, 5, 11 }, nativeVariants = pack.backgrounds.Select(asset => asset.variant),
                originalFramesPerSecond = 60, samplingStep = 12
            }, Formatting.Indented));
            foreach (var variant in new[] { 7, 5, 11 })
            {
                var asset = pack.backgrounds.Single(row => row.variant == variant);
                var folder = Path.Combine(output, "cycles", "BG" + variant.ToString("00"));
                Directory.CreateDirectory(folder);
                using var stage = new Stage(asset, 360, 800, true, pack.state_a.native_height);
                var frames = new List<object>();
                var digests = new HashSet<string>();
                var maximumOrnaments = 0;
                for (var frame = 0; frame < asset.animation.sections.pai1.frame_size; frame += 12)
                {
                    var file = "frame-" + frame.ToString("0000") + ".png";
                    var sample = stage.Capture(frame, Path.Combine(folder, file));
                    maximumOrnaments = Math.Max(maximumOrnaments, sample.VisibleOrnaments);
                    digests.Add(sample.Digest);
                    frames.Add(new { file, frame, delaySeconds = Math.Min(12,
                        asset.animation.sections.pai1.frame_size - frame) / 60f,
                        sample.VisibleOrnaments, sample.OpaquePixels, sample.Digest });
                }
                Require(digests.Count > 1, "Original background cycle did not change visible pixels: BG" + variant);
                Require(maximumOrnaments > 0, "No original ornament was visible during the cycle: BG" + variant);
                File.WriteAllText(Path.Combine(folder, "frames.json"), JsonConvert.SerializeObject(new
                {
                    variant, sourceFrameCount = asset.animation.sections.pai1.frame_size,
                    sourceFramesPerSecond = 60, sampleFramesPerSecond = 5,
                    width = 360, height = 800, uniqueFrames = digests.Count, frames
                }, Formatting.Indented));
                Samples.Add(new { kind = "full-loop", variant, frames = frames.Count,
                    originalFrameCount = asset.animation.sections.pai1.frame_size,
                    uniqueFrames = digests.Count, maximumOrnaments, folder });
            }
            var native = Path.Combine(output, "native");
            Directory.CreateDirectory(native);
            foreach (var asset in pack.backgrounds)
            {
                using var stage = new Stage(asset, 240, 320, false, pack.state_a.native_height);
                foreach (var requested in new[] { 0, 60, 150, 360 })
                {
                    var frame = requested % asset.animation.sections.pai1.frame_size;
                    var name = $"BG{asset.variant:00}-frame{requested:0000}.png";
                    var sample = stage.Capture(frame, Path.Combine(native, name));
                    Samples.Add(new { kind = "native-frame", variant = asset.variant, requestedFrame = requested,
                        sampledFrame = frame, sample.VisibleOrnaments, sample.OpaquePixels, sample.Digest, file = name });
                }
            }
        }

        private readonly struct FrameSample
        {
            public FrameSample(int ornaments, int opaquePixels, string digest)
            { VisibleOrnaments = ornaments; OpaquePixels = opaquePixels; Digest = digest; }
            public int VisibleOrnaments { get; }
            public int OpaquePixels { get; }
            public string Digest { get; }
        }

        private sealed class Stage : IDisposable
        {
            private readonly GameObject holder, canvasObject, cameraObject;
            private readonly Canvas canvas;
            private readonly Camera camera;
            private readonly RectTransform viewport;
            private readonly RenderTexture target;
            private readonly Texture2D pixels;
            private readonly GameObject original;
            private readonly LovePlusBclanPanePlayer player;
            private readonly LovePlusTitleBackgroundExtension extension;
            private readonly LovePlusTitleBackgroundAsset asset;
            private LovePlusBclanPanePlayer commonPlayer;

            public Stage(LovePlusTitleBackgroundAsset value, int width, int height, bool extend, float nativeHeight)
            {
                asset = value;
                holder = new GameObject("Background-only capture host"); holder.SetActive(false);
                var bootstrap = holder.AddComponent<LovePlusDemoBootstrap>();
                var title = holder.AddComponent<LovePlusTitlePresentationController>();
                var flow = (LovePlusTitleNativeFlow)typeof(LovePlusTitlePresentationController)
                    .GetField("flow", Private).GetValue(title);
                flow.Enter(new DateTime(2026, 5, 18), false, asset.variant);
                target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                target.Create();
                pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
                cameraObject = new GameObject("Background-only capture camera", typeof(Camera));
                camera = cameraObject.GetComponent<Camera>();
                camera.enabled = false; camera.targetTexture = target;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear;
                camera.cullingMask = 1 << CaptureLayer;
                camera.transform.position = new Vector3(0, 0, -10);
                canvasObject = new GameObject("Background-only canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                var scaler = canvasObject.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(240, 320);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0;
                var viewportObject = new GameObject("Background-only viewport", typeof(RectTransform), typeof(RectMask2D));
                viewport = viewportObject.GetComponent<RectTransform>();
                viewport.SetParent(canvasObject.transform, false); Stretch(viewport);
                Canvas.ForceUpdateCanvases();
                var args = new object[] { asset, viewport, "Original BG" + asset.variant, null };
                player = (LovePlusBclanPanePlayer)typeof(LovePlusDemoBootstrap)
                    .GetMethod("CreateOriginalTitleBackgroundVariantVisual", Private).Invoke(bootstrap, args);
                original = (GameObject)args[3];
                if (extend)
                {
                    var layer = new GameObject("Phone background extension", typeof(RectTransform));
                    layer.transform.SetParent(viewport, false); Stretch(layer.GetComponent<RectTransform>());
                    layer.transform.SetAsFirstSibling();
                    extension = layer.AddComponent<LovePlusTitleBackgroundExtension>();
                    extension.Initialize(viewport, title, nativeHeight); extension.RegisterTheme(asset, original);
                }
                player.Play(asset.animation, true);
                ValidateSprites();
            }

            public void AddCommonMarks(LovePlusTitleStateAComponent component)
            {
                var bootstrap = holder.GetComponent<LovePlusDemoBootstrap>();
                commonPlayer = (LovePlusBclanPanePlayer)typeof(LovePlusDemoBootstrap)
                    .GetMethod("CreateOriginalTitleComponent", Private).Invoke(bootstrap, new object[]
                    { component, viewport, "LovePlusDemo/UI/Title/Backgrounds/Common/" });
                var root = viewport.Find("Native Title highlight-marks");
                typeof(LovePlusDemoBootstrap).GetMethod("SetTitleBandOffset", BindingFlags.NonPublic | BindingFlags.Static)
                    .Invoke(null, new object[] { (RectTransform)root });
                commonPlayer.Play(component.Act(0), true);
            }

            public string PaneSignature() => JsonConvert.SerializeObject(viewport.GetComponentsInChildren<Image>(true)
                .Select(image => new { image.name, sprite = image.sprite?.GetInstanceID(),
                    position = new[] { image.rectTransform.anchoredPosition.x, image.rectTransform.anchoredPosition.y },
                    size = new[] { image.rectTransform.sizeDelta.x, image.rectTransform.sizeDelta.y },
                    scale = new[] { image.rectTransform.localScale.x, image.rectTransform.localScale.y, image.rectTransform.localScale.z },
                    angle = new[] { image.rectTransform.localEulerAngles.x, image.rectTransform.localEulerAngles.y, image.rectTransform.localEulerAngles.z },
                    color = (Color32)image.color, active = image.gameObject.activeSelf,
                    alpha = image.GetComponentsInParent<CanvasGroup>().Select(group => group.alpha).ToArray() }));

            private void ValidateSprites()
            {
                var images = original.GetComponentsInChildren<Image>(true).ToDictionary(image => image.name);
                foreach (var pane in asset.layout.panes.Where(pane => pane.type == "pic1" && !string.IsNullOrEmpty(pane.default_texture)))
                    Require(images.TryGetValue(pane.name, out var image) && image.sprite != null,
                        $"BG{asset.variant:00}/{pane.name} has no original sprite {pane.default_texture}.");
            }

            public FrameSample Capture(int frame, string path)
            {
                typeof(LovePlusBclanPanePlayer).GetMethod("Sample", Private).Invoke(player, new object[] { (float)frame });
                if (commonPlayer != null)
                    typeof(LovePlusBclanPanePlayer).GetMethod("Sample", Private).Invoke(commonPlayer, new object[] { (float)(frame % 720) });
                canvas.GetComponent<CanvasScaler>().SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases(); extension?.RefreshNow(); Canvas.ForceUpdateCanvases();
                foreach (var child in canvasObject.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = CaptureLayer;
                var ornaments = original.GetComponentsInChildren<Image>(true).Count(image =>
                    image.isActiveAndEnabled && image.sprite != null && image.color.a > .001f &&
                    !image.name.StartsWith("C_com_bg_07_00", StringComparison.Ordinal) &&
                    !image.name.StartsWith("C_com_bg_07_01", StringComparison.Ordinal) &&
                    image.GetComponentsInParent<CanvasGroup>().All(group => group.alpha > .001f));
                var previous = RenderTexture.active;
                int opaque;
                byte[] bytes;
                try
                {
                    camera.Render(); RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                    opaque = pixels.GetPixels32().Count(pixel => pixel.a >= 250);
                    Require(opaque >= target.width * target.height * .999f,
                        $"BG{asset.variant:00}@{frame} leaves an uncovered transparent viewport.");
                    bytes = pixels.EncodeToPNG(); File.WriteAllBytes(path, bytes);
                }
                finally { RenderTexture.active = previous; }
                return new FrameSample(ornaments, opaque, Digest(bytes));
            }

            public float[] LowerGridPeriodMismatches()
            {
                // Read the real rendered square/gap rows across the original
                // bottom edge and every further repeat. Blue squares have low
                // red; the light grid gaps cover the complete sampled row.
                var data = pixels.GetPixels32();
                var bounds = viewport.rect;
                var scale = pixels.width / bounds.width;
                int Row(float y) => Mathf.Clamp(Mathf.FloorToInt((y - bounds.yMin) * scale), 0, pixels.height - 1);
                bool SamePattern(float y)
                {
                    var row = Row(y);
                    var other = Row(y + 5);
                    var width = pixels.width / 6;
                    for (var x = 0; x < width; x++)
                        if ((data[row * pixels.width + x].r > 128) != (data[other * pixels.width + x].r > 128))
                            return false;
                    return true;
                }
                var mismatches = new List<float>();
                for (var y = Mathf.CeilToInt(bounds.yMin + 2); y < -230; y++)
                    if (!SamePattern(y + .5f)) mismatches.Add(y);
                return mismatches.ToArray();
            }

            public void Dispose()
            {
                camera.targetTexture = null; target.Release();
                if (!Application.isPlaying && extension != null)
                    typeof(LovePlusTitleBackgroundExtension).GetMethod("OnDestroy", Private).Invoke(extension, null);
                UnityEngine.Object.DestroyImmediate(holder);
                UnityEngine.Object.DestroyImmediate(canvasObject);
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }

            private static void Stretch(RectTransform rect)
            {
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
        }

        private static string Digest(byte[] data)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
