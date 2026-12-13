using System;
using System.Collections.Generic;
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
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Real default-descriptor resource/assembly path. Original ARM
    /// references are independent inputs; the framing is diagnostic only.</summary>
    public static class LovePlusDefaultControllerSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static string folder;
        private static int result, checks;
        private enum ValidationMode { Descriptor, Baseline, NativeVertices }
        private static ValidationMode validationMode;
        private static bool oldOptionsEnabled;
        private static EnterPlayModeOptions oldOptions;

        public static void RunSkinningFromCommandLine()
        {
            Begin(ValidationMode.NativeVertices);
        }

        public static void RunBaselineFromCommandLine() => Begin(ValidationMode.Baseline);

        public static void RunFromCommandLine() => Begin(ValidationMode.Descriptor);

        private static void Begin(ValidationMode mode)
        {
            validationMode = mode;
            folder = Path.GetFullPath("build/default-controller-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(folder);
            checks = 0; result = 1;
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.playModeStateChanged += Changed;
            EditorApplication.isPlaying = true;
        }

        private static async void Changed(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= Changed;
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                EditorApplication.Exit(result); return;
            }
            if (change != PlayModeStateChange.EnteredPlayMode) return;
            var root = new GameObject("Default controller resource regression");
            var avatar = root.AddComponent<LovePlusCharacterAvatarController>();
            var session = new LovePlusExternalModelCommandSession(root.transform, avatar);
            var reports = new List<object>();
            var timings = new List<object>();
            var currentCase = -1;
            void SampleTiming(string phase, double milliseconds)
            {
                if (phase.StartsWith("native-controller/", StringComparison.Ordinal))
                    timings.Add(new { currentCase, phase, milliseconds });
            }
            LovePlusModelLoadTiming.Sampled += SampleTiming;
            Exception failure = null;
            try
            {
                if (validationMode == ValidationMode.NativeVertices)
                {
                    await LovePlusNativeSkinningSmokeTest.RunAsync();
                    result = 0;
                    return;
                }
                var data = JObject.Parse(File.ReadAllText("tools/data/slot_zero_controller_native.json"));
                Need((string)data["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                    "Unverified retail controller fixture.");
                var order = new[] { 0, 1, 2, 2, 1, 0 };
                for (var index = 0; index < order.Length; index++)
                {
                    var girl = order[index];
                    currentCase = index;
                    if (validationMode == ValidationMode.Baseline)
                    {
                        if (index < 3)
                            await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState((uint)girl,
                                new uint?[7], Array.Empty<uint>()));
                        else
                            await session.ApplyAppearanceStateAsync(new LovePlusFashionAppearanceState((uint)girl,
                                null, data["controllers"][girl]["hair_color_rgb"].ToObject<uint[]>(), 0, null));
                        Need(session.ActiveFashionComponentIds.Count == 0,
                            "Baseline preparation instantiated a donor scene or fabricated explicit hair.");
                    }
                    else await session.ApplyRoleDefaultDescriptorAsync(girl);
                    Need(session.HasLoadedExternalModel && !session.IsAppearanceLoading,
                        "Controller route did not publish: " + session.Status);
                    if (validationMode == ValidationMode.Descriptor)
                        Need(session.CurrentVariantId.StartsWith("role-default:", StringComparison.Ordinal),
                            "The descriptor fixture used a different route.");
                    var loaded = (LovePlusLoadedPerformanceModel)typeof(LovePlusExternalModelCommandSession)
                        .GetField("loaded", Private).GetValue(session);
                    Need(loaded.ActiveControllerBones?.Count == 254,
                        "Default descriptor retained the opening controller instead of its slot0 hair: girl=" + girl);
                    var fixture = data["controllers"].Single(row => row.Value<int>("girl") == girl);
                    var referenceError = VerifyReference(session, loaded, fixture);
                    var paletteChecks = VerifyPalettes(session, fixture);
                    if (validationMode == ValidationMode.Baseline && index == 2)
                    {
                        ((LovePlusPerformanceModelCache)typeof(LovePlusExternalModelCommandSession)
                            .GetField("componentCache", Private).GetValue(session)).Clear();
                        VerifyReference(session, loaded, fixture);
                        VerifyPalettes(session, fixture);
                    }
                    session.SetVisible(true);
                    session.PlayMotion(0, false);
                    for (var frame = 0; frame < 20; frame++) { session.Tick(1f / 60); await Task.Yield(); }
                    Need(!string.IsNullOrEmpty(session.CurrentMotion), "The rebound controller lost actual motion playback.");
                    Capture(root, session, index);
                    reports.Add(new { index, girl, referenceError, paletteChecks, motion = session.CurrentMotion,
                        source = fixture.Value<string>("source_bone") });
                    if (index == 2)
                    {
                        session.Deactivate();
                        Need(!session.HasLoadedExternalModel && session.PublishedDrawOwners.Count == 0,
                            "Deactivation retained a controller/draw owner.");
                    }
                }
                currentCase = 6;
                if (validationMode == ValidationMode.Baseline)
                    ((LovePlusPerformanceModelCache)typeof(LovePlusExternalModelCommandSession)
                        .GetField("modelCache", Private).GetValue(session)).Clear();
                var retiring = validationMode == ValidationMode.Baseline
                    ? session.ActivateAsync(1) : session.ApplyRoleDefaultDescriptorAsync(1);
                var wasPending = !retiring.IsCompleted;
                session.Deactivate();
                if (validationMode == ValidationMode.Baseline) await session.ActivateAsync(2);
                else await session.ApplyRoleDefaultDescriptorAsync(2);
                var replacement = session.ActiveVisual;
                await retiring;
                Need(wasPending && session.ActiveVisual == replacement && !session.IsAppearanceLoading &&
                    session.SelectedGirl == 2, "A cancelled descriptor load replaced the new controller, or no pending load was tested.");
                var reopened = (LovePlusLoadedPerformanceModel)typeof(LovePlusExternalModelCommandSession)
                    .GetField("loaded", Private).GetValue(session);
                var reopenedFixture = data["controllers"].Single(row => row.Value<int>("girl") == 2);
                var reopenedReference = VerifyReference(session, reopened, reopenedFixture);
                var reopenedPalette = VerifyPalettes(session, reopenedFixture);
                session.SetVisible(true); session.PlayMotion(0, false);
                for (var frame = 0; frame < 20; frame++) { session.Tick(1f / 60); await Task.Yield(); }
                Capture(root, session, 6);
                reports.Add(new { index = 6, girl = 2, cancelledPending = wasPending,
                    referenceError = reopenedReference, paletteChecks = reopenedPalette });
                result = 0;
                Debug.Log("LOVEPLUS_DEFAULT_CONTROLLER_OK checks=" + checks + " publications=7 captures=14 output=" + folder);
            }
            catch (Exception error) { failure = error; Debug.LogException(error); }
            finally
            {
                session.Dispose(); UnityEngine.Object.DestroyImmediate(root);
                LovePlusModelLoadTiming.Sampled -= SampleTiming;
                File.WriteAllText(Path.Combine(folder, "result.json"), JsonConvert.SerializeObject(new
                {
                    passed = result == 0, checks, reports, timings, failure = failure?.ToString(),
                    mode = validationMode.ToString(),
                    scope = "Actual descriptor loader and resource composition; three heroines, repeat/cache reuse, deactivate/reopen and pending cancellation/new owner. Original ARM references/palettes and immutable GLB inverses; diagnostic framed PNGs. No natural Date/Lplus entry, original pixels, Android or device claim."
                }, Formatting.Indented));
                EditorApplication.isPlaying = false;
            }
        }

        private static object VerifyReference(LovePlusExternalModelCommandSession session,
            LovePlusLoadedPerformanceModel loaded, JToken fixture)
        {
            loaded.RestoreReferencePose();
            var matrices = LovePlusNativeBoneMatrices.Bind(loaded.Container);
            matrices.RegisterBones(loaded.ActiveControllerBones.Values); matrices.ResetPose();
            var inverse = (Dictionary<Transform, Matrix4x4>)typeof(LovePlusLoadedPerformanceModel)
                .GetField("controllerBindposes", Private).GetValue(loaded);
            var components = (List<LovePlusLoadedDebugModel>)typeof(LovePlusExternalModelCommandSession)
                .GetField("fashionComponents", Private).GetValue(session);
            var hair = components.SingleOrDefault(component => component.Asset.Entry.component_role == "hair");
            var library = (LovePlusModelDebugLibrary)typeof(LovePlusExternalModelCommandSession)
                .GetField("modelLibrary", Private).GetValue(session);
            var sourceId = fixture.Value<string>("source_bone")
                .Replace("extracted/partition0/romfs/Image/", "").Replace(".bone", "");
            var asset = hair?.Asset ?? library.Find(sourceId);
            Need(loaded.ActiveControllerSourceId == asset.Entry.id, "Controller source did not follow the actual loaded model.");
            if (hair == null)
            {
                var declared = loaded.Container.GetComponent<LovePlusModelIdentity>().Document["extras"]["components"]
                    .Single(component => component.Value<string>("role") == "hair").Value<string>("sourceBone");
                Need(declared.EndsWith("/" + sourceId + ".bone", StringComparison.Ordinal),
                    "The actual baseline declares a different source hair.");
            }
            var sourceBytes = asset.ReadModelBytes();
            var originalInverse = ReadSourceInverse(sourceBytes);
            using var sha = System.Security.Cryptography.SHA256.Create();
            var sourceSha256 = BitConverter.ToString(sha.ComputeHash(sourceBytes)).Replace("-", "").ToLowerInvariant();
            var maximum = 0f; var sourceError = 0f; var nativeInverseDifference = 0f;
            var rotationError = 0f;
            var errors = new List<object>();
            foreach (var row in fixture["bones"])
            {
                var id = row.Value<int>("id");
                Need(loaded.ActiveControllerBones.TryGetValue(id, out var bone) && bone.name == "bone_" + row["slot"],
                    "Controller ID/slot differs from selected native BONE: " + id);
                var world = matrices.World(bone);
                var actualInverse = LovePlusNativeBoneMatrices.Native(inverse[bone]);
                var expectedInverse = originalInverse[row.Value<int>("slot")];
                for (var r = 0; r < 3; r++)
                    for (var c = 0; c < 4; c++)
                    {
                        var error = Mathf.Abs(world[r, c] - row["reference_world"][r * 4 + c].Value<float>());
                        maximum = Mathf.Max(maximum, error);
                        if (c < 3) rotationError = Mathf.Max(rotationError, error);
                        var delta = Mathf.Abs(actualInverse[r, c] - expectedInverse[r, c]);
                        sourceError = Mathf.Max(sourceError, delta);
                        nativeInverseDifference = Mathf.Max(nativeInverseDifference,
                            Mathf.Abs(actualInverse[r, c] - row["inverse_reference"][r * 4 + c].Value<float>()));
                        errors.Add(new { id, row = r, column = c, worldError = error,
                            sourceInverseError = delta, actualInverse = actualInverse[r, c], expectedInverse = expectedInverse[r, c] });
                    }
            }
            File.WriteAllText(Path.Combine(folder, "reference-girl" + fixture["girl"] + ".json"),
                JsonConvert.SerializeObject(new { maximum, rotationError, sourceError, nativeInverseDifference, errors }, Formatting.Indented));
            //World comparison includes the known256-step native trig versus
            //Unity/DAE conversion. Reference provenance is checked separately
            //against the immutable GLB accessor; it cannot inherit that margin.
            Need(maximum < .002f && rotationError < .0003f,
                "Default controller world reference differs: " + maximum + "/" + rotationError);
            Need(sourceError < .0001f, "Selected controller retained overwritten donor inverse references: " + sourceError);
            return new { maximum, rotationError, sourceError, nativeInverseDifference, sourceSha256,
                asset = asset.Entry.id, offset = asset.Entry.store_offset, length = asset.Entry.store_length };
        }

        private static Dictionary<int, Matrix4x4> ReadSourceInverse(byte[] bytes)
        {
            using var reader = new BinaryReader(new MemoryStream(bytes));
            Need(reader.ReadUInt32() == 0x46546c67 && reader.ReadUInt32() == 2, "Invalid original GLB source.");
            var length = reader.ReadUInt32(); var jsonLength = reader.ReadInt32();
            Need(length == bytes.Length && reader.ReadUInt32() == 0x4e4f534a, "Invalid GLB JSON chunk.");
            var json = JObject.Parse(System.Text.Encoding.UTF8.GetString(reader.ReadBytes(jsonLength)));
            var binaryLength = reader.ReadInt32();
            Need(reader.ReadUInt32() == 0x004e4942, "Missing GLB binary chunk.");
            var binary = reader.ReadBytes(binaryLength);
            var result = new Dictionary<int, Matrix4x4>();
            var flip = Matrix4x4.Scale(new Vector3(-1, 1, 1));
            foreach (var skin in json["skins"])
            {
                var accessor = json["accessors"][skin.Value<int>("inverseBindMatrices")];
                Need(accessor.Value<int>("componentType") == 5126 && accessor.Value<string>("type") == "MAT4" &&
                    accessor["sparse"] == null, "Unsupported immutable source inverse accessor.");
                var view = json["bufferViews"][accessor.Value<int>("bufferView")];
                Need(view.Value<int>("buffer") == 0 && accessor.Value<int>("count") == skin["joints"].Count(),
                    "Invalid source inverse palette.");
                var offset = (view.Value<int?>("byteOffset") ?? 0) + (accessor.Value<int?>("byteOffset") ?? 0);
                var stride = view.Value<int?>("byteStride") ?? 64;
                for (var index = 0; index < accessor.Value<int>("count"); index++)
                {
                    var slot = json["nodes"][skin["joints"][index].Value<int>()]["extras"].Value<int>("boneSlot");
                    var matrix = new Matrix4x4();
                    for (var element = 0; element < 16; element++) matrix[element] = BitConverter.ToSingle(binary, offset + index * stride + element * 4);
                    matrix = LovePlusNativeBoneMatrices.Native(flip * matrix * flip);
                    if (result.TryGetValue(slot, out var previous))
                        for (var element = 0; element < 16; element++) Need(previous[element] == matrix[element], "Source skins disagree on their BONE reference.");
                    else result.Add(slot, matrix);
                }
            }
            Need(result.Count == 254, "Original GLB source lacks controller slots.");
            return result;
        }

        private static int VerifyPalettes(LovePlusExternalModelCommandSession session, JToken fixture)
        {
            var loaded = (LovePlusLoadedPerformanceModel)typeof(LovePlusExternalModelCommandSession)
                .GetField("loaded", Private).GetValue(session);
            var matrices = LovePlusNativeBoneMatrices.Bind(loaded.Container); matrices.Publish();
            var originals = (Dictionary<Transform, Transform>)typeof(LovePlusNativeBoneMatrices)
                .GetField("originals", Private).GetValue(matrices);
            var count = 0;
            foreach (var renderer in session.PublishedDrawOwners.SelectMany(owner => owner.Renderers).OfType<SkinnedMeshRenderer>())
            {
                var source = renderer.sharedMaterial.GetTag("LovePlusSourceModel", false);
                var row = fixture["palettes"].Concat(fixture["baseline_palettes"] ?? new JArray()).SingleOrDefault(value => value.Value<string>("source_bone")
                    .EndsWith("/" + source + ".bone", StringComparison.Ordinal));
                var ownHair = source == fixture.Value<string>("source_bone")
                    .Replace("extracted/partition0/romfs/Image/", "").Replace(".bone", "");
                Need(row != null || ownHair, "Missing independent source palette for visible model " + source);
                var skin = renderer.GetComponent<LovePlusControllerSkinMesh>();
                Need(skin != null, "The published component lost its original skin inputs.");
                var sourceBones = (Transform[])typeof(LovePlusControllerSkinMesh)
                    .GetProperty("SourceBones", Private).GetValue(skin);
                var actual = renderer.bones;
                Need(actual.Length == sourceBones.Length, "Source/controller skin palette lengths differ.");
                for (var index = 0; index < actual.Length; index++)
                {
                    var sourceSlot = int.Parse(sourceBones[index].name.Substring("bone_".Length));
                    var expectedSlot = ownHair ? sourceSlot : row["expected_slots"][sourceSlot].Value<int>();
                    var expectedId = fixture["bones"][expectedSlot].Value<int>("id");
                    var bone = originals.TryGetValue(actual[index], out var original) ? original : actual[index];
                    Need(bone == loaded.ActiveControllerBones[expectedId],
                        "Published component still uses a stale controller slot: " + source + "/" + sourceSlot);
                    count++;
                }
            }
            Need(count > 0, "No actual published component palettes checked.");
            return count;
        }

        private static void Capture(GameObject root, LovePlusExternalModelCommandSession session, int index)
        {
            var shell = new GameObject("Diagnostic capture host"); shell.SetActive(false);
            var host = shell.AddComponent<LovePlusDemoBootstrap>();
            var canvasNode = new GameObject("Diagnostic empty UI", typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasNode.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var cameraNode = new GameObject("Actual diagnostic world camera", typeof(Camera));
            var camera = cameraNode.GetComponent<Camera>(); camera.enabled = false;
            var presentation = cameraNode.AddComponent<LovePlusCameraPresentationController>();
            try
            {
                void Set(string name, object value) => typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(host, value);
                Set("canvas", canvas); Set("worldCamera", camera); Set("cameraPresentation", presentation);
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.white;
                camera.nearClipPlane = .01f; camera.farClipPlane = 100; camera.fieldOfView = 24;
                var renderers = session.PublishedDrawOwners.SelectMany(owner => owner.Renderers)
                    .Where(renderer => renderer.enabled && renderer.gameObject.activeInHierarchy).ToArray();
                Need(renderers.Length > 0, "No actual visible draw owners to capture.");
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
                var distance = Mathf.Max(bounds.size.y, bounds.size.x * 2.25f) / (2 * Mathf.Tan(12 * Mathf.Deg2Rad)) * 1.15f;
                camera.transform.position = bounds.center + Vector3.forward * distance;
                camera.transform.LookAt(bounds.center);
                foreach (var height in new[] { 1280, 1600 })
                    LovePlusScenarioCapture.Capture(host, folder, "case" + index + "-" + height, 720, height);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(shell); UnityEngine.Object.DestroyImmediate(canvasNode);
                UnityEngine.Object.DestroyImmediate(cameraNode);
            }
        }

        private static void Need(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
            checks++;
        }
    }
}
