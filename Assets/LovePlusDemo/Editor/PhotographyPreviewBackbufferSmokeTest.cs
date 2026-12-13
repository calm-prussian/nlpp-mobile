using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using LovePlus.Content;

namespace LovePlus.Demo.Editor
{
    public static class PhotographyPreviewBackbufferSmokeTest
    {
        private static bool previousOptionsEnabled, stopping;
        private static EnterPlayModeOptions previousOptions;
        private static double deadline;
        private static string output, failure;
        private static IEnumerator frames;
        private static GameObject coroutineHost;
        private static readonly List<object> Reports = new List<object>();

        // Requires a real Game view/backbuffer: omit -batchmode, -nographics
        // and -quit. The harness leaves Play Mode and exits after cleanup.
        public static void RunFromCommandLine()
        {
            if (Application.isBatchMode || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                throw new InvalidOperationException("Backbuffer photography test requires non-batch graphics and a visible Game view.");
            output = Path.GetFullPath("build/photo-preview/backbuffer-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            failure = null; stopping = false; frames = null; Reports.Clear();
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            AssetDatabase.DisallowAutoRefresh();
            EditorApplication.LockReloadAssemblies();
            EditorApplication.playModeStateChanged += Changed;
            Application.logMessageReceived += OnLog;
            EditorApplication.isPlaying = true;
        }

        private static void Changed(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                deadline = EditorApplication.timeSinceStartup + 90;
                EditorApplication.update += CheckDeadline;
                try
                {
                    var gameView = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView");
                    if (gameView == null) throw new InvalidOperationException("Game view type is unavailable.");
                    EditorWindow.GetWindow(gameView).Show();
                    EditorWindow.GetWindow(gameView).Focus();
                    Screen.SetResolution(640, 480, false);
                    coroutineHost = new GameObject("Photography backbuffer test coroutine host");
                    // This inert runtime behaviour supplies only Unity's frame
                    // scheduler; no bootstrap, save store or game flow is started.
                    var runner = coroutineHost.AddComponent<LovePlusPhotographyViewDrag>();
                    frames = RenderFrames();
                    runner.StartCoroutine(Drive());
                }
                catch (Exception error) { Finish(error.ToString()); }
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= Changed;
                Application.logMessageReceived -= OnLog;
                EditorApplication.update -= CheckDeadline;
                EditorApplication.UnlockReloadAssemblies();
                AssetDatabase.AllowAutoRefresh();
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                File.WriteAllText(Path.Combine(output, "report.json"), Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    passed = failure == null, failure,
                    device = SystemInfo.graphicsDeviceType.ToString(),
                    topOrigin = SystemInfo.graphicsUVStartsAtTop,
                    captures = Reports,
                    scope = "Non-batch Play Mode, targetTexture=null and actual EndOfFrame ScreenCapture; asymmetric stationary native-material fixtures compared with the existing offscreen photo path. RGB/outline direction only; does not read backbuffer stencil or prove native hardware pixel parity."
                }, Newtonsoft.Json.Formatting.Indented));
                if (failure == null) Debug.Log("LOVEPLUS_PHOTOGRAPHY_BACKBUFFER_PASS: " + output);
                else Debug.LogError("LOVEPLUS_PHOTOGRAPHY_BACKBUFFER_FAILED: " + failure);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static IEnumerator Drive()
        {
            while (!stopping)
            {
                bool next;
                object current = null;
                try
                {
                    next = frames.MoveNext();
                    if (next) current = frames.Current;
                }
                catch (Exception error) { Finish(error.ToString()); yield break; }
                if (!next) { Finish(null); yield break; }
                yield return current;
            }
        }

        private static IEnumerator RenderFrames()
        {
            var cameraObject = new GameObject("Photography actual backbuffer camera");
            var actor = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var foreground = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var source = new Material(LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit"));
            var background = new Material(Shader.Find("Unlit/Color"));
            LovePlusPhotographyPreview preview = null;
            var previousActive = RenderTexture.active;
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 1;
                camera.nearClipPlane = .1f; camera.farClipPlane = 10;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.1f, .2f, .8f, 1);
                camera.renderingPath = RenderingPath.Forward;
                camera.allowHDR = false; camera.allowMSAA = false;
                camera.cullingMask = 1 << 30;
                camera.targetTexture = null;
                actor.layer = foreground.layer = 30;
                var renderer = actor.GetComponent<Renderer>();
                renderer.sharedMaterial = source;
                source.SetFloat("_NativeCull", (float)CullMode.Off);
                source.SetFloat("_NativeZTest", (float)CompareFunction.LessEqual);
                source.SetFloat("_NativeZWrite", 1); source.SetFloat("_NativeAlphaTest", 0);
                background.color = new Color(.1f, .2f, .8f, 1);
                foreground.GetComponent<Renderer>().sharedMaterial = background;
                foreground.transform.position = new Vector3(0, 0, .5f);
                foreground.transform.localScale = Vector3.one * 10;
                var variant = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlitPhotographyDepth");
                var draws = new[] { new LovePlusPhotographySceneDepth.Draw(renderer, 0, source, variant) };
                var pass = LovePlusPhotographySceneDepth.Pass.Perspective(new Vector4(0, 0, 100, 0), 50, 250, 0);
                preview = new LovePlusPhotographyPreview(camera, () => new LovePlusPhotographyPreview.Frame(draws, pass));
                for (var pose = 0; pose < 2; pose++)
                {
                    actor.transform.position = pose == 0 ? new Vector3(.18f, .43f, 1) : new Vector3(-.18f, -.43f, 1.35f);
                    actor.transform.localScale = new Vector3(.22f, .5f, 1);
                    actor.transform.localRotation = Quaternion.Euler(0, 0, pose == 0 ? 17 : -31);
                    // Let the actual Game view settle after its resolution or
                    // transform change; capture only after automatic rendering.
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    Need(camera.targetTexture == null, "Screen probe was redirected to an offscreen target.");
                    var screen = ScreenCapture.CaptureScreenshotAsTexture();
                    Need(screen != null, "ScreenCapture returned no actual backbuffer image.");
                    try
                    {
                        Need(screen.width == camera.pixelWidth && screen.height == camera.pixelHeight,
                            "Screenshot and backbuffer camera extents differ.");
                        Need(screen.width >= 32 && screen.height >= 32, "Backbuffer extent is unavailable.");
                        File.WriteAllBytes(Path.Combine(output, "pose" + pose + "-screen.png"), screen.EncodeToPNG());
                        preview.Suspend(true);
                        CompareReference(camera, renderer, draws, pass, screen, pose);
                        preview.Suspend(false);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(screen); }
                    Need(!renderer.forceRenderingOff && camera.commandBufferCount == 0,
                        "Screen render left camera commands or renderer visibility behind.");
                }
                preview.Dispose(); preview = null;
                yield return null;
                yield return new WaitForEndOfFrame();
                Need(camera.targetTexture == null && camera.commandBufferCount == 0 && !renderer.forceRenderingOff,
                    "Disposed backbuffer preview retained camera or renderer state.");
                var ordinary = ScreenCapture.CaptureScreenshotAsTexture();
                try
                {
                    File.WriteAllBytes(Path.Combine(output, "disposed-screen.png"), ordinary.EncodeToPNG());
                    Need(!ordinary.GetPixels32().Any(pixel => pixel.r > 220 && pixel.g > 220),
                        "Disposed screen preview left its scene9 actor rendering over the foreground.");
                }
                finally { UnityEngine.Object.DestroyImmediate(ordinary); }
            }
            finally
            {
                preview?.Dispose();
                RenderTexture.active = previousActive;
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(actor);
                UnityEngine.Object.DestroyImmediate(foreground);
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(background);
            }
        }

        private static void CompareReference(Camera camera, Renderer renderer,
            LovePlusPhotographySceneDepth.Draw[] draws, LovePlusPhotographySceneDepth.Pass pass,
            Texture2D screen, int pose)
        {
            var target = LovePlusPhotographyStencilCapture.CreateTarget(screen.width, screen.height);
            var pixels = new Texture2D(screen.width, screen.height, TextureFormat.RGBA32, false);
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var previousOff = renderer.forceRenderingOff;
            RenderTexture depth = null;
            try
            {
                camera.targetTexture = target;
                renderer.forceRenderingOff = true;
                camera.Render();
                renderer.forceRenderingOff = previousOff;
                LovePlusPhotographySceneDepth.RenderScene9Color(camera, draws, pass, target);
                Read(target, pixels);
                var before = pixels.GetPixels32();
                File.WriteAllBytes(Path.Combine(output, "pose" + pose + "-before-outline.png"), pixels.EncodeToPNG());
                depth = LovePlusPhotographySceneDepth.CaptureScene9(camera, draws, pass,
                    new Vector2Int(256, 512), new Vector2Int(240, 320),
                    LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyDepthAttachmentCopy"));
                LovePlusPhotographyNativeOutline.Apply(target, depth,
                    LovePlusPhotographyNativeOutline.DepthEncoding.NativeNormalizedDepth,
                    new Vector2Int(256, 512), new Vector2Int(240, 320),
                    LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyNativeOutline"));
                Read(target, pixels);
                File.WriteAllBytes(Path.Combine(output, "pose" + pose + "-reference.png"), pixels.EncodeToPNG());
                var reference = pixels.GetPixels32();
                var live = screen.GetPixels32();
                var expectedEdge = reference.Select((pixel, index) => RgbDifferent(pixel, before[index])).ToArray();
                var actualEdge = live.Select((pixel, index) => RgbDifferent(pixel, before[index])).ToArray();
                var rgbDifferences = live.Where((pixel, index) => RgbDifferent(pixel, reference[index])).Count();
                var edgeDifferences = actualEdge.Where((edge, index) => edge != expectedEdge[index]).Count();
                var expectedBounds = Bounds(expectedEdge, screen.width, screen.height);
                var actualBounds = Bounds(actualEdge, screen.width, screen.height);
                var report = new { pose, width = screen.width, height = screen.height,
                    rgbDifferences, edgeDifferences, expectedBounds, actualBounds, targetTextureWasNull = previousTarget == null };
                Reports.Add(report);
                File.WriteAllText(Path.Combine(output, "pose" + pose + "-comparison.json"),
                    Newtonsoft.Json.JsonConvert.SerializeObject(report, Newtonsoft.Json.Formatting.Indented));
                Need(expectedEdge.Any(edge => edge), "Reference fixture emitted no depth outline.");
                Need(rgbDifferences == 0 && edgeDifferences == 0 && expectedBounds.SequenceEqual(actualBounds),
                    "Backbuffer/reference orientation or pixels differ: pose=" + pose + ", rgb=" + rgbDifferences + ", edges=" + edgeDifferences);
            }
            finally
            {
                renderer.forceRenderingOff = previousOff;
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                if (depth != null) RenderTexture.ReleaseTemporary(depth);
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static void Read(RenderTexture source, Texture2D destination)
        {
            RenderTexture.active = source;
            destination.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
            destination.Apply(false, false);
        }
        private static bool RgbDifferent(Color32 first, Color32 second) =>
            first.r != second.r || first.g != second.g || first.b != second.b;
        private static int[] Bounds(bool[] mask, int width, int height)
        {
            var result = new[] { width, height, -1, -1 };
            for (var i = 0; i < mask.Length; i++) if (mask[i])
            {
                result[0] = Math.Min(result[0], i % width); result[1] = Math.Min(result[1], i / width);
                result[2] = Math.Max(result[2], i % width); result[3] = Math.Max(result[3], i / width);
            }
            return result;
        }
        private static void Need(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
        private static void CheckDeadline()
        {
            if (!stopping && EditorApplication.timeSinceStartup > deadline)
                Finish("Timed out waiting for actual Game view EndOfFrame/backbuffer rendering.");
        }
        private static void OnLog(string message, string trace, LogType type)
        {
            if (!stopping && (type == LogType.Exception || type == LogType.Assert)) Finish(message + "\n" + trace);
        }
        private static void Finish(string error)
        {
            if (stopping) return;
            stopping = true; failure = error;
            EditorApplication.update -= CheckDeadline;
            (frames as IDisposable)?.Dispose();
            frames = null;
            if (coroutineHost != null) UnityEngine.Object.DestroyImmediate(coroutineHost);
            coroutineHost = null;
            EditorApplication.isPlaying = false;
        }
    }
}
