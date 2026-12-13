using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusVisualMotionParitySmokeTest
    {
        public static void RunFromCommandLine()
        {
            VerifySharedProcessRandomStream();
            VerifySlot6RainSplash();
            VerifySeatedTablePortraitFraming();
            VerifyCorridorHighDefinitionBackground();
            Debug.Log("LOVEPLUS_VISUAL_MOTION_PARITY_SMOKE_PASS");
        }

        public static void RunCombinedParitySuiteFromCommandLine()
        {
            RunFromCommandLine();
            LovePlus.Scenario.Editor.ProcessRandomStreamSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.FriendModeParitySmokeTest.RunFromCommandLine();
            LovePlusMotionWaitSmokeTest.RunNative50ProducerFromCommandLine();
            Debug.Log("LOVEPLUS_COMBINED_PARITY_SUITE_PASS");
        }

        private static void VerifySharedProcessRandomStream()
        {
            var previous = LovePlusNativePresentationRandom.BoundProcessRandom;
            try
            {
                var sharedStream = new ScenarioRandomStream(0x20261203u);
                var liveState = new ScenarioGameState();
                liveState.BindRandomStream(sharedStream);
                LovePlusNativePresentationRandom.BindProcessRandom(sharedStream);

                var reference = new ScenarioGameState();
                reference.BindRandomStream(new ScenarioRandomStream(0x20261203u));

                // 1. Periodic motion auto-idle (0x1fe384)
                var manager = new LovePlusNativeMotionManagerState();
                manager.Select(471u, autoIdle: true);
                for (var step = 0; step < 12; step++) manager.Tick(60, null, pendingStart: false);
                reference.NextRandom((uint)LovePlusNativeMotionCatalog.NativeDefaults.idle_wait_span);
                Require(liveState.CaptureRandomState().SequenceEqual(reference.CaptureRandomState()),
                    "Periodic motion auto-idle did not share ProcessRandom.");

                // 2. Gaze idle configure (0x1fd838) and periodic switch (0x1fdae0/0x1fdb88)
                var gaze = new LovePlusNativeGazeState();
                gaze.SetFace(0u);
                gaze.ConfigureIdle(true);
                reference.NextRandomUnitFloat();
                Require(liveState.CaptureRandomState().SequenceEqual(reference.CaptureRandomState()),
                    "Gaze ConfigureIdle did not share ProcessRandom.");

                var expectedAway = gaze.IdlePair == LovePlusNativeGazeSolver.FacePair(0u);
                gaze.AdvanceIdle(gaze.IdleRemaining + 100f);
                if (expectedAway) reference.NextRandom(2u);
                reference.NextRandomUnitFloat();
                Require(liveState.CaptureRandomState().SequenceEqual(reference.CaptureRandomState()),
                    "Periodic gaze AdvanceIdle did not share ProcessRandom.");

                // 3. Periodic blink hold (0x223c04: face 26, cycle 1)
                gaze.SetFace(26u);
                // Cycle 0 does not draw hold RNG; cycle 1 draws Next(2000)+3000.
                gaze.Blink.Requested = true;
                gaze.AdvanceBlink(16f); // cycle 0 -> 1
                gaze.AdvanceBlink(500f); // phase 1 -> 2
                gaze.AdvanceBlink(500f); // phase 2 -> 0
                gaze.Blink.Requested = true;
                gaze.AdvanceBlink(16f); // cycle 1 -> 2, draws Next(2000)
                reference.NextRandom(2000u);
                Require(liveState.CaptureRandomState().SequenceEqual(reference.CaptureRandomState()),
                    "Periodic blink hold did not share ProcessRandom.");

                // 4. Periodic eye sway (0x5bee18 / 0x5bee34)
                var eyes = new[] { Matrix4x4.identity, Matrix4x4.identity };
                gaze.Solver.ApplyEyeSway(1000f, eyes);
                reference.NextRandomUnitFloat();
                reference.NextRandomUnitFloat();
                Require(liveState.CaptureRandomState().SequenceEqual(reference.CaptureRandomState()),
                    "Periodic eye sway did not share ProcessRandom.");

                // 5. Script process binding without global BindProcessRandom (isolated session)
                LovePlusNativePresentationRandom.BindProcessRandom(null);
                var isolatedState = new ScenarioGameState();
                isolatedState.BindRandomStream(new ScenarioRandomStream(0x13572468u));
                var isolatedRef = new ScenarioGameState();
                isolatedRef.BindRandomStream(new ScenarioRandomStream(0x13572468u));
                var isolatedGaze = new LovePlusNativeGazeState();
                isolatedGaze.BindProcessRandom(isolatedState.NextRandomUnitFloat, b => (int)isolatedState.NextRandom((uint)b));
                isolatedGaze.ConfigureIdle(true);
                isolatedRef.NextRandomUnitFloat();
                isolatedGaze.Solver.ApplyEyeSway(1000f, eyes, isolatedGaze.ProcessRandomUnit);
                isolatedRef.NextRandomUnitFloat();
                isolatedRef.NextRandomUnitFloat();
                Require(isolatedState.CaptureRandomState().SequenceEqual(isolatedRef.CaptureRandomState()),
                    "Process-bound gaze/sway did not consume the script process RNG.");
            }
            finally
            {
                LovePlusNativePresentationRandom.BindProcessRandom(previous);
            }
            Debug.Log("LOVEPLUS_PARITY_CHECK_OK: shared-process-random");
        }

        private static void VerifySlot6RainSplash()
        {
            Require(LovePlusSceneRainSplash.Capacity == 99, "Slot 6 native capacity must be 99.");
            Require(Mathf.Approximately(LovePlusSceneRainSplash.EmitRate, 0.5f), "Slot 6 emit rate must be 0.5.");
            Require(Mathf.Approximately(LovePlusSceneRainSplash.GravityMetersPerSecondSquared, -8.0f),
                "Slot 6 native gravity must be -800 cm/s^2.");
            Require(LovePlusSceneRainSplash.EmitterBoneIds.Length == 8 &&
                    LovePlusSceneRainSplash.EmitterBoneIds[0] == 0x1dd2 &&
                    LovePlusSceneRainSplash.EmitterBoneIds[7] == 0x1dd9,
                "Slot 6 umbrella rib bone IDs must span 0x1dd2..0x1dd9.");

            var coordGo = new GameObject("Slot6TestCoordinates");
            var camGo = new GameObject("Slot6TestCamera", typeof(Camera));
            var boneObjects = new List<Transform>();
            try
            {
                var cam = camGo.GetComponent<Camera>();
                cam.transform.position = new Vector3(0f, 1.3f, 2.0f);
                cam.transform.LookAt(new Vector3(0f, 1.2f, 0f));

                for (var i = 0; i < 8; i++)
                {
                    var angle = i * Mathf.PI * 0.25f;
                    var bone = new GameObject("UmbrellaRib_" + i).transform;
                    bone.SetParent(coordGo.transform, false);
                    bone.localPosition = new Vector3(Mathf.Cos(angle) * 0.45f, 1.6f, Mathf.Sin(angle) * 0.45f);
                    boneObjects.Add(bone);
                }

                using var splash = new LovePlusSceneRainSplash(coordGo.transform, cam);
                splash.BindEmittersForTest(boneObjects);
                Require(splash.HasActiveEmitters, "Slot 6 failed to bind test umbrella emitters.");

                var peakDrops = 0;
                for (var frame = 0; frame < 60; frame++)
                {
                    splash.Advance(0.05f, visible: true, fade: 0f);
                    peakDrops = Mathf.Max(peakDrops, splash.ActiveDropCount);
                    Require(splash.ActiveDropCount <= LovePlusSceneRainSplash.Capacity,
                        "Slot 6 exceeded native capacity 99.");
                }
                Require(peakDrops > 0 && splash.IsVisible, "Slot 6 never spawned visible umbrella rain drips.");

                // Stop emitting by moving emitters inactive? Instead disable visibility and verify cleanup.
                splash.Advance(0.05f, visible: false, fade: 0f);
                Require(splash.ActiveDropCount == 0 && !splash.IsVisible,
                    "Slot 6 did not clear active drips when hidden.");

                // Verify floor cull at y <= 0: spawn at low height and advance until all fall below floor.
                for (var i = 0; i < boneObjects.Count; i++)
                    boneObjects[i].localPosition = new Vector3(0f, 0.05f, 0f);
                for (var frame = 0; frame < 80; frame++) splash.Advance(0.05f, visible: true, fade: 0f);
                Require(splash.ActiveDropCount < 30, "Slot 6 drips were not culled at floor y <= 0.");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(coordGo);
            }
            Debug.Log("LOVEPLUS_PARITY_CHECK_OK: slot6-umbrella-rain-splash");
        }

        private static void VerifySeatedTablePortraitFraming()
        {
            var document = LovePlusCameraPresetDocument.FromJson(
                LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_camera_presets_v1").text);
            var aspects = new[] { 720f / 1280f, 720f / 1592f, 720f / 1776f };
            // Test shortest/curved front edge (table_000 = 0.709m, table_008 = 0.714m)
            // and typical dining tables (table_001 = 0.914m, table_037 = 1.052m).
            var tableDepths = new[] { 0.709f, 0.714f, 0.914f, 1.052f };

            var girlConfigs = new (int Girl, int Axis, uint Selector, float TableY)[]
            {
                (0, 0, 10u, 1.030f),
                (0, 0, 11u, 1.030f),
                (1, 2, 95u, 0.995f),
                (1, 2, 96u, 0.995f),
                (2, 1, 177u, 1.070f),
                (2, 1, 178u, 1.070f),
            };

            Require(!LovePlusDemoBootstrap.RequiresGeneralSeatedTableFraming(2, 177u, 10484u, 400f / 240f),
                "Landscape aspect must not trigger portrait seated table framing.");

            var rootGo = new GameObject("SeatedTableCoordRoot");
            var camGo = new GameObject("SeatedTableCam", typeof(Camera));
            try
            {
                var cam = camGo.GetComponent<Camera>();
                var controller = camGo.AddComponent<LovePlusCameraPresentationController>();
                controller.Initialize(cam, rootGo.transform, document, 0);
                controller.ConfigureStoryFraming(() => true);

                foreach (var cfg in girlConfigs)
                {
                    controller.CharacterAxis = cfg.Axis;
                    var rearWorld = rootGo.transform.TransformPoint(new Vector3(0f, cfg.TableY, 0.20f));

                    foreach (var depth in tableDepths)
                    {
                        var frontWorld = rootGo.transform.TransformPoint(new Vector3(0f, cfg.TableY, 0.20f + depth));
                        foreach (var aspect in aspects)
                        {
                            cam.aspect = aspect;
                            var useSeated = LovePlusDemoBootstrap.RequiresGeneralSeatedTableFraming(
                                cfg.Girl, cfg.Selector, 10484u, aspect);
                            controller.ConfigureSeatedTableFraming(
                                () => useSeated,
                                () => (rearWorld, frontWorld, 0f));
                            controller.SetCamera(cfg.Selector);
                            controller.RefreshViewport();

                            var frontVp = cam.WorldToViewportPoint(frontWorld);
                            Require(frontVp.y < 0f,
                                $"Exposed legs beneath table! girl={cfg.Girl} sel={cfg.Selector} depth={depth:F3} aspect={aspect:F3} frontVpY={frontVp.y:F3}");

                            var rearVp = cam.WorldToViewportPoint(rearWorld);
                            Require(rearVp.y <= LovePlusCameraPresentationController.SeatedTableMaxRearViewportY + 0.005f,
                                $"Oversized tabletop slab! girl={cfg.Girl} sel={cfg.Selector} depth={depth:F3} aspect={aspect:F3} rearVpY={rearVp.y:F3}");

                            var baseFov = LovePlusCameraPresentationController.PortableVerticalFieldOfView(
                                controller.OriginalFieldOfViewDegrees, aspect);
                            Require(Mathf.Abs(cam.fieldOfView - baseFov) < 0.01f,
                                $"Shift-only framing changed FOV! girl={cfg.Girl} sel={cfg.Selector} fov={cam.fieldOfView:F3} base={baseFov:F3}");
                        }
                    }
                }

                // Verify L+ portrait table framing uses the same shift-only 1.00x FOV policy on ordinary tables.
                var lplusTableGo = new GameObject("LplusTableSurface");
                lplusTableGo.transform.SetParent(rootGo.transform, false);
                try
                {
                    var lplusConfigs = new (int Axis, uint Selector, float TableY)[]
                    {
                        (0, 10u, 1.030f), (0, 24u, 1.030f),
                        (2, 95u, 0.995f), (2, 109u, 0.995f),
                        (1, 177u, 1.070f), (1, 191u, 1.070f),
                    };
                    using (controller.AcquireFullActivityFraming(LovePlusCameraPresentationController.FullActivityFramingSource.LplusActivity))
                    {
                        controller.LplusActivityTable = () => (lplusTableGo.transform, false, false);
                        foreach (var cfg in lplusConfigs)
                        {
                            controller.CharacterAxis = cfg.Axis;
                            lplusTableGo.transform.localPosition = new Vector3(0f, cfg.TableY, 0.20f);
                            var rearWorld = lplusTableGo.transform.position;
                            var frontWorld = lplusTableGo.transform.TransformPoint(new Vector3(0f, 0f, 1.154f));
                            foreach (var aspect in aspects)
                            {
                                cam.aspect = aspect;
                                controller.SetCamera(cfg.Selector);
                                controller.RefreshViewport();

                                var frontVp = cam.WorldToViewportPoint(frontWorld);
                                Require(frontVp.y < 0f,
                                    $"L+ table exposed legs! sel={cfg.Selector} aspect={aspect:F3} frontVpY={frontVp.y:F3}");
                                var rearVp = cam.WorldToViewportPoint(rearWorld);
                                Require(rearVp.y <= LovePlusCameraPresentationController.SeatedTableMaxRearViewportY + 0.005f,
                                    $"L+ table slab too tall! sel={cfg.Selector} aspect={aspect:F3} rearVpY={rearVp.y:F3}");
                                var baseFov = LovePlusCameraPresentationController.PortableVerticalFieldOfView(
                                    controller.OriginalFieldOfViewDegrees, aspect);
                                Require(Mathf.Abs(cam.fieldOfView - baseFov) < 0.01f,
                                    $"L+ ordinary table zoomed FOV! sel={cfg.Selector} fov={cam.fieldOfView:F3} base={baseFov:F3}");
                            }
                        }
                        controller.LplusActivityTable = null;
                    }
                }
                finally
                {
                    Object.DestroyImmediate(lplusTableGo);
                }
            }
            finally
            {
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(rootGo);
            }
            Debug.Log("LOVEPLUS_PARITY_CHECK_OK: seated-table-portrait-framing");
        }

        private static void VerifyCorridorHighDefinitionBackground()
        {
            const string path = "Assets/LovePlusContent/LovePlusDemo/HighDefinition/Backgrounds/bs_5030_90_01.jpg";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Require(texture != null, "Missing HD corridor background texture: " + path);
            Require(texture.width == 941 && texture.height == 1672,
                $"Unexpected bs_5030_90_01 dimensions: {texture.width}x{texture.height}");
            Require(AssetDatabase.AssetPathToGUID(path) == "3438c686a46bf47f78ec1cd7491926ba",
                "bs_5030_90_01.jpg .meta GUID must remain preserved.");
            Debug.Log("LOVEPLUS_PARITY_CHECK_OK: corridor-hd-background");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
