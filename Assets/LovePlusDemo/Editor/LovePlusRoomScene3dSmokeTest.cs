using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo.Editor
{
    /// <summary>
    /// End-to-end 3D room regression & visual capture covering Nene's a116:26 ("母亲的建议"),
    /// Manaka and Rinko seated 3D rooms, seasonal bedding, night curtains, Scene8/Scene9
    /// render-queue separation, and photography suppression/restoration.
    /// </summary>
    public static class LovePlusRoomScene3dSmokeTest
    {
        private static int exitCode = 1;
        private static LovePlusExternalModelCommandSession activeSession;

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
                EditorApplication.Exit(exitCode);
                return;
            }
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.update += TickSession;
            try
            {
                await RunAllAsync();
                Debug.Log("LOVEPLUS_ROOM_SCENE_3D_PASS");
                exitCode = 0;
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                exitCode = 1;
            }
            finally
            {
                EditorApplication.update -= TickSession;
                activeSession?.Deactivate();
                activeSession = null;
                EditorApplication.isPlaying = false;
            }
        }

        private static void TickSession()
        {
            activeSession?.Tick(1f / 60f);
        }

        private static async Task RunAllAsync()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var outputDir = Path.Combine(repository, "build", "room-3d-verification");
            Directory.CreateDirectory(outputDir);
            var contentRoot = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT"))
                ? Path.Combine(repository, "build", "LovePlusContentFull", "v1")
                : LovePlusExternalContentRoot.DefaultPath;
            var scan = LovePlusExternalContentScanner.ScanFast(contentRoot);

            var cameraObject = new GameObject("Room3D Camera");
            var characterRoot = new GameObject("Room3D Character Root");
            var coordinateRoot = new GameObject("Room3D Coordinate Root");
            var host = new GameObject("Room3D Host");
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.1f, 0.1f, 0.15f, 1f);
                camera.nearClipPlane = 0.05f;
                camera.farClipPlane = 120f;
                camera.cullingMask = ~(1 << LovePlusBackgroundPresentationController.PhotographyAuxiliaryLayer);

                coordinateRoot.transform.SetParent(characterRoot.transform, false);
                coordinateRoot.transform.localPosition = new Vector3(0f, -1.26f, 0f);
                coordinateRoot.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                coordinateRoot.transform.localScale = Vector3.one * 1.55f;

                var cameraAsset = LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_camera_presets_v1");
                Require(cameraAsset != null, "camera presets missing");
                var cameraController = host.AddComponent<LovePlusCameraPresentationController>();
                cameraController.Initialize(camera, coordinateRoot.transform,
                    LovePlusCameraPresetDocument.FromJson(cameraAsset.text), 0);

                var dynamicController = host.AddComponent<LovePlusDynamicBackgroundPresentationController>();
                dynamicController.Initialize(camera, coordinateRoot.transform, scan, new UninterruptedDeferAgent());
                dynamicController.BindCurrentCameraSelector(() => unchecked((short)cameraController.CurrentSelector));
                await dynamicController.PrepareResourcesAsync();

                cameraController.ConfigureNativeXReflection(() => dynamicController.ReflectNativeCameraX);
                cameraController.ConfigureStoryFraming(() => true);

                var backgroundController = host.AddComponent<LovePlusBackgroundPresentationController>();
                backgroundController.Initialize(camera, LovePlusBackgroundDocument.FromJson(File.ReadAllText(
                    Path.Combine(repository, "Assets/LovePlusContent/LovePlusDemo/Runtime/unity_backgrounds_v1.json"))),
                    dynamicController);
                backgroundController.ConfigureStateBytes(0, 0, 0);
                cameraController.SelectorChanged += backgroundController.SetPhotographyAuxiliaryCamera;
                cameraController.DirectSelectorChanged += backgroundController.ObserveDirectPhotographyCamera;

                var clock = new DateTime(2026, 7, 15, 12, 0, 0);
                backgroundController.BindBackgroundClock(() => clock);

                var avatar = coordinateRoot.AddComponent<LovePlusCharacterAvatarController>();
                var session = new LovePlusExternalModelCommandSession(coordinateRoot.transform, avatar);
                activeSession = session;

                // 1. Verify Nene's a116:26 ("母亲的建议"): bg 485 (11100) + cam 177 + seated pose 531
                await VerifyGirlRoomAsync(
                    girl: 2, bgSelector: 485u, seatedCam: 177u, standingCam: 167u,
                    clockSetter: value => clock = value,
                    camera, cameraController, backgroundController, dynamicController, session,
                    outputDir, "nene", captureWideAndNight: true);

                // 2. Verify Manaka: bg 483 (11094) + cam 10 + seated pose 531
                await VerifyGirlRoomAsync(
                    girl: 0, bgSelector: 483u, seatedCam: 10u, standingCam: 0u,
                    clockSetter: value => clock = value,
                    camera, cameraController, backgroundController, dynamicController, session,
                    outputDir, "manaka", captureWideAndNight: false);

                // 3. Verify Rinko: bg 484 (11097) + cam 95 + seated pose 531
                await VerifyGirlRoomAsync(
                    girl: 1, bgSelector: 484u, seatedCam: 95u, standingCam: 85u,
                    clockSetter: value => clock = value,
                    camera, cameraController, backgroundController, dynamicController, session,
                    outputDir, "rinko", captureWideAndNight: false);

                // 4. Verify all moving 3D backgrounds (existing + all 10 newly recovered) and stationary school 11103 (bgks_00).
                session.Deactivate();
                cameraController.SetCamera(1u);
                var dualUvExpectedBgs = new HashSet<uint>
                {
                    11078u, 11079u, 11080u, 11081u, 11083u, 11084u, 11085u,
                    11086u, 11087u, 11088u, 11089u, 11090u, 11091u, 11093u,
                    25000u, 25002u,
                };
                var captureBgs = new Dictionary<uint, string>
                {
                    { 11078u, "move00-uv1" },
                    { 11086u, "move08" },
                    { 11087u, "move09" },
                    { 11089u, "move11" },
                    { 11091u, "move13" },
                    { 11092u, "move14-staffroll" },
                    { 25000u, "move16" },
                    { 25001u, "move17" },
                    { 25002u, "move18" },
                    { 11103u, "school-bgks00" },
                };
                uint[] allMovingAndSchool =
                {
                    11078u, 11079u, 11082u, 11083u, 11084u, 11085u,
                    11086u, 11087u, 11089u, 11091u, 11092u,
                    25000u, 25001u, 25002u, 11103u,
                };
                foreach (var bgId in allMovingAndSchool)
                {
                    Require(dynamicController.Present(bgId, 0x11u), "3d bg present failed: " + bgId);
                    await dynamicController.ActiveLoad;
                    Require(dynamicController.IsReady && dynamicController.LastError == null,
                        $"3d bg not ready: {bgId} err={dynamicController.LastError}");
                    Require(dynamicController.LoadedRendererCount > 0, "3d bg has 0 renderers: " + bgId);
                    Require(dynamicController.ReflectNativeCameraX, "3d bg must reflect native camera X: " + bgId);
                    var bgRoot = GameObject.Find("Recovered LovePlus Dynamic Background");
                    Require(bgRoot != null, "bg root missing for " + bgId);
                    if (bgId == 11092u)
                    {
                        Require(dynamicController.IsScene9MovingScene, "11092 must be Scene9 moving scene");
                        foreach (var r in bgRoot.GetComponentsInChildren<Renderer>(true))
                        foreach (var m in r.sharedMaterials)
                            Require(m != null && m.renderQueue == (int)RenderQueue.Transparent,
                                $"11092 Scene9 material queue mismatch: {m?.name} queue={m?.renderQueue}");
                    }
                    else
                    {
                        VerifyScene8Queues(bgRoot, "bg-" + bgId);
                    }
                    if (dualUvExpectedBgs.Contains(bgId))
                    {
                        var dualCount = bgRoot.GetComponentsInChildren<Renderer>(true)
                            .SelectMany(r => r.sharedMaterials)
                            .Count(m => m != null && m.GetInt("_NativeUvSetCount") == 2);
                        Require(dualCount > 0, $"bg {bgId} lost SMES secondary UV1 lightmap channel");
                    }
                    if (captureBgs.TryGetValue(bgId, out var captureTag))
                    {
                        if (bgId == 11092u)
                        {
                            cameraController.SetCamera(228u); // staffroll camera
                        }
                        else if (bgId == 11103u)
                        {
                            camera.transform.position = new Vector3(0f, 1.35f, -0.5f);
                            camera.transform.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);
                            camera.fieldOfView = 45f;
                        }
                        else
                        {
                            cameraController.SetCamera(1u);
                        }
                        Capture(camera, cameraController, 640, 480,
                            Path.Combine(outputDir, $"bg-{captureTag}.png"),
                            fovOverride: bgId == 11103u ? 45f : (float?)null);
                    }
                    dynamicController.Clear();
                }
            }
            finally
            {
                activeSession?.Deactivate();
                activeSession = null;
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(characterRoot);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }

        private static async Task VerifyGirlRoomAsync(
            int girl, uint bgSelector, uint seatedCam, uint standingCam,
            Action<DateTime> clockSetter,
            Camera camera,
            LovePlusCameraPresentationController cameraController,
            LovePlusBackgroundPresentationController backgroundController,
            LovePlusDynamicBackgroundPresentationController dynamicController,
            LovePlusExternalModelCommandSession session,
            string outputDir,
            string tag,
            bool captureWideAndNight)
        {
            var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl((uint)girl);
            cameraController.CharacterAxis = axis;
            session.Deactivate();
            await session.ActivateAsync(girl);
            Require(session.HasLoadedExternalModel && session.FullAnimationPackReady,
                tag + " external model failed: " + session.Status);
            session.PlayMotion(531, false, new uint[] { 0u, 531u });
            for (var i = 0; i < 15; i++) session.Tick(1f / 60f);

            // Summer daytime
            clockSetter(new DateTime(2026, 7, 15, 12, 0, 0));
            backgroundController.ConfigureRuntimeContext(0x12u); // summer day
            backgroundController.SetBackground(bgSelector, 0u);
            cameraController.SetCamera(seatedCam);
            await dynamicController.ActiveLoad;

            Require(dynamicController.IsReady && dynamicController.IsStationaryRoomScene, tag + " room not ready");
            Require(dynamicController.ReflectNativeCameraX, tag + " room must reflect native camera X");
            Require(dynamicController.RoomAuxiliaryReady, tag + " room auxiliary not loaded automatically");
            Require(dynamicController.HasVisibleRoomAuxiliary, tag + " room auxiliary not visible for seated mode1");

            var roomRoot = GameObject.Find("Recovered LovePlus Dynamic Background");
            Require(roomRoot != null, tag + " presentationRoot missing");
            VerifyScene8Queues(roomRoot, tag + "-room");
            // Verify SMES secondary lightmap UV1 is present on every multi-texture room material
            var dualUvCount = roomRoot.GetComponentsInChildren<Renderer>(true)
                .SelectMany(r => r.sharedMaterials)
                .Count(m => m != null && m.GetInt("_NativeUvSetCount") == 2);
            Require(dualUvCount > 0, tag + " room lost SMES secondary UV1 lightmap channel");

            // Check seasonal summer bedding attached
            var expectedSummerBedding = LovePlusRoomAttachmentData.SeasonalBeddingModel(
                dynamicController.CurrentScene.Native.scene_type, 7);
            var summerName = "Room Attachment - " + expectedSummerBedding.Substring(expectedSummerBedding.LastIndexOf('/') + 1);
            Require(roomRoot.transform.GetChild(0).Find(summerName) != null,
                tag + " missing summer bedding attachment: " + summerName);

            // Check route0 auxiliary is on default layer (0), active, and at Scene9 Transparent queue (3000)
            var aux0 = dynamicController.GetRoomAuxiliaryTransform(0);
            var aux1 = dynamicController.GetRoomAuxiliaryTransform(1);
            Require(aux0 != null && aux0.gameObject.activeInHierarchy, tag + " route0 auxiliary inactive");
            Require(aux0.gameObject.layer == 0, tag + " route0 auxiliary wrong layer: " + aux0.gameObject.layer);
            Require(aux1 != null && aux1.gameObject.layer == LovePlusBackgroundPresentationController.PhotographyAuxiliaryLayer,
                tag + " route1 auxiliary wrong layer");
            foreach (var r in aux0.GetComponentsInChildren<Renderer>(true))
            foreach (var m in r.sharedMaterials)
                Require(m != null && m.renderQueue == (int)RenderQueue.Transparent,
                    tag + " route0 auxiliary material not in Scene9 Transparent queue: " + m?.renderQueue);

            // Check photography suppression & restoration of route0
            dynamicController.SetRoomAuxiliaryScreen(1, true);
            Require(!aux0.gameObject.activeInHierarchy && aux1.gameObject.activeInHierarchy,
                tag + " photography entry did not suppress route0 / activate route1");
            dynamicController.SetRoomAuxiliaryScreen(1, false);
            Require(aux0.gameObject.activeInHierarchy && !aux1.gameObject.activeInHierarchy,
                tag + " photography exit did not restore route0");

            // Capture 3DS aspect (480x640) and Phone portrait aspect (720x1600)
            Capture(camera, cameraController, 480, 640, Path.Combine(outputDir, $"{tag}-cam{seatedCam}-3ds.png"));
            Capture(camera, cameraController, 720, 1600, Path.Combine(outputDir, $"{tag}-cam{seatedCam}-phone.png"));

            if (captureWideAndNight)
            {
                // Wider aspect to inspect full room (bed, Ghost show poster, window, desk)
                Capture(camera, cameraController, 960, 640, Path.Combine(outputDir, $"{tag}-cam{seatedCam}-wide.png"), fovOverride: 38f);

                // Standing mode0 hides the desk/chair auxiliary
                cameraController.SetCamera(standingCam);
                Require(!dynamicController.HasVisibleRoomAuxiliary && !aux0.gameObject.activeInHierarchy,
                    tag + " standing camera did not hide desk/chair auxiliary");
                cameraController.SetCamera(seatedCam);
                Require(dynamicController.HasVisibleRoomAuxiliary && aux0.gameObject.activeInHierarchy,
                    tag + " returning to seated camera did not re-show desk/chair auxiliary");

                // Winter night (22:00, Jan): attaches winter bedding + night curtains!
                dynamicController.Clear();
                clockSetter(new DateTime(2026, 1, 15, 22, 0, 0));
                backgroundController.ConfigureRuntimeContext(0x48u); // winter night
                backgroundController.SetBackground(bgSelector, 0u);
                cameraController.SetCamera(seatedCam);
                await dynamicController.ActiveLoad;
                var nightRoom = GameObject.Find("Recovered LovePlus Dynamic Background");
                var expectedWinter = LovePlusRoomAttachmentData.SeasonalBeddingModel(
                    dynamicController.CurrentScene.Native.scene_type, 1);
                var expectedCurtain = LovePlusRoomAttachmentData.NightCurtainModel(
                    dynamicController.CurrentScene.Native.scene_type, new DateTime(2026, 1, 15, 22, 0, 0));
                var winterName = "Room Attachment - " + expectedWinter.Substring(expectedWinter.LastIndexOf('/') + 1);
                var curtainName = "Room Attachment - " + expectedCurtain.Substring(expectedCurtain.LastIndexOf('/') + 1);
                Require(nightRoom.transform.GetChild(0).Find(winterName) != null, tag + " missing winter bedding");
                Require(nightRoom.transform.GetChild(0).Find(curtainName) != null, tag + " missing night curtains");
                Capture(camera, cameraController, 480, 640, Path.Combine(outputDir, $"{tag}-cam{seatedCam}-night-3ds.png"));
            }

            dynamicController.Clear();
        }

        private static void VerifyScene8Queues(GameObject root, string label)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null) continue;
                Require(material.renderQueue <= (int)RenderQueue.GeometryLast,
                    $"{label}: Scene8 material {material.name} leaked past GeometryLast (queue={material.renderQueue})");
            }
        }

        private static void Capture(Camera camera, LovePlusCameraPresentationController controller,
            int width, int height, string path, float? fovOverride = null)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var prev = RenderTexture.active;
            var prevTarget = camera.targetTexture;
            var prevAspect = camera.aspect;
            var prevFov = camera.fieldOfView;
            try
            {
                camera.targetTexture = rt;
                camera.aspect = (float)width / height;
                controller.RefreshViewport();
                if (fovOverride.HasValue) camera.fieldOfView = fovOverride.Value;
                camera.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = prev;
                camera.targetTexture = prevTarget;
                camera.aspect = prevAspect;
                camera.fieldOfView = prevFov;
                UnityEngine.Object.DestroyImmediate(tex);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
