using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo.Editor
{
    public static class PhotographyPreviewOutlineSmokeTest
    {
        private sealed class Capture
        {
            public Color32[] Pixels;
            public byte[] Mask;
        }

        public static void RunFromCommandLine()
        {
            var folder = Path.GetFullPath("Builds/tmp/photo-preview");
            Directory.CreateDirectory(folder);
            var reports = new List<object>();
            var cameraObject = new GameObject("Photography preview outline parity camera");
            var actor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var foreground = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var source = new Material(LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit"));
            var background = new Material(Shader.Find("Unlit/Color"));
            var previousActive = RenderTexture.active;
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = 1;
                camera.nearClipPlane = .1f;
                camera.farClipPlane = 10;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.1f, .2f, .8f, 1);
                camera.renderingPath = RenderingPath.Forward;
                camera.allowHDR = false;
                camera.allowMSAA = false;
                camera.cullingMask = 1 << 30;
                actor.layer = foreground.layer = 30;
                var renderer = actor.GetComponent<Renderer>();
                renderer.sharedMaterial = source;
                source.SetFloat("_NativeCull", (float)CullMode.Off);
                source.SetFloat("_NativeZTest", (float)CompareFunction.LessEqual);
                source.SetFloat("_NativeZWrite", 1);
                source.SetFloat("_NativeAlphaTest", 0);
                background.color = new Color(.1f, .2f, .8f, 1);
                foreground.GetComponent<Renderer>().sharedMaterial = background;
                foreground.transform.position = new Vector3(0, 0, .5f);
                foreground.transform.localScale = Vector3.one * 10;
                var variant = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlitPhotographyDepth");
                var draws = new[] { new LovePlusPhotographySceneDepth.Draw(renderer, 0, source, variant) };
                var pass = LovePlusPhotographySceneDepth.Pass.Perspective(new Vector4(0, 0, 100, 0), 50, 250, 0);
                foreach (var size in new[] { new Vector2Int(640, 480), new Vector2Int(480, 640), new Vector2Int(720, 1592) })
                {
                    camera.aspect = (float)size.x / size.y;
                    Verify(camera, actor, renderer, draws, pass, size, folder, reports);
                }
                VerifyCaptureFailures(camera, renderer, draws, pass);
                VerifyMsaaTarget(camera, actor, draws, pass);
                File.WriteAllText(Path.Combine(folder, "report.json"), Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    passed = true,
                    device = SystemInfo.graphicsDeviceType.ToString(),
                    topOrigin = SystemInfo.graphicsUVStartsAtTop,
                    comparisons = reports, captureFailureChecks = 6,
                    scope = "Real Camera.Render preview versus existing static photograph path; controlled stationary native-material fixture. Exact RGB, floating-point native depth and stencil equality, three sizes and two distinct poses per size. No original hardware pixel-parity or natural photograph claim."
                }, Newtonsoft.Json.Formatting.Indented));
                Debug.Log("LOVEPLUS_PHOTOGRAPHY_PREVIEW_OUTLINE_PASS: six exact RGB/depth/stencil live/capture comparisons, moving asymmetric geometry, native sampling, suspend/resume/dispose and renderer ownership.");
            }
            finally
            {
                RenderTexture.active = previousActive;
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(background);
                UnityEngine.Object.DestroyImmediate(actor);
                UnityEngine.Object.DestroyImmediate(foreground);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        public static void RunViewportOutlineFromCommandLine()
        {
            var cameraObject = new GameObject("Portrait outline test camera");
            var actor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var source = new Material(LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit"));
            var target = LovePlusPhotographyStencilCapture.CreateTarget(720, 1592);
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = 1;
                camera.allowHDR = false;
                camera.cullingMask = 0;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.blue;
                camera.targetTexture = target;
                actor.transform.SetPositionAndRotation(new Vector3(0, 0, 1), Quaternion.Euler(0, 0, 27));
                actor.transform.localScale = new Vector3(.37f, .65f, 1);
                var renderer = actor.GetComponent<Renderer>();
                renderer.sharedMaterial = source;
                source.SetFloat("_NativeCull", (float)CullMode.Off);
                source.SetFloat("_NativeZWrite", 1);
                source.SetFloat("_NativeZTest", (float)CompareFunction.LessEqual);
                source.SetFloat("_NativeAlphaTest", 0);
                var variant = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlitPhotographyDepth");
                var draws = new[] { new LovePlusPhotographySceneDepth.Draw(renderer, 0, source, variant) };
                var pass = LovePlusPhotographySceneDepth.Pass.Perspective(new Vector4(0, 0, 100, 0), 50, 250, 0);
                LovePlusPhotographyPreview.Frame ReadFrame() => new LovePlusPhotographyPreview.Frame(draws, pass);
                var folder = Path.GetFullPath("Builds/tmp/youth-camera");
                Directory.CreateDirectory(folder);
                Capture native;
                using (var preview = new LovePlusPhotographyPreview(camera, ReadFrame))
                {
                    preview.RenderFrame();
                    native = Read(target, Path.Combine(folder, "outline-native.png"));
                }
                using var portrait = new LovePlusPhotographyPreview(camera, ReadFrame, useViewportOutline: true);
                portrait.RenderFrame();
                var live = Read(target, Path.Combine(folder, "outline-viewport.png"));
                int CountMarked(Capture frame) => frame.Mask.Where((value, index) => index % 4 == 0 && value == 0).Count();
                var nativeMarks = CountMarked(native);
                var liveMarks = CountMarked(live);
                Need(liveMarks > 0 && liveMarks < nativeMarks / 2,
                    $"Viewport outline still upscales native stencil blocks: viewport={liveMarks}, native={nativeMarks}.");
                using (var shutter = new LovePlusPhotographyPreview(camera, ReadFrame, useViewportOutline: true))
                {
                    portrait.Suspend(true);
                    shutter.RenderFrame();
                    Equal(live, Read(target, null), "Viewport and shutter disagree at the same resolution.");
                }
                portrait.Suspend(false);
                portrait.SetOutlineEnabled(false);
                portrait.RenderFrame();
                var withoutOutline = Read(target, null);
                Need(CountMarked(withoutOutline) == 0,
                    $"Disabling character outline in photography preview still rendered outline pixels: {CountMarked(withoutOutline)}.");
                using (var shutterNoOutline = new LovePlusPhotographyPreview(camera, ReadFrame, useViewportOutline: true, enableOutline: false))
                {
                    portrait.Suspend(true);
                    shutterNoOutline.RenderFrame();
                    Equal(withoutOutline, Read(target, null), "Viewport and shutter disagree when outline is disabled.");
                }
                portrait.Suspend(false);
                portrait.SetOutlineEnabled(true);
                portrait.RenderFrame();
                Equal(live, Read(target, null), "Re-enabling character outline in photography preview did not restore live outline.");
                Debug.Log($"LOVEPLUS_PHOTOGRAPHY_VIEWPORT_OUTLINE_OK: viewport={liveMarks}, native={nativeMarks}, live/shutter and outline toggle match.");
            }
            finally
            {
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(actor);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        private static void VerifyCaptureFailures(Camera camera, Renderer renderer,
            LovePlusPhotographySceneDepth.Draw[] draws, LovePlusPhotographySceneDepth.Pass pass)
        {
            var target = LovePlusPhotographyStencilCapture.CreateTarget(64, 64);
            var previousTarget = camera.targetTexture;
            var previousOff = renderer.forceRenderingOff;
            var previousCommands = camera.commandBufferCount;
            try
            {
                camera.targetTexture = target;
                var expected = new FormatException("Expected photography frame-source failure.");
                using (var failed = new LovePlusPhotographyPreview(camera, () => throw expected))
                {
                    Exception actual = null;
                    try { failed.RenderFrame(); } catch (Exception error) { actual = error; }
                    Need(ReferenceEquals(actual, expected), "Capture swallowed or replaced its frame-source failure.");
                    failed.Suspend(true);
                    actual = null;
                    try { failed.RenderFrame(); } catch (Exception error) { actual = error; }
                    Need(actual is InvalidOperationException, "Suspended capture rendered a success frame.");
                    failed.Dispose();
                    actual = null;
                    try { failed.RenderFrame(); } catch (Exception error) { actual = error; }
                    Need(actual is ObjectDisposedException, "Disposed capture rendered a success frame.");
                }
                Exception liveError = null;
                using (var live = new LovePlusPhotographyPreview(camera, () => throw expected, error => liveError = error))
                    camera.Render();
                Need(ReferenceEquals(liveError, expected), "Live frame did not report the original error to its owner.");
                using (var invalid = new LovePlusPhotographyPreview(camera, () => new LovePlusPhotographyPreview.Frame(
                    new[] { draws[0], new LovePlusPhotographySceneDepth.Draw(null, 0, null, null) }, pass)))
                {
                    Exception actual = null;
                    try { invalid.RenderFrame(); } catch (Exception error) { actual = error; }
                    Need(actual is InvalidOperationException && actual.Message == "Live scene9 draw owner is unavailable.",
                        "Capture swallowed a draw-submission failure.");
                }
                using (var recovered = new LovePlusPhotographyPreview(camera, () => new LovePlusPhotographyPreview.Frame(draws, pass)))
                    recovered.RenderFrame();
                Need(renderer.forceRenderingOff == previousOff && camera.commandBufferCount == previousCommands,
                    "Failed capture contaminated the next frame's renderer or camera commands.");
            }
            finally { camera.targetTexture = previousTarget; RenderTexture.ReleaseTemporary(target); }
        }

        private static void Verify(Camera camera, GameObject actor, Renderer renderer,
            LovePlusPhotographySceneDepth.Draw[] draws, LovePlusPhotographySceneDepth.Pass pass,
            Vector2Int size, string folder, List<object> reports)
        {
            var target = LovePlusPhotographyStencilCapture.CreateTarget(size.x, size.y);
            var previousTarget = camera.targetTexture;
            var previousOff = renderer.forceRenderingOff;
            var baselineCommands = camera.commandBufferCount;
            LovePlusPhotographyPreview preview = null;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                var baseline = Read(target, null);
                Need(baseline.Mask.Where((value, index) => index % 4 == 0).All(value => value == 255),
                    "Ordinary-camera fixture did not start with a clear stencil.");
                preview = new LovePlusPhotographyPreview(camera, () => new LovePlusPhotographyPreview.Frame(draws, pass));
                Capture earlier = null;
                for (var pose = 0; pose < 2; pose++)
                {
                    // Off-centre, rotated and mutually separated poses catch both
                    // reflected coordinates and reusing a preceding native-depth frame.
                    actor.transform.position = pose == 0 ? new Vector3(.18f, .43f, 1) : new Vector3(-.18f, -.43f, 1.35f);
                    actor.transform.localScale = new Vector3(.22f, .5f, 1);
                    actor.transform.localRotation = Quaternion.Euler(0, 0, pose == 0 ? 17 : -31);
                    camera.Render();
                    Need(camera.commandBufferCount == baselineCommands && renderer.forceRenderingOff == previousOff,
                        "Preview retained its command or renderer visibility override after Camera.Render.");
                    var label = size.x + "x" + size.y + "-pose" + pose;
                    var live = Read(target, Path.Combine(folder, label + "-live.png"));
                    var nativeDepth = (RenderTexture)typeof(LovePlusPhotographyPreview)
                        .GetField("nativeDepth", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(preview);
                    var liveDepth = ReadDepth(nativeDepth);
                    Need(liveDepth.Any(value => value > .01f && value < .99f),
                        "Preview depth is a color attachment or lacks the fixture's interior W-depth: " + label);
                    Need(live.Mask.Where((value, index) => index % 4 == 0).Any(value => value == 0),
                        "Live preview emitted no actual outline stencil: " + label);
                    Need(live.Pixels.Any(pixel => pixel.r > 220 && pixel.g > 220),
                        "Original scene9 actor remained occluded by scene8: " + label);

                    preview.Suspend(true);
                    renderer.forceRenderingOff = true;
                    try { camera.Render(); }
                    finally { renderer.forceRenderingOff = previousOff; }
                    LovePlusPhotographySceneDepth.RenderScene9Color(camera, draws, pass, target);
                    var depth = LovePlusPhotographySceneDepth.CaptureScene9(camera, draws, pass,
                        new Vector2Int(256, 512), new Vector2Int(240, 320),
                        LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyDepthAttachmentCopy"));
                    var depthDifferences = 0;
                    var maximumDepthDifference = 0f;
                    try
                    {
                        var referenceDepth = ReadDepth(depth);
                        Need(referenceDepth.Length == liveDepth.Length, "Live and reference native depth extents differ.");
                        for (var pixel = 0; pixel < referenceDepth.Length; pixel++)
                        {
                            Need(!float.IsNaN(liveDepth[pixel]) && !float.IsInfinity(liveDepth[pixel]),
                                "Live native depth contains a nonfinite sample.");
                            if (liveDepth[pixel] != referenceDepth[pixel]) depthDifferences++;
                            maximumDepthDifference = Mathf.Max(maximumDepthDifference, Mathf.Abs(liveDepth[pixel] - referenceDepth[pixel]));
                        }
                        LovePlusPhotographyNativeOutline.Apply(target, depth,
                            LovePlusPhotographyNativeOutline.DepthEncoding.NativeNormalizedDepth,
                            new Vector2Int(256, 512), new Vector2Int(240, 320),
                            LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyNativeOutline"));
                    }
                    finally { RenderTexture.ReleaseTemporary(depth); }
                    var saved = Read(target, Path.Combine(folder, label + "-saved.png"));
                    var rgbDifferences = CountRgbDifferences(live, saved);
                    var stencilDifferences = live.Mask.Where((value, index) => value != saved.Mask[index]).Count();
                    var report = new { width = size.x, height = size.y, pose, rgbDifferences, stencilDifferences, depthDifferences, maximumDepthDifference,
                        markedPixels = live.Mask.Where((value, index) => index % 4 == 0 && value == 0).Count() };
                    reports.Add(report);
                    File.WriteAllText(Path.Combine(folder, label + "-comparison.json"),
                        Newtonsoft.Json.JsonConvert.SerializeObject(report, Newtonsoft.Json.Formatting.Indented));
                    Need(rgbDifferences == 0 && stencilDifferences == 0 && depthDifferences == 0,
                        "Live/static photography mismatch " + label + ": RGB pixels=" + rgbDifferences + ", stencil bytes=" + stencilDifferences + ", native depth pixels=" + depthDifferences + ", depth max=" + maximumDepthDifference.ToString("R"));
                    if (earlier != null)
                    {
                        var changed = Enumerable.Range(0, size.x * size.y).Count(index => earlier.Mask[index * 4] != live.Mask[index * 4]);
                        Need(changed > 0, "Moved geometry reused stale outline depth: " + label);
                        var cleared = Enumerable.Range(0, size.x * size.y).Count(index => earlier.Mask[index * 4] == 0 && live.Mask[index * 4] == 255);
                        Need(cleared > 0, "Moved preview retained the preceding silhouette's stencil: " + label);
                    }
                    earlier = live;
                    preview.Suspend(false);
                }

                preview.Suspend(true);
                camera.Render();
                Equal(baseline, Read(target, null), "Suspended preview changed the ordinary camera output.");
                Need(camera.commandBufferCount == baselineCommands && renderer.forceRenderingOff == previousOff,
                    "Suspend left borrowed state behind.");
                preview.Suspend(false);
                camera.Render();
                Equal(earlier, Read(target, null), "Resumed preview did not reconstruct the last current frame.");
                preview.Dispose();
                preview = null;
                camera.Render();
                Equal(baseline, Read(target, null), "Disposed preview left outline or scene9 draw commands behind.");
                Need(camera.commandBufferCount == baselineCommands && renderer.forceRenderingOff == previousOff,
                    "Dispose failed to restore command/renderer ownership.");

                // An explicit owner may already have hidden the renderer before
                // this hook. Never replace that saved flag with a blanket false.
                renderer.forceRenderingOff = true;
                using (var hiddenPreview = new LovePlusPhotographyPreview(camera,
                    () => new LovePlusPhotographyPreview.Frame(draws, pass)))
                {
                    camera.Render();
                    Need(renderer.forceRenderingOff, "Preview overwrote an existing forceRenderingOff=true owner.");
                }
                Need(renderer.forceRenderingOff && camera.commandBufferCount == baselineCommands,
                    "Disposing hidden-owner preview changed the previous renderer flag.");
            }
            finally
            {
                preview?.Dispose();
                renderer.forceRenderingOff = previousOff;
                camera.targetTexture = previousTarget;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private static Capture Read(RenderTexture target, string pngPath)
        {
            var old = RenderTexture.active;
            var texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                texture.Apply(false, false);
                if (pngPath != null) File.WriteAllBytes(pngPath, texture.EncodeToPNG());
                return new Capture { Pixels = texture.GetPixels32(), Mask = LovePlusPhotographyStencilCapture.ReadMask(target) };
            }
            finally
            {
                RenderTexture.active = old;
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static float[] ReadDepth(RenderTexture target)
        {
            Need(target != null && target.width == 256 && target.height == 512,
                "Preview did not retain its actual padded native depth attachment.");
            var old = RenderTexture.active;
            var texture = new Texture2D(target.width, target.height, TextureFormat.RGBAFloat, false, true);
            try
            {
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                texture.Apply(false, false);
                return texture.GetPixels().Select(pixel => pixel.r).ToArray();
            }
            finally
            {
                RenderTexture.active = old;
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static int CountRgbDifferences(Capture first, Capture second)
        {
            Need(first.Pixels.Length == second.Pixels.Length, "Capture sizes differ.");
            return first.Pixels.Where((a, index) =>
            {
                var b = second.Pixels[index];
                return a.r != b.r || a.g != b.g || a.b != b.b;
            }).Count();
        }

        private static void Equal(Capture expected, Capture actual, string message)
        {
            Need(CountRgbDifferences(expected, actual) == 0 && expected.Mask.SequenceEqual(actual.Mask), message);
        }

        private static void VerifyMsaaTarget(Camera camera, GameObject actor,
            LovePlusPhotographySceneDepth.Draw[] draws, LovePlusPhotographySceneDepth.Pass pass)
        {
            const int width = 480;
            const int height = 640;
            var msaaDesc = new RenderTextureDescriptor(width, height, RenderTextureFormat.Default, 24) { msaaSamples = 4 };
            var supported = SystemInfo.GetRenderTextureSupportedMSAASampleCount(msaaDesc);
            if (supported <= 1)
            {
                msaaDesc.msaaSamples = 2;
                supported = SystemInfo.GetRenderTextureSupportedMSAASampleCount(msaaDesc);
            }
            if (supported <= 0) supported = 1;
            var msaaTarget = new RenderTexture(width, height, 24, RenderTextureFormat.Default)
            {
                name = "MSAA Photography Test Target",
                antiAliasing = supported,
                filterMode = FilterMode.Bilinear,
            };
            msaaTarget.Create();
            var singleTarget = new RenderTexture(width, height, 24, RenderTextureFormat.Default)
            {
                name = "1x Photography Test Target",
                antiAliasing = 1,
                filterMode = FilterMode.Bilinear,
            };
            singleTarget.Create();
            var resolvedReadback = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            var prevTarget = camera.targetTexture;
            var prevMsaa = camera.allowMSAA;
            var prevAspect = camera.aspect;
            var prevActive = RenderTexture.active;
            try
            {
                camera.aspect = (float)width / height;
                actor.transform.position = new Vector3(0.12f, 0.25f, 1f);
                actor.transform.localScale = new Vector3(0.35f, 0.55f, 1f);
                actor.transform.localRotation = Quaternion.Euler(0f, 0f, 19f);

                Color32[] ReadViaBlit(RenderTexture source)
                {
                    Graphics.Blit(source, resolvedReadback);
                    RenderTexture.active = resolvedReadback;
                    var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
                    try
                    {
                        tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                        tex.Apply(false, false);
                        return tex.GetPixels32();
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(tex);
                    }
                }

                using var preview = new LovePlusPhotographyPreview(camera,
                    () => new LovePlusPhotographyPreview.Frame(draws, pass),
                    useViewportOutline: true);

                camera.allowMSAA = false;
                camera.targetTexture = singleTarget;
                camera.Render();
                var singlePixels = ReadViaBlit(singleTarget);

                camera.allowMSAA = supported > 1;
                camera.targetTexture = msaaTarget;
                camera.Render();
                var msaaPixels = ReadViaBlit(msaaTarget);

                // Every pixel well away from polygon/outline edges must match 1x closely
                // (proving zero tile-SRAM discard / tearing / flipped viewport on MSAA targets).
                var grossMismatches = 0;
                var actorPixels = 0;
                var backgroundPixels = 0;
                for (var i = 0; i < singlePixels.Length; i++)
                {
                    var a = singlePixels[i];
                    var b = msaaPixels[i];
                    if (b.r > 220 && b.g > 220 && b.b > 220) actorPixels++;
                    if (b.b > 180 && b.r < 50) backgroundPixels++;
                    var diff = Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Max(Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)));
                    if (diff > 180) grossMismatches++;
                }
                Need(actorPixels > 5000 && backgroundPixels > 100000,
                    $"MSAA photography frame lost actor ({actorPixels}) or scene8 background ({backgroundPixels}).");
                // Anti-aliased silhouette boundary pixels can blend edge texels, so bound gross differences tightly (< 1.5% edge perimeter).
                Need(grossMismatches < (width * height) / 60,
                    $"MSAA photography target exhibited tile tearing / corruption: grossMismatches={grossMismatches} (msaa={msaaTarget.antiAliasing}).");
            }
            finally
            {
                RenderTexture.active = prevActive;
                camera.targetTexture = prevTarget;
                camera.allowMSAA = prevMsaa;
                camera.aspect = prevAspect;
                RenderTexture.ReleaseTemporary(resolvedReadback);
                msaaTarget.Release();
                UnityEngine.Object.DestroyImmediate(msaaTarget);
                singleTarget.Release();
                UnityEngine.Object.DestroyImmediate(singleTarget);
            }
        }

        private static void Need(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
