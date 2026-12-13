using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    // Exercise the actual external model owner without depending on title UI.
    public static class LovePlusExternalPresentationSmokeTest
    {
        private static LovePlusExternalModelCommandSession session;
        private static int result;
        private static double deadline;
        private static bool pauseTick;

        public static void RunFromCommandLine()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.isPlaying = true;
        }

        private static async void OnPlayMode(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= OnPlayMode;
                EditorApplication.Exit(result);
                return;
            }
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            var root = new GameObject("External presentation regression");
            var avatar = root.AddComponent<LovePlusCharacterAvatarController>();
            session = new LovePlusExternalModelCommandSession(root.transform, avatar);
            deadline = EditorApplication.timeSinceStartup + 180;
            EditorApplication.update += Tick;
            var previousSkinWeights = QualitySettings.skinWeights;
            QualitySettings.skinWeights = SkinWeights.TwoBones;
            try
            {
                VerifyBoneIdentity();
                await LovePlusNativeSkinningSmokeTest.RunAsync();
                var fashion = LovePlusFashionDocument.FromJson(File.ReadAllText(
                    Path.Combine(LovePlusExternalContentRoot.DefaultPath,
                        "performance/unity_fashion_v1.json")));
                await session.ActivateAsync(0);
                Require(session.HasLoadedExternalModel && session.FullAnimationPackReady,
                    "External model and complete MOT pack must load: " + session.Status);
                Require((int)QualitySettings.skinWeights >= 4,
                    "Mobile quality silently reduced native skin influences during import");
                VerifySkinWeights(root);
                VerifyNativeSkirtPose();
                session.Deactivate();
                await session.ActivateAsync(0);
                var materialErrors = 0;
                Application.LogCallback onMaterialLog = (message, trace, type) =>
                {
                    if (type == LogType.Error || type == LogType.Exception) materialErrors++;
                };
                Application.logMessageReceived += onMaterialLog;
                try
                {
                    LovePlusDemoBootstrap.ApplyFashionMaterialState(
                        session.ActiveVisual, new uint[] { 32, 24, 20 }, 0, null);
                }
                finally
                {
                    Application.logMessageReceived -= onMaterialLog;
                }
                Require(materialErrors == 0,
                    "Fashion material pass queried absent textures on debug line renderers");
                session.PlayMotion(2, true);
                session.PlayMotion(3, true);
                session.ApplyFace(15, true);
                session.Tick(.05f);
                Require(session.HasQueuedMotion && session.QueuedMotionSelector == 3 &&
                    !session.IsMotionStartPending && !session.IsMotionComplete &&
                    !session.ActivePresentation.ExternalBodyDriven && session.FaceCommands.QueuedSelector == 15,
                    "An external actor without a current motion must retain the last successor and its queued face.");
                Debug.Log("LOVEPLUS_EXTERNAL_NEXT_MOTION_IDLE_OK");
                session.PlayMotion(1, false);
                // Original 0x1fdf0c starts even a zero-delay request on the
                // owner update, not synchronously inside the script command.
                Require(!session.ActivePresentation.ExternalBodyDriven && !session.HasQueuedMotion,
                    "motion started early or retained the previous successor slot");
                session.Tick(0);
                Require(session.ActivePresentation.ExternalBodyDriven,
                    "MOT did not take ownership of the visible skeleton");
                pauseTick = true;
                session.Tick(.05f);
                var beforeDelayFrame = session.MotionPhaseFrame;
                var beforeDelayName = session.CurrentMotion;
                session.PlayMotion(2, false, new uint[] { 200, 100, 2 });
                Require(session.CurrentMotion == beforeDelayName && !session.HasMotionReached(1),
                    "motion start delay was ignored");
                session.Tick(.05f);
                Require(session.CurrentMotion == beforeDelayName && session.MotionPhaseFrame > beforeDelayFrame,
                    "outgoing motion froze during start delay");
                session.Tick(.2f);
                Require(session.CurrentMotion != beforeDelayName, "delayed motion never started");
                // Finish any native blend before the existing queue checks.
                // Model time is capped at about 66.66 ms/update (0x5bd7e8),
                // unlike command deadlines. Eight 25 ms steps retain 200 ms.
                for (var frame = 0; frame < 8; frame++) session.Tick(.025f);
                session.PlayMotion(1, false, new uint[] { 0, 1 });
                session.Tick(0);
                pauseTick = false;
                var headManm = session.ActiveVisual.GetComponent<LovePlusNativeHeadManm>();
                Require(headManm != null && headManm.BindingCount > 0,
                    "Actual character head MANM failed to bind its material symbol");
                session.ApplyFace(9, false);
                Require(headManm.PlaybackEnabled, "Native face 9 did not enable head MANM");
                session.ApplyFace(1, false);
                Require(!headManm.PlaybackEnabled, "Native face 1 did not stop head MANM");
                Require(session.ActivePresentation.ExternalBodyDriven && !session.IsMotionComplete,
                    "setFace cancelled body playback");
                session.PlayMotion(3, true);
                session.PlayMotion(2, true);
                session.ApplyFace(2, true);
                Require(session.HasQueuedMotion && session.QueuedMotionSelector == 2,
                    "nextMotion replaced the current body motion");
                await Until(() => !session.HasQueuedMotion && !session.IsMotionStartPending);
                Require(session.ActivePresentation.CurrentFaceSelector == 2,
                    "setNextFace did not apply when the queued external motion started");
                await Until(() => session.IsMotionComplete);

                foreach (var selector in new uint[] { 77, 78, 83 })
                {
                    Require(fashion.TryResolveCloth(0, selector, 0, out var cloth),
                        "Missing FSP selector " + selector);
                    Require(fashion.TryResolveCloth(0,
                            checked((uint)cloth.Record.linked_leg_selector), 0, out var linkedLeg),
                        "Missing linked leg for " + selector);
                    await session.ApplyFashionStateAsync(new LovePlusCommittedFashionState(
                        0, cloth, null, Array.Empty<uint>(), new uint[] { 32, 24, 20 },
                        0, null, 0, 0, 0, 0, new[] { cloth, linkedLeg }));
                    Require(session.CurrentVariantId == $"fsp:manaka:0x{selector:x}:v0",
                        "Cloth did not resolve: " + selector + " " + session.Status);
                    Require(session.ActiveFashionComponentIds.Distinct().Count() ==
                            session.ActiveFashionComponentIds.Count,
                        "Duplicate components survived a fashion commit");
                    VerifySkinWeights(root);
                    if (selector == 77 || selector == 78)
                        Require(session.ActiveFashionComponentIds.Count == 8,
                            "Native uniform did not fill all seven lower slots");
                    if (selector == 83)
                    {
                        Require(session.ActiveFashionComponentIds.Contains("Package_00322/m_01_006"),
                            "Selector 83 did not load its native MDL descriptor");
                        Require(session.ActiveFashionComponentIds.Count == 2,
                            "Body coverage did not limit the lower slots");
                    }
                }
                Require(fashion.TryResolveCloth(0, 77, 0, out var uniform),
                    "Missing uniform fixture");
                Require(fashion.TryResolveCloth(0, 660, 0, out var manualLeg),
                    "Missing manual-leg fixture");
                await session.ApplyFashionStateAsync(new LovePlusCommittedFashionState(
                    0, uniform, null, Array.Empty<uint>(), new uint[] { 32, 24, 20 },
                    0, null, 0, 0, 0, 0, new[] { uniform, manualLeg }));
                Require(session.ActiveFashionComponentIds.Contains("Package_00718/m_04_000_06") &&
                    !session.ActiveFashionComponentIds.Contains("Package_00720/m_04_001_06") &&
                    !session.AppliedFashionTexturePaths.Contains("Package_00727/m_04_005_fo.png"),
                    "Manual leg failed to replace the implicit leg geometry and texture selection");
                Require(fashion.TryResolveCloth(0, 83, 1, out var variant), "Missing selector 83 v1");
                session.PlayMotion(1, false);
                session.Tick(0.2f);
                var elapsedBeforeCloth = session.MotionElapsedSeconds;
                var frameBeforeCloth = session.MotionPhaseFrame;
                Require(elapsedBeforeCloth > 0f, "Motion continuity fixture never advanced");
                pauseTick = true;
                await session.ApplyFashionStateAsync(new LovePlusCommittedFashionState(
                    0, variant, null, Array.Empty<uint>(), new uint[] { 32, 24, 20 },
                    0, null, 0, 0, 0, 0));
                pauseTick = false;
                Require(Mathf.Abs(session.MotionElapsedSeconds - elapsedBeforeCloth) < 0.0001f &&
                        Mathf.Abs(session.MotionPhaseFrame - frameBeforeCloth) < 0.0001f,
                    "Fashion reload restarted the current motion clock");
                Require(session.AppliedFashionTexturePaths.Contains(
                        "Package_00321/m_01_006_bo.png") &&
                    !session.AppliedFashionTexturePaths.Contains("Package_00329/m_01_010_bo.png"),
                    "Variant auxiliary did not override the main texture package");
                var reload = session.ApplyFashionStateAsync(new LovePlusCommittedFashionState(
                    0, variant, null, Array.Empty<uint>(), new uint[] { 32, 24, 20 },
                    0, null, 0, 0, 0, 0));
                session.PlayMotion(1, false);
                session.PlayMotion(2, true);
                session.ApplyFace(3, true);
                await reload;
                Require(!session.IsMotionComplete && session.HasQueuedMotion &&
                        session.QueuedMotionSelector == 2,
                    "Fashion reload discarded motion commands issued while loading");
                await Until(() => !session.HasQueuedMotion && !session.IsMotionStartPending);
                Require(session.ActivePresentation.CurrentFaceSelector == 3,
                    "Fashion reload discarded queued face");
                await VerifyRegionPresentation();
                await VerifyGazePresentation();
                await VerifyMotionOwnerHistory();
                await VerifyClothingMotionAxis(fashion);
                Debug.Log("LOVEPLUS_EXTERNAL_PRESENTATION_SMOKE_OK");
                result = 0;
            }
            catch (Exception exception)
            {
                result = 1;
                Debug.LogError("LOVEPLUS_EXTERNAL_PRESENTATION_SMOKE_FAILED: " + exception);
            }
            finally
            {
                QualitySettings.skinWeights = previousSkinWeights;
                EditorApplication.update -= Tick;
                session.Dispose();
                session = null;
                UnityEngine.Object.Destroy(root);
                EditorApplication.isPlaying = false;
            }
        }

        private static void Tick()
        {
            if (!pauseTick) session?.Tick(1f / 30f);
        }

        private static void VerifySkinWeights(GameObject root)
        {
            var multipleInfluences = 0;
            foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                Require(renderer.quality == SkinQuality.Bone4, "Native skin fell back to platform quality");
                using (var counts = renderer.sharedMesh.GetBonesPerVertex())
                using (var weights = renderer.sharedMesh.GetAllBoneWeights())
                {
                    var offset = 0;
                    foreach (var count in counts)
                    {
                        var sum = 0f;
                        var nonzero = 0;
                        for (var i = 0; i < count; i++)
                        {
                            var weight = weights[offset++].weight;
                            sum += weight;
                            if (weight > 0) nonzero++;
                        }
                        Require(count == 0 || Mathf.Abs(sum - 1) < .0001f,
                            "Native vertex weights were renormalized using only two influences");
                        if (nonzero > 2) multipleInfluences++;
                    }
                }
            }
            Require(multipleInfluences > 0, "Skin regression did not exercise third/fourth influences");
            Debug.Log("LOVEPLUS_EXTERNAL_FULL_SKIN_WEIGHTS_OK: " + multipleInfluences);
        }

        private static async Task VerifyRegionPresentation()
        {
            pauseTick = true;
            var table = Newtonsoft.Json.Linq.JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>(
                "LovePlusDemo/NativeMotionRegions").text)["regions"];
            var selections = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                session.Deactivate();
                await session.ActivateAsync(girl);
                session.PlayMotion(1, false, new uint[] { 0, 1 });
                session.Tick(0);
                var bones = session.ActiveVisual.GetComponentsInChildren<Transform>(true)
                    .Where(bone => bone.name.StartsWith("bone_", StringComparison.Ordinal)).ToArray();
                var baseline = bones.Select(bone => bone.localRotation).ToArray();
                for (var regionIndex = 0; regionIndex < 2; regionIndex++)
                {
                    var region = regionIndex == 0 ? ScenarioMotionRegion.Upper : ScenarioMotionRegion.Lower;
                    for (var selector = 1; selector < table[regionIndex].Count(); selector++)
                    {
                        session.ActivePresentation.SetMotionRegionControl(region, new uint[] { 0, 0, (uint)selector });
                        session.Tick(0);
                        var state = session.MotionRegions.States[regionIndex];
                        Require(!state.Pending && state.Descriptors[2]?.First.Resource ==
                            (string)table[regionIndex][selector]["animation"], "Wrong actual region resource");
                        if (regionIndex == 0 && selector == 1)
                            Require(bones.Where((bone, index) =>
                                Quaternion.Angle(bone.localRotation, baseline[index]) > .01f).Any(),
                                "Upper-region command must change actual model bones, not only record arguments");
                        Require(bones.All(bone => float.IsFinite(bone.localRotation.x) &&
                            float.IsFinite(bone.localPosition.y)), "Non-finite region pose");
                        session.ActivePresentation.SetMotionRegionControl(region, new uint[] { 0, 0, 0 });
                        session.Tick(0);
                        Require(bones.Select((bone, index) =>
                            Quaternion.Angle(bone.localRotation, baseline[index])).Max() < .05f,
                            "Clearing a region must restore the underlying body pose");
                        selections++;
                    }
                }
                session.SetMotionRegionControl(ScenarioMotionRegion.Upper, new uint[] { 100, 200, 1 });
                session.Tick(.05f);
                Require(session.MotionRegions.HasPendingRequest && session.MotionRegions.States[0].Selector == 0,
                    "Region delay was ignored");
                session.Tick(.06f);
                Require(!session.MotionRegions.HasPendingRequest && session.MotionRegions.States[0].Transitioning,
                    "Delayed region did not start blending");
                for (var step = 0; step < 5; step++) session.Tick(.05f);
                Require(!session.MotionRegions.States[0].Transitioning, "Region blend did not finish");
                var frame = session.MotionRegions.States[0].Descriptors[2].First.Frame;
                await session.SelectGirlAsync(girl);
                Require(session.MotionRegions.States[0].Descriptors[2].First.Frame == frame,
                    "Same-girl rebind restarted region clock");
                session.Tick(.02f);
                Require(session.MotionRegions.States[0].Descriptors[2].First.Frame != frame,
                    "Rebound region stopped sampling");
            }
            session.Deactivate();
            Require(session.MotionRegions == null, "Deactivation retained region state");
            Debug.Log("LOVEPLUS_EXTERNAL_MOTION_REGIONS_OK: selections=" + selections + ", girls=3");
        }

        private static async Task VerifyClothingMotionAxis(LovePlusFashionDocument fashion)
        {
            pauseTick = true;
            session.Deactivate();
            await session.ActivateAsync(0);
            session.PlayMotion(197, false, new uint[] { 0, 197 });
            session.Tick(.05f);
            var owner = session.MotionOwner;
            var frame = owner.Frame;
            Require(fashion.TryResolveCloth(0, 84, 0, out var cloth), "Missing native clothing-axis fixture");
            var committed = new LovePlusCommittedFashionState(0, cloth, null, Array.Empty<uint>(),
                new uint[] { 32, 24, 20 }, 0, null, 0, 0, 0, 0);
            Require(LovePlusNativeMotionCatalog.VariantForClothing(committed) == 2,
                "Clothing descriptor failed to select original motion axis 2");
            await session.ApplyFashionStateAsync(committed);
            Require(ReferenceEquals(owner, session.MotionOwner) && owner.Frame == frame,
                "Changing clothing's future lookup axis reselected an already running native resource");
            session.PlayMotion(197, false, new uint[] { 0, 197 });
            session.Tick(0);
            Require(!ReferenceEquals(owner, session.MotionOwner) && session.CurrentMotion.Contains(
                LovePlusNativeMotionCatalog.Target(197, 0, 2).phase_groups[0].primary),
                "A new motion request ignored the committed clothing lookup axis");
            pauseTick = false;
            Debug.Log("LOVEPLUS_EXTERNAL_CLOTHING_MOTION_AXIS_OK: preserve current, resolve future");
        }

        private static async Task VerifyMotionOwnerHistory()
        {
            pauseTick = true;
            for (var girl = 0; girl < 3; girl++)
            {
                // Each same-girl history case needs a fresh script owner.
                // A prior case's pending explicit face otherwise correctly
                // takes precedence over this motion's default (0x1fe188).
                session.Deactivate();
                await session.ActivateAsync(girl);
                session.PlayMotion(0, false, new uint[] { 0, 0 });
                session.Tick(0);
                Require(session.ActivePresentation.CurrentFaceSelector ==
                    LovePlusNativeMotionCatalog.StartFace(LovePlusNativeMotionCatalog.Target(0,
                        LovePlusCharacterAxes.PresentationAxisFromStoryGirl((uint)girl), 0), null),
                    $"External motion omitted its native default face: girl={girl}, face={session.ActivePresentation.CurrentFaceSelector}, " +
                    $"pendingMotion={session.IsMotionStartPending}, pendingFace={session.FaceCommands.PendingSelector}, motion={session.CurrentMotion}");
                for (var frame = 0; frame < 30; frame++) session.Tick(.05f);
                session.PlayMotion(1, false, new uint[] { 200, 1 });
                session.Tick(.016f);
                var owner = session.MotionOwner;
                var first = owner.Frame;
                var previous = owner.PreviousFrame;
                var weight = owner.PreviousWeight;
                Require(owner.HasPrevious, "External body blend lacks its outgoing fragment");
                await session.SelectGirlAsync(girl);
                Require(ReferenceEquals(owner, session.MotionOwner) && owner.Frame == first &&
                    owner.PreviousFrame == previous && owner.PreviousWeight == weight,
                    "External rebind discarded dual-clock startup history");
                for (var frame = 0; frame < 4; frame++) session.Tick(.05f);
                session.PlayMotion(2, false, new uint[] { 200, 100, 2 });
                // 0x1fc670 distinguishes a face issued during the pending
                // body request from an earlier already-rendered face.
                session.ApplyFace(8, false);
                Require(session.FaceCommands.PendingSelector == 8,
                    "Delayed-face rebind fixture did not create a pending face");
                owner = session.MotionOwner;
                session.Tick(.05f);
                first = owner.Frame;
                await session.SelectGirlAsync(girl);
                Require(ReferenceEquals(owner, session.MotionOwner) && owner.Frame == first,
                    "External rebind replaced the still-playing delayed-command owner");
                session.Tick(.1f);
                Require(ReferenceEquals(owner, session.MotionOwner), "External delay fired early after rebind");
                session.Tick(.06f);
                Require(!ReferenceEquals(owner, session.MotionOwner) && session.MotionOwner.HasPrevious,
                    "External delay restarted at rebind instead of preserving its deadline");
                Require(session.ActivePresentation.CurrentFaceSelector == 8,
                    "External delayed rebind discarded the explicit face before motion start");
            }
            pauseTick = false;
            Debug.Log("LOVEPLUS_EXTERNAL_MOTION_HISTORY_OK: girls=3, dual clocks, delayed rebind");
        }

        private static async Task VerifyGazePresentation()
        {
            pauseTick = true;
            for (var girl = 0; girl < 3; girl++)
            {
                session.Deactivate();
                await session.ActivateAsync(girl);
                session.PlayMotion(1, false, new uint[] { 0, 1 });
                session.Tick(0);
                var visual = session.ActiveVisual;
                var gaze = visual.GetComponent<LovePlusNativeGazeController>();
                gaze.enabled = false;
                visual.GetComponent<LovePlusNativeGazeEyePass>().enabled = false;
                var bones = visual.GetComponent<LovePlusModelIdentity>().BoneTransforms();
                var head = bones[0x21];
                var eye = bones[0x99];
                // Native gaze writes affine output, leaving animated TRS
                // untouched. Inspect the palette's parent-relative rotation.
                var matrices = visual.GetComponent<LovePlusNativeBoneMatrices>();
                Quaternion OutputRotation(Transform bone) =>
                    (matrices.World(bone.parent).inverse * matrices.World(bone)).rotation;
                var headBefore = OutputRotation(head);
                var eyeBefore = OutputRotation(eye);
                var positions = bones.ToDictionary(pair => pair.Key, pair => pair.Value.localPosition);
                gaze.TestTargetWorld = head.position + visual.transform.TransformVector(new Vector3(-.6f, .3f, 2f));
                session.SetFaceTowardCamera(true, 100);
                session.SetEyesTowardCamera(true, 100);
                gaze.SampleHead(.05f);
                Require(!gaze.State.HeadEnabled && gaze.State.OverrideEyeMode == -1, "Gaze delay fired early");
                for (var frame = 0; frame < 60; frame++)
                {
                    gaze.RestoreAnimation();
                    session.Tick(0);
                    gaze.SampleHead(1f / 30f);
                    gaze.SampleEyes(1f / 30f);
                }
                Require(gaze.State.HeadEnabled && gaze.State.OverrideEyeMode == 18, "Gaze commands never became active");
                Require(Quaternion.Angle(headBefore, OutputRotation(head)) > .1f, "Head command did not move actual BONE 0x21 output");
                Require(Quaternion.Angle(eyeBefore, OutputRotation(eye)) > .1f, "Eye command did not move actual BONE 0x99 output");
                // Native eye-pair switching now samples the real eyelid MOT,
                // which can legitimately translate facial bones. Gaze itself
                // must not translate the neck/head (matrix preservation is
                // also checked against ARM for both eye bones in the solver suite).
                Require(new[] { 0x20, 0x21 }.All(id =>
                    Vector3.Distance(bones[id].localPosition, positions[id]) < .00001f),
                    "Gaze unexpectedly moved neck/head translations");
                Require(gaze.State.Blink.ActiveFace == session.ActivePresentation.CurrentFaceSelector &&
                    !gaze.State.Blink.Pending, "Eye-pair change never completed its native closed-eye handoff");
                var direction = gaze.State.Solver.HeadDirection;
                var state = gaze.State;
                await session.SelectGirlAsync(girl);
                var rebound = session.ActiveVisual.GetComponent<LovePlusNativeGazeController>();
                Require(ReferenceEquals(state, rebound.State) && rebound.State.Solver.HeadDirection == direction,
                    "Same-girl model replacement lost gaze history");
                session.ApplyFace(8, false);
                session.SetEyesTowardCamera(false, 0);
                Require(rebound.State.EyeMode == LovePlusNativeGazeSolver.FacePair(8),
                    "Disabling eye camera tracking did not restore the face's native direction pair");
                session.SetEyeDirection(17);
                Require(rebound.State.EyeMode == (17, 0), "Explicit native eye direction was ignored");
                session.SetEyeDirection(-1);
                Require(rebound.State.EyeMode == LovePlusNativeGazeSolver.FacePair(8), "Eye override release lost face direction");
            }
            session.Deactivate();
            Debug.Log("LOVEPLUS_EXTERNAL_GAZE_OK: girls=3, delays, bones, rebind, overrides");
        }

        private static void VerifyNativeSkirtPose()
        {
            pauseTick = true;
            session.PlayMotion(1, false, new uint[] { 0, 1 });
            session.Tick(0);
            var regions = Newtonsoft.Json.Linq.JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>(
                "LovePlusDemo/NativeMotionRegions").text);
            var skirt = Newtonsoft.Json.Linq.JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>(
                "LovePlusDemo/NativeSkirt").text);
            var lowerResource = (uint)regions["regions"][1][1]["resource"];
            var auxiliary = (uint)skirt["resources"].Single(row => (uint)row["resource"] == lowerResource)["auxiliary"];
            var key = (string)skirt["auxiliaries"].Single(row => (uint)row["resource"] == auxiliary)["animation"];
            var identity = session.ActiveVisual.GetComponent<LovePlusModelIdentity>();
            var slots = identity.BoneIds.OrderBy(pair => int.Parse(pair.Key.Substring(5))).Select(pair => pair.Value).ToArray();
            var expected = new System.Collections.Generic.Dictionary<Transform, Vector3>();
            var expectedRotations = new System.Collections.Generic.Dictionary<Transform, Quaternion>();
            var entry = new LovePlusAnimationPackEntry { format = "MOT", id = key };
            var live = session.ActiveVisual.GetComponentsInChildren<Transform>(true)
                .ToDictionary(bone => bone, bone => (bone.localPosition, bone.localRotation, bone.localScale));
            var model = (LovePlusLoadedPerformanceModel)typeof(LovePlusExternalModelCommandSession)
                .GetField("loaded", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(session);
            model.RestoreReferencePose();
            using (var reference = LovePlusAnimationRuntimePlayer.Create(entry,
                File.ReadAllBytes(Path.Combine("extracted/partition0/romfs/Image", key.Substring(4)))))
            {
                reference.Bind(session.ActiveVisual, slots);
                reference.SamplePose(0, (bone, position, rotation, scale) =>
                {
                    expected[bone] = position;
                    expectedRotations[bone] = rotation;
                });
                reference.Restore();
            }
            foreach (var pose in live)
            {
                pose.Key.localPosition = pose.Value.localPosition;
                pose.Key.localRotation = pose.Value.localRotation;
                pose.Key.localScale = pose.Value.localScale;
            }
            session.SetMotionRegionControl(ScenarioMotionRegion.Lower, new uint[] { 0, 0, 1 });
            session.Tick(0);
            Require(expected.Count > 0 && expected.All(pair =>
                Vector3.Distance(pair.Key.localPosition, pair.Value) < .00001f),
                "Native lower-body auxiliary must apply the original skirt MOT positions");
            Require(expectedRotations.All(pair => Quaternion.Angle(pair.Key.localRotation, pair.Value) < .05f),
                "Native lower-body auxiliary must apply the original skirt MOT rotations: " + string.Join("; ",
                expectedRotations.Where(pair => Quaternion.Angle(pair.Key.localRotation, pair.Value) >= .05f)
                    .Select(pair => $"{pair.Key.name}: actual={pair.Key.localRotation}, expected={pair.Value}")));
            var physics = session.ActiveVisual.GetComponent<LovePlusNativePhysicsController>();
            var beforePhysics = expected.Keys.ToDictionary(bone => bone, bone => bone.localRotation);
            physics.Sample(1f / 30f);
            Require(beforePhysics.All(pair => Quaternion.Angle(pair.Key.localRotation, pair.Value) < .05f),
                "Native animation-driven skirt must not be overwritten by skirt physics");
            Require(physics.IsPartAnimationDriven(2), "Skirt simulation ownership was not transferred");
            session.SetMotionRegionControl(ScenarioMotionRegion.Lower, new uint[] { 0, 0, 0 });
            session.Tick(0);
            Require(!physics.IsPartAnimationDriven(2), "Clearing static skirt did not resume body skirt physics");
            physics.Sample(1f / 30f);
            Require(expected.Keys.All(bone => float.IsFinite(bone.localRotation.x)),
                "Resumed skirt solver was not reinitialized to the current pose");
            pauseTick = false;
        }

        private static async Task Until(Func<bool> predicate)
        {
            while (!predicate())
            {
                Require(EditorApplication.timeSinceStartup < deadline,
                    "External motion timed out: " + session.Status);
                await Task.Yield();
            }
        }

        private static void VerifyBoneIdentity()
        {
            byte[] Identity(string nodes)
            {
                var json = Encoding.UTF8.GetBytes("{\"nodes\":" + nodes + "}");
                using (var stream = new MemoryStream())
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(0x46546c67u);
                    writer.Write(2u);
                    writer.Write((uint)(20 + json.Length));
                    writer.Write(json.Length);
                    writer.Write(0x4e4f534au);
                    writer.Write(json);
                    return stream.ToArray();
                }
            }
            var root = new GameObject("Permuted global BONE identity regression");
            try
            {
                var host = root.AddComponent<LovePlusModelIdentity>();
                host.Initialize(Identity("[{\"name\":\"bone_0\",\"extras\":{\"globalBoneId\":9}}," +
                    "{\"name\":\"bone_1\",\"extras\":{\"globalBoneId\":7}}]"));
                var first = new GameObject("bone_0");
                first.transform.SetParent(root.transform);
                var second = new GameObject("bone_1");
                second.transform.SetParent(root.transform);
                var component = new GameObject("Rigid accessory with its own local slots");
                component.transform.SetParent(root.transform);
                var source = component.AddComponent<LovePlusModelIdentity>();
                source.Initialize(Identity("[{\"name\":\"bone_0\",\"extras\":{\"globalBoneId\":7}}]"));
                var local = new GameObject("bone_0");
                local.transform.SetParent(component.transform);
                var hostBones = host.BoneTransforms();
                Require(hostBones.Count == 2 &&
                        LovePlusModelIdentity.ResolveBone(local.transform, source.BoneIds, hostBones) ==
                        second.transform,
                    "Merged binding used local bone_N names or included a nested accessory skeleton");
                var unused = new GameObject("Unused original palette joint");
                unused.transform.SetParent(component.transform);
                var renderer = component.AddComponent<SkinnedMeshRenderer>();
                var mesh = new Mesh();
                try
                {
                    mesh.vertices = new[] { Vector3.zero };
                    mesh.boneWeights = new[] { new BoneWeight { boneIndex0 = 0, weight0 = 1f } };
                    renderer.sharedMesh = mesh;
                    renderer.bones = new[] { local.transform, unused.transform };
                    var bound = LovePlusModelIdentity.ResolveSkinBones(renderer, source.BoneIds, hostBones);
                    Require(bound[0] == second.transform && bound[1] == unused.transform,
                        "Unused palette entry must not reject an otherwise valid native skin");
                    mesh.boneWeights = new[] { new BoneWeight { boneIndex0 = 1, weight0 = 1f } };
                    var rejected = false;
                    try { LovePlusModelIdentity.ResolveSkinBones(renderer, source.BoneIds, hostBones); }
                    catch (InvalidDataException) { rejected = true; }
                    Require(rejected, "A weighted missing BONE ID must never receive a guessed replacement");
                }
                finally { UnityEngine.Object.Destroy(mesh); }
            }
            finally { UnityEngine.Object.Destroy(root); }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
