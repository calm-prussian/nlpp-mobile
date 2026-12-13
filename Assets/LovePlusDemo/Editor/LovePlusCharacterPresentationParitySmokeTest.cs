using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCharacterPresentationParitySmokeTest
    {
        private static int result = 1;

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        public static void RunFromCommandLine()
        {
            result = 1;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.isPlaying = true;
        }

        private static async void OnPlayMode(PlayModeStateChange mode)
        {
            if (mode == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= OnPlayMode;
                EditorApplication.Exit(result);
                return;
            }
            if (mode != PlayModeStateChange.EnteredPlayMode) return;
            try
            {
                var root = LovePlusExternalContentRoot.DefaultPath;
                var fashionPath = Path.Combine(root, "performance", "unity_fashion_v1.json");
                if (!File.Exists(fashionPath))
                    throw new FileNotFoundException("External fashion catalog missing: " + fashionPath);
                var database = LovePlusFashionDocument.FromJson(File.ReadAllText(fashionPath));

                VerifyLplusUmbrellaClearedOnExitAndDate(database);
                VerifyUmbrellaGatesAndItemPoseFiltering();
                VerifyOffSilentlyClearsPresentBoxItems(database);
                VerifyBodyMotionClosedEyeWindow();
                VerifyNativeCharacterHeightOffsets();
                await VerifyExternalSessionHeadManmAndRawFacialMotAsync();

                // Existing motion region regression (synchronous).
                LovePlusNativeMotionRegionSmokeTest.RunFromCommandLine();

                Debug.Log("LOVEPLUS_CHARACTER_PRESENTATION_PARITY_ALL_OK");
                result = 0;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                result = 1;
            }
            finally
            {
                EditorApplication.isPlaying = false;
            }
        }

        private static uint FirstBodySelector(LovePlusFashionDocument database, uint storyGirl)
        {
            var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(storyGirl);
            for (uint selector = 0; selector < 1000; selector++)
            {
                if (database.TryGetClothRecord(axis, selector, 0, out var record) &&
                    record.family == "cloth" && record.type == 0)
                    return selector;
            }
            throw new InvalidOperationException("No valid body selector found for storyGirl=" + storyGirl);
        }

        private static void VerifyLplusUmbrellaClearedOnExitAndDate(LovePlusFashionDocument database)
        {
            var host = new GameObject("LplusUmbrellaLeakTest");
            try
            {
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                var state = new ScenarioGameState();
                state.NativeWeather.weather = 0; // sunny
                var lover = new LovePlusLoverAppearanceState { display_accessory_330 = -1 };
                fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                {
                    CurrentState = () => state,
                    CurrentLoverAppearance = _ => lover,
                    CurrentBackground = () => 10484,
                    CurrentResolvedBackground = () => 10484,
                    CurrentScriptWeather = () => 0u,
                    CurrentScriptUmbrellaMode = () => 1u,
                    CurrentDate = () => new LovePlusOriginalCalendarDate(2026, 6, 10, "test"),
                    CurrentHour = () => 14,
                });

                fashion.ResetCharacter(0);
                fashion.SetCloth(FirstBodySelector(database, 0), 0, 0);
                // Simulate rainy L+ outdoor activity (activity 5 -> umbrella 369 on Manaka).
                var props = LovePlusLplusActivityProps.Resolve(0, 5, 0, 1, 10);
                Require(props != null && props.VisibleItem == 369,
                    $"Expected L+ rainy activity 5 to assign umbrella 369, got {props?.VisibleItem}");
                fashion.SetLplusActivityProps(0, props);
                LovePlusCommittedFashionState committed = null;
                fashion.FashionCommitted += value => committed = value;

                fashion.Commit(0);
                Require(committed != null && committed.ActiveItems.Contains(369u),
                    "Expected L+ rainy props to show umbrella 369 while active.");

                // Exit L+: ClearLplusActivityProps must remove the L+ umbrella override.
                fashion.ClearLplusActivityProps();
                committed = null;
                fashion.Commit(0);
                Require(committed != null && !committed.ActiveItems.Contains(369u),
                    "Umbrella 369 leaked after ClearLplusActivityProps().");

                // Also verify ApplyDateOutfit clears any stale LplusActivityProps directly.
                fashion.SetLplusActivityProps(0, props);
                var prepared = new LovePlusLoverDateCoordinate.PreparedOutfit
                {
                    Context = 1,
                    Clothing = new LovePlusLoverDateClothing.Result { BodyStyle = 0 },
                    Coordinate = new LovePlusLoverDateCoordinate.Result
                    {
                        Appearance = fashion.CaptureCoordinateAppearance(0)
                    }
                };
                fashion.ApplyDateOutfit(0, prepared);
                committed = null;
                fashion.Commit(0);
                Require(committed != null && !committed.ActiveItems.Contains(369u),
                    "Umbrella 369 leaked into Date after ApplyDateOutfit().");

                Debug.Log("LOVEPLUS_PARITY_LPLUS_UMBRELLA_CLEAR_OK");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void VerifyUmbrellaGatesAndItemPoseFiltering()
        {
            // 1. Verify LovePlusScriptUmbrella.Apply honors datePending == 0 and lplusActive == true.
            var descriptor = new LovePlusCoordinateAppearance();
            descriptor.Cloth[0] = 0;
            var rainyAllowed = LovePlusScriptUmbrella.Apply(0, descriptor, 10001, 2, 1, 0, datePending: 1, lplusActive: false);
            var blockedByDatePending = LovePlusScriptUmbrella.Apply(0, descriptor, 10001, 2, 1, 0, datePending: 0, lplusActive: false);
            var blockedByLplus = LovePlusScriptUmbrella.Apply(0, descriptor, 10001, 2, 1, 0, datePending: 1, lplusActive: true);
            Require(rainyAllowed.Items.Contains(369), "Expected umbrella 369 on rainy allowed outdoor background.");
            Require(!blockedByDatePending.Items.Contains(369), "Expected datePending == 0 to suppress umbrella.");
            Require(!blockedByLplus.Items.Contains(369), "Expected lplusActive == true to suppress umbrella.");

            // 2. Verify present box (1) filters out umbrella (369) BEFORE ApplyFashionItems,
            //    and RetireItemPoses() + ApplyFashionItems() clears AutomaticUpper so hand pose is never stuck.
            var filtered = LovePlusNativeAssemblyPolicy.FilterItems(new uint[] { 1u, 369u }).ToArray();
            Require(!filtered.Contains(369u) && filtered.Contains(1u),
                "Present box 1 must filter out umbrella 369.");

            var regions = new LovePlusNativeMotionRegionPlayer();
            regions.ApplyFashionItems(0, LovePlusNativeAssemblyPolicy.FilterItems(new uint[] { 369u }));
            Require(regions.AutomaticUpper.Resource != null && regions.AutomaticUpper.Resource.Contains("m_upper004"),
                "Expected umbrella 369 to select m_upper004 on AutomaticUpper.");

            regions.RetireItemPoses();
            regions.ApplyFashionItems(0, filtered);
            Require(regions.AutomaticUpper.Resource == null && regions.HandDescriptor != null,
                $"Expected filtered present-box items after RetireItemPoses() to clear umbrella AutomaticUpper (got {regions.AutomaticUpper.Resource}) and apply present-box HandDescriptor.");

            regions.RetireItemPoses();
            regions.ApplyFashionItems(0, Array.Empty<uint>());
            Require(regions.AutomaticUpper.Resource == null && regions.HandDescriptor == null,
                "Expected empty items after RetireItemPoses() to clear both AutomaticUpper and HandDescriptor.");

            Debug.Log("LOVEPLUS_PARITY_UMBRELLA_FILTER_AND_POSE_CLEAR_OK");
        }

        private static void VerifyOffSilentlyClearsPresentBoxItems(LovePlusFashionDocument database)
        {
            var host = new GameObject("OffPresentBoxCleanupTest");
            try
            {
                var fashion = host.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                fashion.SetCoordinateEnvironment(new LovePlusFashionCoordinateEnvironment
                {
                    CurrentDate = () => new LovePlusOriginalCalendarDate(2026, 6, 10, "test"),
                });
                fashion.ResetCharacter(2);
                fashion.SetCloth(FirstBodySelector(database, 2), 0, 2);

                var commitCount = 0;
                fashion.FashionCommitted += _ => commitCount++;

                var gameState = new ScenarioGameState();
                var registry = LovePlusNativeCommands.CreateDefault(presentation: null, fashion: fashion);
                var runtime = new ScenarioRuntime(gameState, registry);
                var process = new LovePlusLoverScriptProcessState();
                runtime.LoverScriptProcess = process;

                // Stage present box (1 -> item 1 or 2), show girl 2 (on), hide box, then off().
                fashion.InitializePresentBox(true, 2);
                Require(fashion.CaptureState(2).ActiveItems.Any(LovePlusPresentBoxRules.IsBoxSelector),
                    "Expected present box item in ActiveItems after InitializePresentBox.");

                NativeCommandContext MakeContext(ScenarioOperation op, uint[] args) =>
                    (NativeCommandContext)Activator.CreateInstance(
                        typeof(NativeCommandContext),
                        BindingFlags.Instance | BindingFlags.NonPublic,
                        null,
                        new object[] { runtime, op, args },
                        null);

                var onOp = new ScenarioOperation { function_id = 33, argument_count = 1 };
                var offOp = new ScenarioOperation { function_id = 34, argument_count = 0 };
                var onResult = registry.Execute(MakeContext(onOp, new uint[] { 2 }));
                Require(onResult.Ticket == null, "33 on should complete.");
                Require(process.StudioGirl == 2u, "33 on should set StudioGirl = 2.");
                var commitsAfterOn = commitCount;

                // Execute 34 off(): must silently remove items 0/1/2 without publishing an async reload.
                var offResult = registry.Execute(MakeContext(offOp, Array.Empty<uint>()));
                Require(offResult.Ticket == null, "34 off should complete.");
                Require(process.StudioGirl == uint.MaxValue, "34 off should clear StudioGirl.");
                Require(commitCount == commitsAfterOn,
                    $"34 off must clear present box silently without firing FashionCommitted (before={commitsAfterOn}, after={commitCount}).");
                Require(!fashion.CaptureState(2).ActiveItems.Any(LovePlusPresentBoxRules.IsBoxSelector),
                    "34 off must strip present box items 0/1/2 from Fashion state.");

                // Subsequent on(2) must NOT re-attach the present box.
                LovePlusCommittedFashionState nextCommit = null;
                fashion.FashionCommitted += value => nextCommit = value;
                registry.Execute(MakeContext(onOp, new uint[] { 2 }));
                Require(nextCommit != null && !nextCommit.ActiveItems.Any(LovePlusPresentBoxRules.IsBoxSelector),
                    "Subsequent on(2) after off() must not retain ungiven present box.");

                Debug.Log("LOVEPLUS_PARITY_OFF_CLEARS_PRESENT_BOX_OK");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void VerifyBodyMotionClosedEyeWindow()
        {
            var blink = new LovePlusNativeBlinkState();
            blink.SetFace(0);
            blink.Disabled = true;

            // Enter 0x0b160001 closed-eye window [380, 411].
            blink.ApplyBodyMotionClosedEyeWindow(0x0b160001u, 380f);
            Require(blink.HoldClosed && !blink.Disabled && blink.Requested,
                "Expected 0x0b160001@380 to set HoldClosed=true, Disabled=false, Requested=true.");

            // Tick through Phase 0 -> Phase 1 -> closed hold.
            blink.Tick(0f);
            blink.Tick(blink.Period);
            Require(blink.Phase == 1 && Math.Abs(blink.Weight - 1f) < .0001f,
                $"Expected eyes to close and hold at Weight=1 while HoldClosed=true (phase={blink.Phase}, weight={blink.Weight}).");
            blink.Tick(500f);
            Require(blink.Phase == 1 && Math.Abs(blink.Weight - 1f) < .0001f,
                "Expected eyes to stay closed throughout HoldClosed window.");

            // Leave window at frame 412 -> HoldClosed clears and eyes open.
            blink.ApplyBodyMotionClosedEyeWindow(0x0b160001u, 412f);
            Require(!blink.HoldClosed, "Expected HoldClosed=false outside 0x0b160001 window.");
            blink.Tick(16f);
            Require(blink.Phase == 2, $"Expected transition to Phase 2 opening after window ends, got Phase={blink.Phase}.");
            blink.Tick(blink.Period);
            Require(blink.Phase == 0 && blink.Weight == 0f,
                $"Expected eyes to finish opening back to Phase 0, got Phase={blink.Phase}, Weight={blink.Weight}.");

            Debug.Log("LOVEPLUS_PARITY_BODY_MOTION_CLOSED_EYES_OK");
        }

        private static void VerifyNativeCharacterHeightOffsets()
        {
            Require(Math.Abs(LovePlusNativeSceneObjects.CharacterHeightOffsetMeters(0) - 0f) < 1e-6f,
                "Manaka height offset must be 0.");
            Require(Math.Abs(LovePlusNativeSceneObjects.CharacterHeightOffsetMeters(1) - (-0.05246f)) < 1e-5f,
                "Rinko height offset must be -5.246 cm (-0.05246 m).");
            Require(Math.Abs(LovePlusNativeSceneObjects.CharacterHeightOffsetMeters(2) - 0.02046f) < 1e-5f,
                "Nene height offset must be +2.046 cm (+0.02046 m).");
            Debug.Log("LOVEPLUS_PARITY_CHARACTER_HEIGHT_OFFSET_OK");
        }

        private static async Task VerifyExternalSessionHeadManmAndRawFacialMotAsync()
        {
            var host = new GameObject("ExternalHeadManmAndFacialMotTest");
            LovePlusExternalModelCommandSession session = null;
            try
            {
                var avatar = host.AddComponent<LovePlusCharacterAvatarController>();
                session = new LovePlusExternalModelCommandSession(host.transform, avatar);
                await VerifyExternalSessionAsync(session);
            }
            finally
            {
                session?.Dispose();
                UnityEngine.Object.Destroy(host);
            }
        }

        private static async Task VerifyExternalSessionAsync(LovePlusExternalModelCommandSession session)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            await session.ActivateAsync(0);
            await session.ApplyRoleDefaultDescriptorAsync(0);

            var loaded = (LovePlusLoadedPerformanceModel)typeof(LovePlusExternalModelCommandSession)
                .GetField("loaded", flags).GetValue(session);
            var animations = (LovePlusAnimationPackLibrary)typeof(LovePlusExternalModelCommandSession)
                .GetField("animationLibrary", flags).GetValue(session);
            var components = (List<LovePlusLoadedDebugModel>)typeof(LovePlusExternalModelCommandSession)
                .GetField("fashionComponents", flags).GetValue(session);

            // 1. Verify fixedHair (face) component exists and receives LovePlusNativeHeadManm updates!
            var faceComponent = components.FirstOrDefault(c => c?.Asset?.Entry?.component_role == "face");
            Require(faceComponent != null, "Expected fixedHair face component after ApplyRoleDefaultDescriptorAsync.");
            var faceManm = faceComponent.Container.GetComponent<LovePlusNativeHeadManm>();
            Require(faceManm != null, "Expected LovePlusNativeHeadManm on fixedHair face component.");

            session.ApplyFace(9, false); // face 9 activates eye sparkle MANM (0x252010)
            Require(faceManm.PlaybackEnabled,
                "fixedHair LovePlusNativeHeadManm did not activate on ApplyFace(9)!");

            session.ApplyFace(0, false);
            Require(!faceManm.PlaybackEnabled,
                "fixedHair LovePlusNativeHeadManm did not deactivate on ApplyFace(0)!");

            session.SetKissHeadMaterialOverride(true);
            Require(faceManm.PlaybackEnabled,
                "fixedHair LovePlusNativeHeadManm did not receive SetKissHeadMaterialOverride(true)!");
            session.SetKissHeadMaterialOverride(null);
            Require(!faceManm.PlaybackEnabled,
                "fixedHair LovePlusNativeHeadManm did not clear kissPlaybackOverride!");

            // 2. Verify external raw facial MOT sampling matches raw MOT with ZERO slot-0 hair drift
            //    (previously m__mouth__m_mouth_a0 bone 212 drifted 0.003477f when sampling pre-baked GLB!).
            Require(loaded.ActiveControllerBones != null, "Expected ActiveControllerBones after slot-0 hair swap.");
            var mouthClip = "m__mouth__m_mouth_a0";
            var motEntry = animations.FindFacialMotion(mouthClip);
            Require(motEntry != null, "Expected raw MOT entry for " + mouthClip);

            // Compute ground truth by evaluating raw MOT directly against slot-0 controller reference.
            var expectedPositions = new Dictionary<int, Vector3>();
            var expectedRotations = new Dictionary<int, Quaternion>();
            loaded.RestoreReferencePose();
            using (var truth = animations.CreatePlayer(motEntry))
            {
                truth.Bind(loaded.ActiveControllerBones);
                truth.SamplePose(0f, (bone, pos, rot, scale) =>
                {
                    var boneId = loaded.ActiveControllerBones.Single(pair => pair.Value == bone).Key;
                    expectedPositions[boneId] = pos;
                    expectedRotations[boneId] = rot;
                });
            }

            // Sample via LovePlusCharacterPresentationController (which now routes to raw MOT).
            loaded.RestoreReferencePose();
            var gaze = new LovePlusNativeGazeState();
            gaze.SetFace(0);
            gaze.Mouth.Request(mouthClip, 0f);
            loaded.Presentation.UseGazeState(gaze);
            loaded.Presentation.SamplePresentationPose();

            foreach (var pair in expectedPositions)
            {
                var actualBone = loaded.ActiveControllerBones[pair.Key];
                var posErr = Vector3.Distance(actualBone.localPosition, pair.Value);
                var rotErr = Quaternion.Angle(actualBone.localRotation, expectedRotations[pair.Key]);
                Require(posErr < 0.00005f && rotErr < 0.05f,
                    $"External facial MOT drifted on bone {pair.Key}: posErr={posErr:F6}, rotErr={rotErr:F4}");
            }

            Debug.Log($"LOVEPLUS_PARITY_HEAD_MANM_AND_RAW_FACIAL_MOT_OK: checkedBones={expectedPositions.Count}");
        }
    }
}
