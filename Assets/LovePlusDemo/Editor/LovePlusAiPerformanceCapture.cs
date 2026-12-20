using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LovePlus.Demo.Editor
{
    // Offline asset-review capture only. No bootstrap, scenario VM, save owner or AI service is created.
    public static class LovePlusAiPerformanceCapture
    {
        private static string output, ffmpeg, kind;
        private static int limit, fps, result;
        private static bool oldOptionsEnabled;
        private static EnterPlayModeOptions oldOptions;
        private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly PropertyInfo Phase = typeof(LovePlusNativeMotionOwnerState).GetProperty("Phase");
        private static readonly MethodInfo SampleFace = typeof(LovePlusCharacterPresentationController).GetMethod("ApplyNativeBlinkPose", Private);
        private static Camera camera;
        private static RenderTexture target;
        private static Texture2D pixels;
        private static LovePlusExternalModelCommandSession session;
        private static LovePlusLoadedPerformanceModel loaded;
        private static LovePlusNativeBoneMatrices nativeMatrices;
        private static JObject native;
        private static int width = 256, height = 384, completed, failed;
        private static string sourceId;
        private static int leftHand, rightHand;
        private static float stature;
        private sealed class CaptureSkin
        {
            public SkinnedMeshRenderer Source;
            public Mesh Mesh;
            public MeshRenderer Draw;
        }
        private static readonly List<CaptureSkin> captureSkins = new List<CaptureSkin>();
        private static bool skinDirty;
        private static GameObject captureRoot;
        private static readonly MaterialPropertyBlock skinProperties = new MaterialPropertyBlock();

        public static void RunFromCommandLine()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) throw new InvalidOperationException("Review previews require graphics.");
            output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_REVIEW_OUTPUT") ?? "Builds/tmp/ai-performance-review");
            ffmpeg = Environment.GetEnvironmentVariable("LOVEPLUS_REVIEW_FFMPEG") ?? "/opt/homebrew/bin/ffmpeg";
            if (!File.Exists(ffmpeg)) throw new FileNotFoundException("Configure LOVEPLUS_REVIEW_FFMPEG");
            kind = Environment.GetEnvironmentVariable("LOVEPLUS_REVIEW_KIND") ?? "all";
            int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_REVIEW_LIMIT"), out limit);
            fps = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_REVIEW_FPS"), out var configured) ? Mathf.Clamp(configured, 6, 30) : 12;
            Directory.CreateDirectory(output);
            var catalogue = JObject.Parse(File.ReadAllText(Path.Combine(output, "catalog.json")));
            sourceId = (string)catalogue["sourceId"];
            native = JObject.Parse(File.ReadAllText("unity-assets/content/LovePlusDemo/NativeMotions.json"));
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled; oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.playModeStateChanged += OnState;
            AssetDatabase.DisallowAutoRefresh(); EditorApplication.LockReloadAssemblies(); EditorApplication.isPlaying = true;
        }
        private static async void OnState(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= OnState; AssetDatabase.AllowAutoRefresh(); EditorApplication.UnlockReloadAssemblies();
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled; EditorSettings.enterPlayModeOptions = oldOptions;
                EditorApplication.Exit(result); return;
            }
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            var root = new GameObject("Offline performance review actor");
            captureRoot = root;
            var avatar = root.AddComponent<LovePlusCharacterAvatarController>();
            session = new LovePlusExternalModelCommandSession(root.transform, avatar);
            var cameraRoot = new GameObject("Offline performance review camera"); camera = cameraRoot.AddComponent<Camera>();
            camera.enabled = false; camera.orthographic = true; camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.87f, .92f, .88f); camera.nearClipPlane = .01f; camera.farClipPlane = 1000;
            target = new RenderTexture(width, height, 24); camera.targetTexture = target;
            camera.aspect = width / (float)height;
            pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                await LovePlusNativeMotionCatalog.PrepareAsync();
                var girls = (Environment.GetEnvironmentVariable("LOVEPLUS_REVIEW_GIRLS") ?? "0,1,2").Split(',').Select(int.Parse).ToArray();
                foreach (var girl in girls)
                {
                    Progress($"准备{new[] { "爱花", "凛子", "宁宁" }[girl]}基准模型");
                    ReleaseCaptureSkins(); session.Deactivate(); await session.ApplyRoleDefaultDescriptorAsync(girl);
                    loaded = (LovePlusLoadedPerformanceModel)typeof(LovePlusExternalModelCommandSession).GetField("loaded", Private).GetValue(session);
                    if (loaded?.ActiveControllerBones == null) throw new InvalidOperationException("Actor controller did not load");
                    nativeMatrices = loaded.Container.GetComponentInChildren<LovePlusNativeBoneMatrices>(true);
                    // GPU affine skinning may move outside Unity's cached renderer AABB.
                    // This isolated capture camera must not cull a valid off-origin pose.
                    foreach (var renderer in loaded.Container.GetComponentsInChildren<Renderer>(true))
                    {
                        renderer.bounds = new Bounds(Vector3.zero, Vector3.one * 10000);
                        if (renderer is SkinnedMeshRenderer skin)
                        {
                            skin.updateWhenOffscreen = true;
                            skin.forceMatrixRecalculationPerRender = true;
                        }
                    }
                    // Explicit preview scope: original model-variant axis 0, independently of the default outfit's variant.
                    var variants = (int[])typeof(LovePlusExternalModelCommandSession).GetField("motionVariantByGirl", Private).GetValue(session); variants[girl] = 0;
                    session.SetAutomaticMotionReturn(false); session.SetFaceTowardCamera(false, 0); session.SetEyesTowardCamera(false, 0);
                    loaded.Presentation.GazeState.ConfigureIdle(false);
                    foreach (var physics in root.GetComponentsInChildren<LovePlusNativePhysicsController>()) physics.enabled = false;
                    loaded.RestoreReferencePose(); ReferenceBones();
                    if (kind == "all" || kind == "face")
                    {
                        for (var face = 0; face < (limit > 0 ? Math.Min(limit, 64) : 64); face++)
                        {
                            var media = $"face/{girl}/{face}"; if (Ready(media)) continue;
                            try { await CaptureFace(girl, face, media); completed++; }
                            catch (Exception error) { Failure(media, error); }
                            Progress($"表情 {girl}:{face}/63"); await Task.Yield();
                        }
                    }
                    if (kind == "all" || kind == "motion")
                    {
                        var representatives = new Dictionary<int, int>();
                        for (var selector = 0; selector < 1370; selector++)
                        {
                            var index = (int)native["selectors"][girl * 1370 + selector]["index"];
                            if (!representatives.ContainsKey(index)) representatives[index] = selector;
                        }
                        var selectedMotions = Environment.GetEnvironmentVariable("LOVEPLUS_REVIEW_MOTIONS")?.Split(',').Select(int.Parse).ToHashSet();
                        foreach (var pair in representatives.OrderBy(value => value.Key).Where(value => selectedMotions == null || selectedMotions.Contains(value.Key)).Take(limit > 0 ? limit : int.MaxValue))
                        {
                            var media = $"motion/{girl}/{pair.Key}"; if (Ready(media)) continue;
                            try { await CaptureMotion(girl, pair.Value, pair.Key, media); completed++; }
                            catch (Exception error) { Failure(media, error); }
                            Progress($"身体动画 {girl}:{pair.Key}，已生成 {completed}，失败 {failed}");
                            await Task.Yield();
                        }
                    }
                }
                Progress("本轮采集完成"); result = 0;
            }
            catch (Exception error) { Debug.LogException(error); Progress("采集停止：" + error.Message); result = 1; }
            finally
            {
                ReleaseCaptureSkins(); session.Dispose(); camera.targetTexture = null; target.Release();
                UnityEngine.Object.Destroy(target); UnityEngine.Object.Destroy(pixels); UnityEngine.Object.Destroy(cameraRoot); UnityEngine.Object.Destroy(root);
                EditorApplication.isPlaying = false;
            }
        }
        private static void ReferenceBones()
        {
            var bones = loaded.ActiveControllerBones;
            var positions = bones.Where(value => value.Key < 152).Select(value => new { value.Key, Position = value.Value.position }).ToArray();
            stature = Math.Max(.001f, positions.Max(value => value.Position.y) - positions.Min(value => value.Position.y));
            var center = positions.Average(value => value.Position.x);
            var candidates = positions.Where(value => value.Position.y > positions.Min(point => point.Position.y) + stature * .35f).ToArray();
            leftHand = candidates.OrderBy(value => value.Position.x).First().Key; rightHand = candidates.OrderByDescending(value => value.Position.x).First().Key;
            Write(Path.Combine(output, $"bones-{session.SelectedGirl}.json"), new { leftHand, rightHand, stature,
                bones = bones.ToDictionary(value => value.Key.ToString(), value => new { name = value.Value.name,
                    position = V(value.Value.position), parent = value.Value.parent?.name }) });
        }
        private static float[] V(Vector3 value) => new[] { value.x, value.y, value.z };
        private static Vector3 Position(Transform bone)
        {
            if (nativeMatrices == null) return bone.position;
            return (nativeMatrices.transform.localToWorldMatrix * LovePlusNativeBoneMatrices.Unity(nativeMatrices.World(bone))).GetColumn(3);
        }
        private static async Task StartMotion(int girl, int selector)
        {
            if (!session.CanPlayMotion((uint)selector, girl)) throw new InvalidOperationException("当前基准模型缺少可播放原生 MOT");
            session.PlayMotion((uint)selector, false, new[] { 0u, 0u, (uint)selector }); session.Tick(0);
            var deadline = EditorApplication.timeSinceStartup + 30;
            while (session.IsMotionStartPending || !session.HasVisiblePublishedAppearance)
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new InvalidOperationException("模型／动作发布超时");
                session.Tick(.001f); await Task.Yield();
            }
            if (session.MotionOwner == null) throw new InvalidOperationException("动作未绑定原生阶段控制器");
            session.SetVisible(true);
            EnsureCaptureSkins();
        }
        private static void EnsureCaptureSkins()
        {
            // Clothing and legs are associated owners beside Container, not children
            // of the head controller. Capture every published skin under this actor.
            foreach (var source in captureRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (captureSkins.Any(skin => skin.Source == source) || !source.enabled) continue;
                var host = new GameObject("Offline CPU skin capture");
                var mesh = new Mesh(); host.AddComponent<MeshFilter>().sharedMesh = mesh;
                var draw = host.AddComponent<MeshRenderer>(); draw.sharedMaterials = source.sharedMaterials;
                draw.sortingLayerID = source.sortingLayerID; draw.sortingOrder = source.sortingOrder;
                host.layer = source.gameObject.layer;
                captureSkins.Add(new CaptureSkin { Source = source, Mesh = mesh, Draw = draw });
                source.enabled = false;
            }
        }
        private static void Sample(int phase, float frame, float seconds)
        {
            var owner = session.MotionOwner;
            Phase.SetValue(owner, phase); owner.Frame = Math.Max(0, frame); owner.Flags = 2;
            session.Tick(0);
            var gaze = loaded.Container.GetComponent<LovePlusNativeGazeController>();
            gaze?.RestoreAnimation(); gaze?.SampleHead(seconds);
            SampleFace.Invoke(loaded.Presentation, null); gaze?.SampleEyes(seconds);
            foreach (var matrices in loaded.Container.GetComponentsInChildren<LovePlusNativeBoneMatrices>(true)) matrices.Publish();
            skinDirty = true;
        }
        private static Bounds Bounds()
        {
            // The two fixed scene roots are not visible geometry; including them makes a
            // translated actor shrink toward an origin which is outside its body.
            var values = loaded.ActiveControllerBones.Where(value => value.Key >= 12 && value.Key < 152).Select(value => Position(value.Value)).ToArray();
            var bounds = new Bounds(values[0], Vector3.zero); foreach (var point in values.Skip(1)) bounds.Encapsulate(point);
            return bounds;
        }
        private static void Frame(Bounds bounds, bool face)
        {
            if (face)
            {
                var head = Position(loaded.ActiveControllerBones[0x98]);
                bounds = new Bounds(head - Vector3.up * stature * .03f, new Vector3(stature * .20f, stature * .30f, stature * .3f));
            }
            var center = bounds.center;
            camera.orthographicSize = Mathf.Max(bounds.extents.y * 1.12f, bounds.extents.x * height / width * 1.12f, stature * .1f);
            var side = Environment.GetEnvironmentVariable("LOVEPLUS_REVIEW_BACK") == "1" ? -1f : 1f;
            camera.transform.position = center + Vector3.forward * side * Mathf.Max(4, bounds.size.magnitude * 2);
            camera.transform.LookAt(center); camera.farClipPlane = Mathf.Max(100, bounds.size.magnitude * 6);
        }
        private static void Render()
        {
            BakeCaptureSkins();
            // Appearance publication can re-enable the source renderers. They must
            // stay hidden or their cached pose overlays the sampled capture mesh.
            foreach (var skin in captureSkins) skin.Source.enabled = false;
            if (captureRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(renderer => renderer.enabled && renderer.gameObject.activeInHierarchy))
                throw new InvalidOperationException("存在未纳入逐采样蒙皮的可见模型，拒绝发布不完整预览");
            camera.Render(); var previous = RenderTexture.active; RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply(false); RenderTexture.active = previous;
        }
        private static void BakeCaptureSkins()
        {
            if (!skinDirty) return;
            foreach (var skin in captureSkins)
            {
                skin.Draw.enabled = skin.Source.gameObject.activeInHierarchy;
                if (!skin.Draw.enabled) continue;
                skin.Draw.transform.SetPositionAndRotation(skin.Source.transform.position, skin.Source.transform.rotation);
                skin.Draw.transform.localScale = skin.Source.transform.lossyScale;
                skin.Source.BakeMesh(skin.Mesh, false);
                skin.Mesh.RecalculateBounds();
                skin.Source.GetPropertyBlock(skinProperties); skin.Draw.SetPropertyBlock(skinProperties);
            }
            skinDirty = false;
        }
        private static void ReleaseCaptureSkins()
        {
            foreach (var skin in captureSkins)
            {
                if (skin.Source != null) skin.Source.enabled = true;
                if (skin.Draw != null) UnityEngine.Object.Destroy(skin.Draw.gameObject);
                UnityEngine.Object.Destroy(skin.Mesh);
            }
            captureSkins.Clear();
        }
        private static Bounds CaptureBounds()
        {
            BakeCaptureSkins();
            var draws = captureSkins.Select(skin => (Renderer)skin.Draw)
                .Concat(captureRoot.GetComponentsInChildren<MeshRenderer>(true))
                .Where(draw => draw.enabled && draw.gameObject.activeInHierarchy).ToArray();
            if (draws.Length == 0) throw new InvalidOperationException("没有完整角色网格可供捕获");
            var bounds = draws[0].bounds;
            foreach (var draw in draws.Skip(1)) bounds.Encapsulate(draw.bounds);
            return bounds;
        }
        private sealed class Movie : IDisposable
        {
            private readonly Process process; private readonly string path, temporary;
            public Movie(string path)
            {
                this.path = path; temporary = path + ".partial.mp4"; Directory.CreateDirectory(Path.GetDirectoryName(path));
                var info = new ProcessStartInfo(ffmpeg) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true, CreateNoWindow = true };
                foreach (var value in new[] { "-hide_banner", "-loglevel", "error", "-y", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", $"{width}x{height}", "-r", fps.ToString(), "-i", "-", "-an", "-vf", "vflip", "-c:v", "libx264", "-preset", "veryfast", "-crf", "24", "-pix_fmt", "yuv420p", "-movflags", "+faststart", temporary }) info.ArgumentList.Add(value);
                process = Process.Start(info);
            }
            public void Add() { var bytes = pixels.GetRawTextureData<byte>(); process.StandardInput.BaseStream.Write(bytes.ToArray(), 0, bytes.Length); }
            public void Dispose()
            {
                process.StandardInput.Close(); var error = process.StandardError.ReadToEnd();
                if (!process.WaitForExit(30000) || process.ExitCode != 0) throw new IOException("预览视频编码失败：" + error);
                if (File.Exists(path)) File.Delete(path); File.Move(temporary, path); process.Dispose();
            }
        }
        private static async Task CaptureFace(int girl, int face, string media)
        {
            await StartMotion(girl, 530);
            if (!session.CanApplyFace((uint)face, girl)) throw new InvalidOperationException("缺少当前角色的面部 MOT");
            session.ApplyFace(0, false);
            loaded.Presentation.GazeState.AdvanceBlink(500); Sample(1, 0, 0); Frame(Bounds(), true);
            var path = Path.Combine(output, "media", media); Directory.CreateDirectory(Path.GetDirectoryName(path));
            var targetFrame = Mathf.RoundToInt(.65f * fps); var returnFrame = Mathf.RoundToInt(2.8f * fps);
            using (var movie = new Movie(path + ".mp4"))
                for (var frame = 0; frame < fps * 4; frame++)
                {
                    if (frame == targetFrame) session.ApplyFace(new LovePlusFaceCommand((uint)face, false, new[] { 100u, 0u, (uint)face }));
                    if (frame == returnFrame) session.ApplyFace(0, false);
                    Sample(1, 0, 1f / fps); Render(); movie.Add();
                    if (frame == fps * 2) File.WriteAllBytes(path + ".png", pixels.EncodeToPNG());
                }
            Write(path + ".json", new { status = "ready", sourceId, captureVersion = 12, skinning = "cpu-baked-all-owners", video = media + ".mp4", poster = media + ".png", duration = 4, phases = 3,
                phaseStarts = new[] { 0f, targetFrame / (float)fps, returnFrame / (float)fps },
                note = face == 0 ? "普通基准；不切换其他表情；保留眨眼" : "普通 → 目标表情（强度100）→ 普通；非语音口型" });
        }
        private static async Task CaptureMotion(int girl, int selector, int index, string media)
        {
            await StartMotion(girl, selector); session.ApplyFace(0, false);
            var motion = native["motions"][index]; var phases = motion["phases"].ToArray();
            var path = Path.Combine(output, "media", media); Directory.CreateDirectory(Path.GetDirectoryName(path));
            var measurements = new List<object>(); var times = new List<float>(); float elapsed = 0; var posterWritten = false;
            using (var movie = new Movie(path + ".mp4"))
                foreach (var phase in phases.Select((value, ordinal) => new { value, ordinal }))
                {
                    var duration = Math.Max(1, (int)phase.value["duration"]) / 30f; var frames = Math.Max(2, Mathf.CeilToInt(duration * fps));
                    times.Add(elapsed);
                    for (var n = 0; n < frames; n++)
                    {
                        Sample(phase.ordinal + 1, Math.Min((int)phase.value["duration"] - .01f, n * 30f / fps), 1f / fps);
                        Frame(CaptureBounds(), false);
                        Render(); var visible = true; movie.Add();
                        if (!posterWritten && visible) { File.WriteAllBytes(path + ".png", pixels.EncodeToPNG()); posterWritten = true; }
                        if (n % 3 == 0)
                        {
                            var bones = loaded.ActiveControllerBones; var head = bones[0x21];
                            measurements.Add(new { time = elapsed + n / (float)fps, head = V(head.position), rotation = V(head.localEulerAngles),
                                left = V(bones[leftHand].position), right = V(bones[rightHand].position), root = V(bones.OrderBy(value => value.Key).First().Value.position) });
                        }
                    }
                    elapsed += frames / (float)fps;
                }
            if (!posterWritten) throw new InvalidOperationException("整个动作均未出现可见人物，不能发布空预览");
            Write(path + ".json", new { status = "ready", sourceId, captureVersion = 12, skinning = "cpu-baked-all-owners", video = media + ".mp4", poster = media + ".png", duration = elapsed, phases = phases.Length,
                selector, motionIndex = index, phaseStarts = times, stature, measurements, framing = "baked-mesh-bounds",
                note = "全部模型逐采样CPU蒙皮；完整网格取景；普通表情；无场景物件／布料物理" });
        }
        private static bool Ready(string media)
        {
            var path = Path.Combine(output, "media", media + ".json");
            if (!File.Exists(path)) return false;
            try
            {
                var data = JObject.Parse(File.ReadAllText(path));
                var version = (int?)data["captureVersion"];
                return (string)data["status"] == "ready" && (string)data["sourceId"] == sourceId &&
                    version >= 12 && (bool?)data["needsReframe"] != true &&
                    File.Exists(Path.Combine(output, "media", media + ".mp4"));
            }
            catch { return false; }
        }
        private static void Failure(string media, Exception error)
        { failed++; Write(Path.Combine(output, "media", media + ".json"), new { status = "failed", sourceId, reason = error.GetType().Name + ": " + error.Message }); }
        private static void Progress(string message)
        { Write(Path.Combine(output, "capture-progress.json"), new { message, completed, failed, updatedUtc = DateTime.UtcNow }); Debug.Log("PERFORMANCE_REVIEW: " + message); }
        private static void Write(string path, object value)
        { Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllText(path + ".tmp", JsonConvert.SerializeObject(value, Formatting.None)); if (File.Exists(path)) File.Delete(path); File.Move(path + ".tmp", path); }
    }
}
