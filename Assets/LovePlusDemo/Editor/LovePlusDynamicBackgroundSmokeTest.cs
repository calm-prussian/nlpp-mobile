using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDynamicBackgroundSmokeTest
    {
        [MenuItem("LovePlus/Verify Dynamic Background Presentation")]
        public static async void RunFromMenu()
        {
            await RunAll();
            EditorUtility.DisplayDialog(
                "LovePlus", "Dynamic background presentation passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunFromCommandLineAsync();
        }

        private static async void RunFromCommandLineAsync()
        {
            try
            {
                await RunAll();
                Debug.Log("LOVEPLUS_DYNAMIC_BACKGROUND_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static async Task RunAll()
        {
            VerifyResolver();
            VerifyFootstepSelectors();
            VerifyAllWaitSuspends();
            VerifyManmUvPixels();

            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contentRoot = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT"))
                ? Path.Combine(repository, "build", "LovePlusContentFull", "v1")
                : LovePlusExternalContentRoot.DefaultPath;
            var scan = LovePlusExternalContentScanner.ScanFast(contentRoot);
            var package = scan.FindPackage(
                LovePlusDynamicBackgroundResolver.ContentPackageId);
            Require(
                package != null &&
                package.Status == LovePlusContentPackageStatus.Available &&
                package.Files.Count == 27,
                "standalone dynamic background package: root=" + contentRoot + ", scan=" + scan.Status +
                ", error=" + scan.CatalogError + ", package=" + package?.Status + ", files=" + package?.Files.Count);

            var cameraObject = new GameObject("Dynamic background smoke camera");
            var characterObject = new GameObject("Dynamic background smoke character root");
            var coordinateObject = new GameObject("Dynamic background smoke coordinates");
            var controllerObject = new GameObject("Dynamic background smoke controller");
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.farClipPlane = 20f;
                camera.aspect = 1216f / 2688f;
                coordinateObject.transform.SetParent(characterObject.transform, false);
                coordinateObject.transform.localPosition = new Vector3(0f, -1.26f, 0f);
                coordinateObject.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                coordinateObject.transform.localScale = Vector3.one * 1.55f;
                var cameraAsset = LovePlus.Content.LovePlusResources.Load<TextAsset>(
                    "LovePlusDemo/Runtime/unity_camera_presets_v1");
                Require(cameraAsset != null, "camera preset resource");
                var cameraController = controllerObject.AddComponent<
                    LovePlusCameraPresentationController>();
                cameraController.Initialize(
                    camera,
                    coordinateObject.transform,
                    LovePlusCameraPresetDocument.FromJson(cameraAsset.text),
                    0);
                var controller = controllerObject.AddComponent<
                    LovePlusDynamicBackgroundPresentationController>();
                controller.Initialize(
                    camera,
                    coordinateObject.transform,
                    scan,
                    new UninterruptedDeferAgent());
                var preparation = controller.PrepareResourcesAsync();
                Require(ReferenceEquals(preparation, controller.PrepareResourcesAsync()),
                    "background resource preparation is shared across callers");
                await preparation;
                Require(controller.CurrentScene == null && !controller.IsLoading && controller.LoadedPartCount == 0,
                    "preparing catalogs must not switch or instantiate a background");
                cameraController.SelectorChanged += selector => controller.SetRoomAuxiliaryCamera(unchecked((short)selector));
                cameraController.ConfigureNativeXReflection(() => controller.ReflectNativeCameraX);
                Require(
                    controller.Present(11078u, 0x11u),
                    "BG 11078 accepted by dynamic renderer");
                var firstLoad = controller.ActiveLoad;
                Require(controller.Present(11078u, 0x11u) && ReferenceEquals(firstLoad, controller.ActiveLoad),
                    "same-package request during loading retains the pending owner");
                var sink = controllerObject.AddComponent<UnityScenarioPresentationSink>();
                var backgroundOwner = controllerObject.AddComponent<LovePlusBackgroundPresentationController>();
                backgroundOwner.Initialize(camera, LovePlusBackgroundDocument.FromJson(File.ReadAllText(
                    "Assets/LovePlusContent/LovePlusDemo/Runtime/unity_backgrounds_v1.json")), controller);
                var registry = LovePlusNativeCommands.CreateDefault(sink, background: backgroundOwner);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
                Task enoshimaLoad = null;
                foreach (var scene in LovePlusNativeNonHeadData.Database.background_scenes)
                {
                    LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 55, (uint)scene.selector);
                    Require(controller.CurrentScene?.BackgroundId == scene.background_id,
                        "original script selector reaches its moving background through wind and lighting");
                    await controller.ActiveLoad;
                    var expectedAnimations = LovePlusNativeNonHeadData.Database.animations.Count(animation =>
                        animation.owner != null && scene.models.Contains(animation.owner.model));
                    Require(controller.IsReady && controller.MaterialAnimationCount == expectedAnimations &&
                        controller.LoadedPartCount == scene.models.Count(model => !string.IsNullOrEmpty(model)),
                        "full background command publishes the original MANM owners");
                    if (scene.selector == 477) enoshimaLoad = controller.ActiveLoad;
                    if (scene.selector == 482)
                        Require(enoshimaLoad != null && ReferenceEquals(enoshimaLoad, controller.ActiveLoad),
                            "Enoshima alias preserves the loaded owner");
                }
                Debug.Log("LOVEPLUS_DYNAMIC_BACKGROUND_SCRIPT_SCENES_OK: original selectors, wind/lighting, " +
                    LovePlusNativeNonHeadData.Database.background_scenes.Length + " scenes, optional MANM/fixed background");
                LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 55, 467);
                Require(LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 1171, 8700).ReturnValue == 1 &&
                    Math.Abs(controller.NativeTargetSpeed - .145f) < .000001f, "native speed VM reaches the loading owner");
                LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 1171);
                Require(Math.Abs(controller.NativeTargetSpeed - .145f) < .000001f, "absent speed input is a no-op");
                LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 1171, 8700, 600);
                Require(Math.Abs(controller.NativeTargetSpeed - .01f) < .000001f, "native speed VM argument order");
                LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 1171, uint.MaxValue);
                Require(controller.NativeTargetSpeed == LovePlusNativeNonHeadData.Database.background_clock.default_speed,
                    "signed speed reset uses the original initialized default");
                cameraController.SetCamera(7);
                characterObject.SetActive(false);
                var ticket = controller.CreateWaitTicket();
                Require(
                    ticket != null &&
                    ticket.Kind == ScenarioTicketKind.AllPresentation &&
                    !controller.IsComplete(ticket),
                    "cmdAllWait ticket while GLBs are loading");
                await controller.ActiveLoad;
                var presentationRoot = GameObject.Find(
                    "Recovered LovePlus Dynamic Background");
                var completedBeforeGeometryCheck = controller.IsComplete(ticket);
                var visibleRenderersBeforeGeometryCheck = controller.CameraVisibleRendererCount;
                var framedCentersBeforeGeometryCheck = controller.CameraFramedRendererCenterCount;
                Require(
                    controller.IsReady &&
                    controller.LoadedPartCount == 4 &&
                    controller.LoadedRendererCount > 0 &&
                    visibleRenderersBeforeGeometryCheck > 0 &&
                    presentationRoot != null &&
                    presentationRoot.transform.lossyScale.x > 0f &&
                    camera.transform.position.x > 0f &&
                    completedBeforeGeometryCheck &&
                    camera.farClipPlane >= 120f,
                    "the four-part moving street uses the actor's native camera basis before wait completion: " +
                    $"ready={controller.IsReady}, parts={controller.LoadedPartCount}, renderers={controller.LoadedRendererCount}, " +
                    $"visible={visibleRenderersBeforeGeometryCheck}, centers={framedCentersBeforeGeometryCheck}, " +
                    $"root={presentationRoot != null}, scale={(presentationRoot != null ? presentationRoot.transform.lossyScale.ToString() : "none")}, " +
                    $"camera={camera.transform.position}, complete={completedBeforeGeometryCheck}, far={camera.farClipPlane}");
                // The original29 large street meshes all have AABB centers
                // outside this narrow portrait view. Source CCW triangles still
                // cover it (see center-proxy-audit.json); require real same-frame
                // background pixels instead of treating a mesh center as visibility.
                VerifyStreetPixelContribution(camera, controller, repository,
                    framedCentersBeforeGeometryCheck);
                Require(
                    presentationRoot.GetComponentsInChildren<Renderer>(true)
                        .Any(renderer =>
                        {
                            var mesh = renderer is SkinnedMeshRenderer skinned
                                ? skinned.sharedMesh
                                : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                            return mesh != null && mesh.uv2.Length == mesh.vertexCount &&
                                renderer.sharedMaterials.Any(material =>
                                    material != null &&
                                    material.GetTag("LovePlusComplexModel", false, "") ==
                                        "Package_00212/bg_move00_b" &&
                                    material.GetTag("LovePlusComplexSlot", false, "") == "5" &&
                                    material.GetInt("_NativeUvSetCount") == 2);
                        }),
                    "original SMES UV1 reaches the dual-texture street material");
                var movementBefore = controller.MovingDistance;
                var movingPart = GameObject.Find("Dynamic Background - a");
                Require(movingPart != null, "moving road section a");
                var projectedXBefore = camera.WorldToViewportPoint(
                    movingPart.transform.position).x;
                controller.SetMovementSpeed(8700);
                controller.SetMovementEnabled(false);
                controller.Advance(1f);
                Require(
                    Math.Abs(controller.MovingDistance - movementBefore) < 0.001f,
                    "bgMoveStop freezes the three road segments in place");
                controller.SetMovementEnabled(true);
                controller.Advance(1f);
                Require(
                    controller.MovingDistance > movementBefore &&
                    camera.WorldToViewportPoint(movingPart.transform.position).x >
                        projectedXBefore,
                    "road moves screen-right so the implied walker travels right-to-left");
                controller.Clear();
                Require(
                    !controller.IsReady &&
                    controller.LoadedPartCount == 0 &&
                    Math.Abs(camera.farClipPlane - 20f) < 0.001f,
                    "dynamic scene cleanup and camera restoration");
                Require(controller.Present(11082u, 0x11u), "native background 304 accepted");
                Require(Math.Abs(controller.NativeCurrentSpeed - .145f) < .000001f,
                    "clearing geometry does not reset native target history");
                await controller.ActiveLoad;
                Require(controller.IsReady && controller.MaterialAnimationCount == 3,
                    "three original 304 MANM owners bound to the actual background models");
                var models = LovePlusNativeNonHeadData.Database.animations.Where(row => row.owner?.scene_type == 304).ToArray();
                var materials = UnityEngine.Object.FindObjectsOfType<Renderer>(true)
                    .SelectMany(renderer => renderer.sharedMaterials).Where(material => material != null).Distinct().ToArray();
                var references = models.Select(row => new LovePlusNativeManmPlayer(row.clip,
                    row.bindings.ToDictionary(binding => binding.symbol, binding => binding.colors.Select(color =>
                        new Vector4(color[0], color[1], color[2], color[3]) / 255f).ToArray()))).ToArray();
                foreach (var player in references) player.StepFrames(0);
                controller.SetMovementEnabled(false);
                foreach (var delta in new[] { .02f, .016f, .2f, 20f, 0f, .1f })
                {
                    controller.Advance(delta);
                    for (var i = 0; i < models.Length; i++)
                    {
                        references[i].StepFrames((int)(delta * 1000f) * LovePlusNativeNonHeadData.Database.background_clock.frames_per_ms);
                        foreach (var binding in models[i].bindings)
                        {
                            var material = materials.Single(value => value.GetTag("LovePlusComplexModel", false, "") == binding.model &&
                                value.GetTag("LovePlusComplexSlot", false, "") == binding.slot.ToString());
                            var target = references[i].Targets[binding.symbol];
                            Require(material.GetVectorArray("_NativeManmUvRows").SequenceEqual(target.UvRows),
                                "actual MANM UV matrix publication " + binding.model + "/" + binding.slot);
                            Require(material.GetVector("_NativeManmUvEnabled").x == (target.UvWritten[0] ? 1 : 0),
                                "actual MANM sampler enable");
                        }
                    }
                }
                Require(controller.MovingDistance == 0, "stopped 304 retained its original offset");
                var retainedFrames = controller.MaterialAnimationFrames;
                var retainedLoad = controller.ActiveLoad;
                var retainedRenderers = controller.LoadedRendererCount;
                controller.SetMovementSpeed(8700);
                Require(controller.Present(11082u, 0x11u), "repeated native background accepted");
                Require(controller.IsReady && ReferenceEquals(controller.ActiveLoad, retainedLoad) &&
                    controller.LoadedRendererCount == retainedRenderers &&
                    controller.MaterialAnimationFrames.SequenceEqual(retainedFrames),
                    "same native package retains loaded geometry and MANM clocks");
                Require(controller.MovementEnabled && controller.NativeTargetSpeed ==
                    LovePlusNativeNonHeadData.Database.background_clock.default_speed,
                    "scene selection enables movement then resets its target speed");
                Require(Math.Abs(controller.NativeCurrentSpeed - .145f) < .000001f,
                    "scene selection retains the previous target as current speed");
                controller.SetVisible(false);
                controller.Advance(.02f);
                Require(!controller.PresentationVisible && controller.MaterialAnimationCount == 3,
                    "hiding the background retained its material owners");
                controller.Clear();
                Require(controller.MaterialAnimationCount == 0 && controller.LoadedPartCount == 0,
                    "background MANM released with its models");
                controller.SetMovementSpeed(600);
                Require(controller.Present(11082u, 0x11u), "304 cancellation fixture");
                Require(controller.NativeCurrentSpeed == LovePlusNativeNonHeadData.Database.background_clock.default_speed,
                    "speed command with no moving scene does not alter the retained owner");
                var cancelled = controller.ActiveLoad;
                controller.Clear();
                await cancelled;
                Require(controller.MaterialAnimationCount == 0 && controller.LoadedPartCount == 0 && !controller.IsLoading,
                    "cancelled background load did not publish material owners");
                controller.SetVisible(true);
                Require(controller.Present(11085u, 0x11u), "sunny date walk307 accepted");
                var sunnyTicket = controller.CreateWaitTicket();
                await controller.ActiveLoad;
                Require(controller.IsReady && controller.LoadedPartCount == 3 && controller.MaterialAnimationCount == 0 &&
                    controller.CurrentScene.Native.models.Length == 4 && controller.CurrentScene.Native.models[0] == null &&
                    controller.IsComplete(sunnyTicket), "three-part walk completes without inventing a fixed sky model");
                var sunnyRoot = GameObject.Find("Recovered LovePlus Dynamic Background").transform;
                Require(sunnyRoot.Find("Dynamic Background - bg") == null, "scene307 loaded an invented fixed background");
                var expectedMotion = new LovePlusNativeBackgroundMotionState(controller.CurrentScene.Native,
                    LovePlusNativeNonHeadData.Database.background_clock);
                expectedMotion.RestartScene();
                // Use an exactly representable delta: Mono may retain wider
                // precision for .02f * 1000f and truncate it to19 milliseconds.
                expectedMotion.Advance(31);
                controller.Advance(.03125f);
                for (var slot = 0; slot < 3; slot++)
                {
                    var part = sunnyRoot.Find("Dynamic Background - " + (char)('a' + slot));
                    Require(part != null && Math.Abs(part.localPosition.z - expectedMotion.Positions[slot] * .01f) < .0001f,
                        "absent fixed slot changed original moving model slot " + slot +
                        ": actual=" + (part == null ? "missing" : part.localPosition.z.ToString("R")) +
                        ", expected=" + (expectedMotion.Positions[slot] * .01f).ToString("R") +
                        ", speed=" + controller.NativeCurrentSpeed.ToString("R"));
                }
                Require(controller.CameraVisibleRendererCount > 0 && controller.MovingDistance > 0,
                    "sunny date walk geometry is visible and moving under the recovered camera");
                CaptureSunnyWalk(camera, repository);
                controller.Clear();
                Require(!controller.IsReady && controller.LoadedPartCount == 0, "three-part scene cleanup");
                Require(controller.Present(11078u, 0x11u), "four-part scene still accepted after sparse scene");
                await controller.ActiveLoad;
                Require(controller.IsReady && controller.LoadedPartCount == 4,
                    "four-part loading contract survives the sparse scene transition");
                controller.Clear();
                var previousDateWalkAxis = cameraController.CharacterAxis;
                var previousDateWalkSelector = cameraController.CurrentSelector;
                var previousDateWalkAspect = camera.aspect;
                var previousDateWalkViewport = camera.rect;
                var previousDateWalkTarget = camera.targetTexture;
                var previousDateWalkActiveTarget = RenderTexture.active;
                var previousDateWalkNear = camera.nearClipPlane;
                var previousDateWalkFar = camera.farClipPlane;
                try
                {
                    cameraController.CharacterAxis = 0;
                    cameraController.SetCamera(7);
                    LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 55, 479);
                    await controller.ActiveLoad;
                    Require(controller.IsReady && controller.CurrentScene.BackgroundId == 11090u &&
                        controller.LoadedPartCount == 4 && controller.CameraVisibleRendererCount > 0 &&
                        controller.MaterialAnimationCount == 0, "Original ordinary-Date walk312 failed: " + controller.LastError);
                    CaptureSunnyWalk(camera, repository, "date-walk-11090.png");

                    // Regression for a151:20 (Nene Kinugawa river rafting, bg_move16, cam 446):
                    // Travel selectors 422..451 must resolve portrait orientation row 0 (code.bin 0x001643cc),
                    // not unauthored yaw=0 stubs in rows 1/2.
                    cameraController.CharacterAxis = 1;
                    cameraController.SetCamera(436);
                    Require(cameraController.CurrentAsset == "cam_kby_travel_05_0.cdb",
                        "Rinko travel selector 436 did not resolve portrait row 0: " + cameraController.CurrentAsset);
                    cameraController.CharacterAxis = 2;
                    cameraController.SetCamera(448);
                    Require(cameraController.CurrentAsset == "cam_ang_travel_07_0.cdb",
                        "Nene travel selector 448 did not resolve portrait row 0: " + cameraController.CurrentAsset);
                    cameraController.SetCamera(446);
                    Require(cameraController.CurrentAsset == "cam_ang_travel_05_0.cdb",
                        "Nene travel selector 446 did not resolve portrait row 0: " + cameraController.CurrentAsset);
                    LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 55, 8000);
                    await controller.ActiveLoad;
                    Require(controller.IsReady && controller.CurrentScene.BackgroundId == 25000u &&
                        controller.LoadedPartCount == 4 && controller.CameraVisibleRendererCount > 0,
                        "Nene Kinugawa rafting bg_move16 (25000) failed: " + controller.LastError);
                    CaptureSunnyWalk(camera, repository, "travel-rafting-25000-nene.png");
                }
                finally
                {
                    controller.Clear();
                    cameraController.CharacterAxis = previousDateWalkAxis;
                    camera.targetTexture = previousDateWalkTarget;
                    camera.rect = previousDateWalkViewport;
                    camera.aspect = previousDateWalkAspect;
                    cameraController.SetCamera(previousDateWalkSelector);
                    cameraController.RefreshViewport();
                    camera.nearClipPlane = previousDateWalkNear;
                    camera.farClipPlane = previousDateWalkFar;
                    RenderTexture.active = previousDateWalkActiveTarget;
                }
                cameraController.SetCamera(0);
                var rooms = new System.Collections.Generic.HashSet<uint>();
                for (var girl = 0; girl < 3; girl++)
                for (var variant = 0; variant < 3; variant++)
                {
                    cameraController.CharacterAxis = girl; cameraController.SetCamera(0);
                    backgroundOwner.ConfigureStateBytes(variant, variant, variant);
                    LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 55, (uint)(483 + girl));
                    await controller.ActiveLoad;
                    Require(controller.IsReady && controller.LoadedPartCount == 1 && controller.CameraVisibleRendererCount > 0,
                        "Original girl's room did not load visible geometry: " + girl + "/" + variant + ": " + controller.LastError);
                    var room = GameObject.Find("Recovered LovePlus Dynamic Background").transform;
                    var part = room.GetChild(0);
                    Require(LovePlusRoomCameraPlacementData.TryGet(controller.CurrentScene.Native.scene_type,
                        controller.RoomAuxiliaryOwner.Mode, out var nativePosition, out var nativeYaw),
                        "Room lacks its actual camera-mode placement.");
                    Require(Vector3.Distance(part.localPosition, new Vector3(-nativePosition[0], nativePosition[1], nativePosition[2]) * .01f) < .00001f &&
                        Quaternion.Angle(part.localRotation, Quaternion.Euler(0, -nativeYaw * Mathf.Rad2Deg, 0)) < .001f,
                        "Room did not receive original final camera-mode translation/yaw.");
                    var position = part.localPosition;
                    controller.Advance(20f);
                    controller.ResetPhotographyPositions();
                    Require(part.localPosition == position && controller.MovingDistance == 0,
                        "Stationary room was moved or photography reset changed its original offset.");
                    rooms.Add(controller.CurrentScene.BackgroundId);
                    CaptureSunnyWalk(camera, repository, "room-" + girl + "-" + variant + ".png");
                    controller.Clear();
                    Require(!controller.IsReady && controller.LoadedPartCount == 0, "Room geometry survived disposal.");
                }
                Require(rooms.Count == 9, "Girl/personality backgrounds did not visit all nine original room models.");
                Require(controller.Present(11078u, 0x11u), "first scene for staged replacement");
                await controller.ActiveLoad;
                var previousScene = GameObject.Find("Recovered LovePlus Dynamic Background");
                Require(previousScene != null && controller.IsReady, "first scene is visible");
                Require(controller.Present(11082u, 0x11u, retainPublishedScene: true) &&
                    controller.IsLoading && controller.HasPublishedScene && previousScene.activeInHierarchy,
                    "new 3D scene keeps the published scene visible while loading");
                await controller.ActiveLoad;
                Require(controller.IsReady && controller.CurrentScene.BackgroundId == 11082u &&
                    (previousScene == null || !previousScene.activeInHierarchy),
                    "ready 3D scene replaces the previous root atomically");
                controller.Clear();
                Require(!controller.HasPublishedScene, "clearing the scene removes its fallback");
                Debug.Log("LOVEPLUS_ROOM_BACKGROUNDS_OK: nine original models, native55 personality selection, fixed offset, render/wait/disposal.");
                Debug.Log("LOVEPLUS_DYNAMIC_BACKGROUND_WALK307_OK: three moving native slots, no fixed model, load/wait/move/clear/four-part reload");
                Debug.Log("LOVEPLUS_DYNAMIC_BACKGROUND_MANM_OK: 3 owners / 9 material targets / stop, large steps, wrap, hide, release, cancel");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(controllerObject);
                UnityEngine.Object.DestroyImmediate(characterObject);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        private static void VerifyResolver()
        {
            var expected = new[]
            {
                ("Package_00212", "bg_move00"),
                ("Package_00213", "bg_move01"),
                ("Package_00214", "bg_move02"),
                ("Package_00215", "bg_move03"),
                ("Package_00216", "bg_move04"),
                ("Package_00217", "bg_move07"),
                ("Package_00220", "bg_move10"),
                ("Package_00220", "bg_move10"),
            };
            var backgroundIds = new[] { 11078u, 11079u, 11080u, 11081u, 11082u, 11085u, 11088u, 11093u };
            var variants = new[] { 0, 1, 2, 3, 4, 7, 10, 10 };
            for (var index = 0; index < backgroundIds.Length; index++)
            {
                Require(
                    LovePlusDynamicBackgroundResolver.TryResolve(
                        backgroundIds[index], 0x18u, out var scene) &&
                    scene.VariantIndex == variants[index] &&
                    scene.Package == expected[index].Item1 &&
                    scene.AssetPrefix == expected[index].Item2 &&
                    scene.ContentFileId("a") ==
                        $"dynamic-{expected[index].Item1}-{expected[index].Item2}_a.glb",
                    "BG generated variant " + index);
            }
            Require(
                LovePlusDynamicBackgroundResolver.TryResolve(
                    11083u, 0x11u, out var move05) &&
                move05.VariantIndex == 5 &&
                move05.Package == "Package_00212" &&
                move05.AssetPrefix == "bg_move00",
                "recovered special background 11083 resolves to bg_move00");
            Require(
                !LovePlusDynamicBackgroundResolver.TryResolve(
                    11104u, 0x11u, out _) &&
                !LovePlusDynamicBackgroundResolver.TryResolve(
                    30000u, 0x11u, out _),
                "non-3D special backgrounds remain explicit");
        }

        private static void VerifyManmUvPixels()
        {
            var binding = LovePlusNativeNonHeadData.Database.animations.First(row => row.owner != null).bindings[0];
            var material = new Material(LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit"));
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false, true)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            var target = new RenderTexture(16, 16, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(16, 16, TextureFormat.RGBAFloat, false, true);
            var cameraObject = new GameObject("MANM UV pixel camera");
            var camera = cameraObject.AddComponent<Camera>();
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var previous = RenderTexture.active;
            try
            {
                for (var y = 0; y < 4; y++)
                    for (var x = 0; x < 4; x++) texture.SetPixel(x, y, new Color((x + 1) / 4f, (y + 1) / 4f, .5f, 1));
                texture.Apply();
                LovePlusNativeMaterialState.ConfigureComplexProgram(material, binding.model, binding.slot);
                material.mainTexture = texture;
                material.SetTexture("_NativeTex0", texture);
                material.SetInt("_NativeSamplerCount", 1);
                material.SetVector("_NativeTextureSize0", new Vector4(4, 4, 0, 0));
                material.SetVector("_NativeSampler0", Vector4.zero);
                material.SetColor("_FragmentPrimary", Color.white);
                material.SetFloat("_Cutoff", 0);
                quad.layer = 31;
                quad.GetComponent<Renderer>().sharedMaterial = material;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.orthographic = true;
                camera.orthographicSize = .5f;
                camera.transform.position = new Vector3(0, 0, -2);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 16, 16), 0, 0); pixels.Apply();
                var baseline = pixels.GetPixels();
                Require(baseline.Select(color => color.r).Distinct().Count() >= 4 &&
                    baseline.Select(color => color.g).Distinct().Count() >= 4, "UV pixel control is not informative");
                material.SetVectorArray("_NativeManmUvRows", new[] { new Vector4(1, 0, -.25f, 0),
                    new Vector4(0, 1, -.25f, 0), Vector4.zero, Vector4.zero, Vector4.zero, Vector4.zero });
                material.SetVector("_NativeManmUvEnabled", new Vector4(1, 0, 0, 0));
                camera.Render();
                pixels.ReadPixels(new Rect(0, 0, 16, 16), 0, 0); pixels.Apply();
                var actual = pixels.GetPixels();
                for (var y = 0; y < 16; y++)
                    for (var x = 0; x < 16; x++)
                    {
                        var expected = baseline[((y + 4) % 16) * 16 + (x + 12) % 16];
                        for (var c = 0; c < 4; c++)
                            Require(Math.Abs(actual[y * 16 + x][c] - expected[c]) < .005f,
                                $"Actual character shader MANM UV conversion: x={x}, y={y}, channel={c}");
                    }
                Debug.Log("LOVEPLUS_NATIVE_MANM_UV_PIXELS_OK: production shader, 256 pixels, original UV -> flipped-V GLB");
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                foreach (var value in new UnityEngine.Object[] { material, texture, target, pixels, quad, cameraObject })
                    UnityEngine.Object.DestroyImmediate(value);
            }
        }

        private static void VerifyFootstepSelectors()
        {
            Require(
                UnityScenarioAudioSink.FootstepSelectorForOption(0) == 0x01000357u &&
                UnityScenarioAudioSink.FootstepSelectorForOption(1) == 0x01000355u &&
                UnityScenarioAudioSink.FootstepSelectorForOption(2) == 0x01000356u,
                "sdFootStepsStart selector routing");
        }

        private static void VerifyAllWaitSuspends()
        {
            var expectedTicket = new ScenarioAsyncTicket(
                ScenarioTicketKind.AllPresentation, 1, "dynamicBackground");
            var commands = new NativeCommandRegistry();
            LovePlusFriendModePortableCommands.Register(
                commands,
                null,
                _ => { },
                (_, __) => { },
                _ => { },
                _ => { },
                createAllWaitTicket: () => expectedTicket);
            var zero = new ScenarioExpression
            {
                kind = "constant",
                value = new JValue(0u),
            };
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var status = runtime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[]
                {
                    new ScenarioEntryPoint
                    {
                        index = 0,
                        selector = 0,
                        target = "L_0000",
                    },
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[]
                        {
                            new ScenarioOperation
                            {
                                op = "call_native",
                                function_id = 1,
                                function = "cmdAllWait",
                                argument_count = 0,
                                arguments = Array.Empty<ScenarioArgument>(),
                                source_offsets = new[] { 0 },
                            },
                        },
                        state_out = new ScenarioBlockState
                        {
                            accumulator = zero,
                            condition_flag = zero,
                        },
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = zero,
                        },
                    },
                },
            });
            Require(
                status == ScenarioRuntimeStatus.Suspended &&
                ReferenceEquals(runtime.PendingTicket, expectedTicket),
                "cmdAllWait suspends on the dynamic presentation ticket");
        }

        private static void VerifyStreetPixelContribution(Camera camera,
            LovePlusDynamicBackgroundPresentationController controller, string repository,
            int wholeMeshCentersInViewport)
        {
            const int width = 608, height = 1344;
            var directory = Path.Combine(repository, "build", "lover-dynamic-background");
            Directory.CreateDirectory(directory);
            var target = new RenderTexture(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previousActive = RenderTexture.active;
            var previousTarget = camera.targetTexture;
            var previousVisible = controller.PresentationVisible;
            var previousDistance = controller.MovingDistance;
            try
            {
                Require(previousVisible, "ordinary street is not enabled before its real render check");
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                var actual = pixels.GetPixels32();
                File.WriteAllBytes(Path.Combine(directory, "street-11078-visible.png"), pixels.EncodeToPNG());

                // Hide only this geometry owner. Same camera, scene, lighting,
                // textures and frame: the skybox cannot supply a false pass.
                controller.SetVisible(false);
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                var hidden = pixels.GetPixels32();
                File.WriteAllBytes(Path.Combine(directory, "street-11078-hidden.png"), pixels.EncodeToPNG());
                var changed = 0;
                var upperLeft = 0;
                var upperRight = 0;
                for (var i = 0; i < actual.Length; i++)
                {
                    if (Math.Abs(actual[i].r - hidden[i].r) <= 3 &&
                        Math.Abs(actual[i].g - hidden[i].g) <= 3 &&
                        Math.Abs(actual[i].b - hidden[i].b) <= 3) continue;
                    changed++;
                    if (i / width < height / 2) continue;
                    if (i % width < width / 2) upperLeft++;
                    else upperRight++;
                }
                var distinct = actual.Select(pixel => ((uint)pixel.r << 16) | ((uint)pixel.g << 8) | pixel.b)
                    .Distinct().Take(128).Count();
                var passed = changed >= width * height / 8 &&
                    upperLeft >= width * height / 128 && upperRight >= width * height / 128 && distinct >= 128;
                File.WriteAllText(Path.Combine(directory, "street-11078-pixel-result.json"),
                    Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        passed, width, height, background = controller.CurrentScene.BackgroundId,
                        wholeMeshCentersInViewport, changedPixels = changed,
                        upperLeftChangedPixels = upperLeft, upperRightChangedPixels = upperRight,
                        distinctColorsAtLeast = distinct, sameFrame = true,
                        minimumChangedPixels = width * height / 8,
                        minimumEachUpperSidePixels = width * height / 128
                    }, Newtonsoft.Json.Formatting.Indented));
                Require(passed, $"ordinary street contributes real textured pixels: changed={changed}, " +
                    $"upperLeft={upperLeft}, upperRight={upperRight}, colors={distinct}");
                Require(controller.MovingDistance == previousDistance,
                    "same-frame street render advanced native movement state");
                Debug.Log($"LOVEPLUS_DYNAMIC_BACKGROUND_STREET_PIXELS_OK: changed={changed}, " +
                    $"upperLeft={upperLeft}, upperRight={upperRight}, centers={wholeMeshCentersInViewport}");
            }
            finally
            {
                controller.SetVisible(previousVisible);
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        private static void CaptureSunnyWalk(Camera camera, string repository, string name = "sunny-walk-11085.png")
        {
            var directory = Path.Combine(repository, "build", "lover-dynamic-background");
            Directory.CreateDirectory(directory);
            var target = new RenderTexture(608, 1344, 24);
            var pixels = new Texture2D(608, 1344, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            var previousTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 608, 1344), 0, 0);
                pixels.Apply();
                Require(pixels.GetPixels32().Select(pixel => ((uint)pixel.r << 16) | ((uint)pixel.g << 8) | pixel.b)
                    .Distinct().Take(128).Count() >= 128, "Background capture is blank: " + name);
                File.WriteAllBytes(Path.Combine(directory, name), pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Dynamic background smoke failed: " + label);
            }
        }
    }
}
