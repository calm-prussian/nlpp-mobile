using System;
using System.Collections.Generic;
using System.Reflection;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class ActivityFramingSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const LovePlusCameraPresentationController.FullActivityFramingSource Food =
            LovePlusCameraPresentationController.FullActivityFramingSource.LunchBoxPresentation;
        private const LovePlusCameraPresentationController.FullActivityFramingSource Lplus =
            LovePlusCameraPresentationController.FullActivityFramingSource.LplusActivity;

        public static int Verify()
        {
            var checks = 0;
            foreach (var height in new[] { 960, 1280, 1592 })
            for (var axis = 0; axis < 3; axis++)
                using (var fixture = new Fixture(axis, height)) checks += fixture.Verify();
            Debug.Log("LOVEPLUS_ACTIVITY_FRAMING_OK: " + checks +
                " checks; lunchbox offset, lease ownership, legacy/L+ priority and portrait/reference aspects");
            return checks;
        }

        private sealed class Fixture : IDisposable
        {
            private readonly GameObject root, cameraObject;
            private readonly Camera camera;
            private readonly LovePlusCameraPresentationController controller;
            private readonly List<IDisposable> leases = new List<IDisposable>();
            private readonly object nativePose;
            private readonly Matrix4x4 rootMatrix;
            private readonly Rect viewport;
            private readonly Vector3 portablePosition;
            private readonly Quaternion portableRotation;
            private int checks;

            public Fixture(int axis, int height)
            {
                root = new GameObject("Activity framing model coordinate fixture");
                cameraObject = new GameObject("Activity framing camera fixture", typeof(Camera));
                camera = cameraObject.GetComponent<Camera>();
                camera.enabled = false;
                viewport = new Rect(.03f, .07f, .91f, .89f);
                camera.rect = viewport;
                camera.aspect = 720f / height;
                root.transform.SetPositionAndRotation(new Vector3(.1f, -1.26f, .2f), Quaternion.Euler(0, 180, 0));
                root.transform.localScale = Vector3.one * 1.55f;
                rootMatrix = root.transform.localToWorldMatrix;
                controller = cameraObject.AddComponent<LovePlusCameraPresentationController>();
                // No resource/selector lookup: this fixture exercises an already
                // selected native pose and the real projection implementation.
                controller.Initialize(camera, root.transform, new LovePlusCameraPresetDocument(), axis);
                controller.ConfigureNativeXReflection(() => false);
                controller.ConfigureStoryFraming(() => true);
                nativePose = Activator.CreateInstance(typeof(LovePlusCameraPresentationController)
                    .GetNestedType("OriginalCameraPose", BindingFlags.NonPublic));
                nativePose.GetType().GetField("PositionCentimeters").SetValue(nativePose, new Vector3(10, 120, 220));
                nativePose.GetType().GetField("LookAtCentimeters").SetValue(nativePose, new Vector3(3, 80, 0));
                nativePose.GetType().GetField("FieldOfViewDegrees").SetValue(nativePose, 20f);
                Set("currentPose", nativePose);
                Set("hasCurrentPose", true);
                controller.RefreshViewport();
                portablePosition = camera.transform.position;
                portableRotation = camera.transform.rotation;
            }

            public int Verify()
            {
                ExpectFraming(false, "ordinary portrait baseline");
                var oldFood = Acquire(Food);
                ExpectFraming(true, "first lunchbox", lunchBox: true);
                IDisposable newFood = null;
                WithoutRefresh(() => newFood = Acquire(Food), "second lunchbox must retain the current aperture");
                WithoutRefresh(oldFood.Dispose, "old lunchbox teardown cannot clear the new lunchbox");
                WithoutRefresh(oldFood.Dispose, "duplicate teardown cannot refresh or remove a different token");
                ExpectFraming(true, "new lunchbox remains", lunchBox: true);
                newFood.Dispose();
                ExpectFraming(false, "last lunchbox releases portrait framing");

                oldFood = Acquire(Food);
                IDisposable newLplus = null;
                WithRefresh(() => newLplus = Acquire(Lplus), "L+ restores portrait character framing from lunchbox");
                ExpectFraming(true, "L+ has priority over the live lunchbox", lplus: true);
                WithoutRefresh(oldFood.Dispose, "old food teardown cannot clear a new L+ activity");
                ExpectFraming(true, "L+ remains after food", lplus: true);
                newLplus.Dispose();
                var oldLplus = Acquire(Lplus);
                newFood = Acquire(Food);
                WithRefresh(oldLplus.Dispose, "L+ exit restores the surviving lunchbox offset");
                ExpectFraming(true, "lunchbox remains after L+", lunchBox: true);

                // No photography pose/framing has been installed: kind8 must
                // still suppress food through the shared coordinate scope.
                controller.BeginPhotographyCoordinates();
                ExpectFraming(false, "kind8 photography has priority over food");
                WithoutRefresh(controller.BeginPhotographyCoordinates, "repeated photography begin is stable");
                IDisposable pendingFood = null;
                WithoutRefresh(() => pendingFood = Acquire(Food), "food acquired during photography remains pending");
                WithoutRefresh(newFood.Dispose, "food retirement during photography leaves the viewfinder unchanged");
                controller.EndPhotographyCoordinates();
                ExpectFraming(true, "photography exit restores the surviving lunchbox", lunchBox: true);
                WithoutRefresh(controller.EndPhotographyCoordinates, "repeated photography end is stable");
                controller.BeginPhotographyCoordinates();
                WithoutRefresh(pendingFood.Dispose, "retired pending food cannot affect the viewfinder");
                controller.EndPhotographyCoordinates();
                ExpectFraming(false, "photography exit never resurrects released food");

                newFood = Acquire(Food);
                WithRefresh(() => controller.SetFullActivityFraming(true), "legacy override removes the food offset");
                ExpectFraming(true, "legacy has priority over the live lunchbox");
                WithoutRefresh(newFood.Dispose, "food teardown preserves a legacy override");
                controller.BeginPhotographyCoordinates();
                ExpectFraming(true, "explicit legacy override retains its existing priority");
                controller.SetFullActivityFraming(false);
                ExpectFraming(false, "legacy release restores the active photography aperture");
                newLplus = Acquire(Lplus);
                ExpectFraming(true, "L+ retains its character aperture in the coordinate scope", lplus: true);
                newLplus.Dispose();
                ExpectFraming(false, "L+ release restores photography without revived food");
                controller.EndPhotographyCoordinates();

                newFood = Acquire(Food);
                WithRefresh(() => controller.SetFullActivityFraming(true), "adding legacy to food refreshes the offset");
                ExpectFraming(true, "legacy retains the original full-activity composition");
                WithRefresh(() => controller.SetFullActivityFraming(false), "legacy false restores the surviving food offset");
                ExpectFraming(true, "legacy false cannot clear food", lunchBox: true);
                WithoutRefresh(() => controller.SetFullActivityFraming(false), "repeated legacy false is stable");
                newFood.Dispose();
                ExpectFraming(false, "all independent requests released");

                oldLplus = Acquire(Lplus);
                var baseFov = camera.fieldOfView;
                var basePosition = camera.transform.position;
                var lplusMeal = Acquire(LovePlusCameraPresentationController.FullActivityFramingSource.LplusLunchBoxPresentation);
                Need(camera.fieldOfView > baseFov && camera.transform.position == basePosition,
                    "L+ tabletop aperture must widen without moving its preset.");
                lplusMeal.Dispose();
                ExpectFraming(true, "L+ meal exit restores the activity aperture", lplus: true);
                oldLplus.Dispose();
                ExpectFraming(false, "L+ meal exit leaves no framing lease");

                var gift = Acquire(LovePlusCameraPresentationController.FullActivityFramingSource.PresentBoxPresentation);
                ExpectFraming(true, "gift has its own handheld framing", presentBox: true);
                controller.BeginPhotographyCoordinates();
                ExpectFraming(false, "viewfinder suppresses gift framing");
                controller.EndPhotographyCoordinates();
                ExpectFraming(true, "gift framing resumes after photography", presentBox: true);
                gift.Dispose();
                WithoutRefresh(gift.Dispose, "retired gift lease is harmless");
                ExpectFraming(false, "gift leaves no framing lease");

                var rejected = false;
                try { controller.AcquireFullActivityFraming((LovePlusCameraPresentationController.FullActivityFramingSource)(-1)); }
                catch (ArgumentOutOfRangeException) { rejected = true; }
                Need(rejected, "unknown request source was accepted");
                ExpectFraming(false, "invalid source leaves the camera unchanged");
                var failure = new InvalidOperationException("Activity framing refresh failure fixture");
                Exception actual = null;
                controller.ConfigureNativeXReflection(() => throw failure);
                try { controller.AcquireFullActivityFraming(Food); }
                catch (Exception error) { actual = error; }
                finally { controller.ConfigureNativeXReflection(() => false); }
                Need(ReferenceEquals(actual, failure), "framing acquisition swallowed a presentation failure");
                controller.RefreshViewport();
                ExpectFraming(false, "failed acquisition leaves no undisclosed framing lease");
                Need(camera.transform.position == portablePosition && camera.transform.rotation == portableRotation,
                    "request teardown failed to restore the ordinary portable camera pose");
                VerifyLplusBedSideLyingFraming();
                return checks;
            }

            private void VerifyLplusBedSideLyingFraming()
            {
                // Issue #34 regression: cam_*_love_plus_sit_on_bed (66 / 149 / 233) on portrait displays
                // keeps upright sitting at X=0 unchanged, and smoothly pans/widens when lying sideways on the bed.
                var bedPose = Activator.CreateInstance(typeof(LovePlusCameraPresentationController)
                    .GetNestedType("OriginalCameraPose", BindingFlags.NonPublic));
                bedPose.GetType().GetField("PositionCentimeters").SetValue(bedPose, new Vector3(0f, 104f, 127f));
                bedPose.GetType().GetField("LookAtCentimeters").SetValue(bedPose, new Vector3(0f, 84f, -23f));
                bedPose.GetType().GetField("FieldOfViewDegrees").SetValue(bedPose, 20f);
                var selectorProp = typeof(LovePlusCameraPresentationController)
                    .GetProperty(nameof(LovePlusCameraPresentationController.CurrentSelector));
                var savedPose = Get("currentPose");
                var savedSelector = controller.CurrentSelector;
                var savedHasSelector = Get("hasCurrentSelector");
                try
                {
                    Set("currentPose", bedPose);
                    selectorProp.SetValue(controller, 66u);
                    Set("hasCurrentSelector", true);
                    var lplusLease = controller.AcquireFullActivityFraming(Lplus);
                    try
                    {
                        controller.LplusActivityBed = null;
                        controller.RefreshViewport();
                        var uprightPos = camera.transform.position;
                        var uprightFov = camera.fieldOfView;

                        // Upright sitting (head near X=0 in root local space): strict no-op.
                        var uprightHead = root.transform.TransformPoint(new Vector3(0.02f, 1.05f, -0.23f));
                        var uprightChest = root.transform.TransformPoint(new Vector3(0.0f, 0.80f, -0.23f));
                        controller.LplusActivityBed = () => (true, uprightHead, uprightChest);
                        controller.RefreshViewport();
                        Need(Vector3.Distance(camera.transform.position, uprightPos) < 1e-5f &&
                             Mathf.Abs(camera.fieldOfView - uprightFov) < 1e-5f,
                            "Upright sitting on bed should not shift or widen L+ bed camera.");

                        // Side-lying pose (m_31593_10: head at lateral 0.58m, Y=0.53m, Z=-0.59m; chest at 0.33m, Y=0.50m, Z=-0.65m).
                        var lyingHead = root.transform.TransformPoint(new Vector3(-0.58f, 0.53f, -0.59f));
                        var lyingChest = root.transform.TransformPoint(new Vector3(-0.33f, 0.50f, -0.65f));
                        controller.LplusActivityBed = () => (true, lyingHead, lyingChest);
                        controller.RefreshViewport();
                        Need(camera.fieldOfView > uprightFov + 5f,
                            "Side-lying bed pose did not widen portrait FOV.");
                        var headVp = ProjectMatrixViewport(lyingHead);
                        var chestVp = ProjectMatrixViewport(lyingChest);
                        Need(headVp.z > 0f && headVp.x >= 0.15f && headVp.x <= 0.85f && headVp.y >= 0.35f && headVp.y <= 0.72f,
                            $"Side-lying head remained clipped or poorly framed in portrait viewport: {headVp}");
                        Need(chestVp.z > 0f && chestVp.x >= 0.15f && chestVp.x <= 0.85f && chestVp.y >= 0.35f && chestVp.y <= 0.72f,
                            $"Side-lying chest was poorly framed in portrait viewport: {chestVp}");

                        // Photography coordinates must suppress L+ bed framing cleanly.
                        controller.BeginPhotographyCoordinates();
                        Need(Mathf.Abs(camera.fieldOfView - uprightFov) < 1e-4f,
                            "Photography viewfinder must suppress L+ bed framing.");
                        controller.EndPhotographyCoordinates();
                    }
                    finally
                    {
                        controller.LplusActivityBed = null;
                        lplusLease.Dispose();
                    }
                }
                finally
                {
                    Set("currentPose", savedPose);
                    selectorProp.SetValue(controller, savedSelector);
                    Set("hasCurrentSelector", savedHasSelector);
                    controller.RefreshViewport();
                }
            }

            private Vector3 ProjectMatrixViewport(Vector3 worldPoint)
            {
                var clip = camera.projectionMatrix * camera.worldToCameraMatrix *
                    new Vector4(worldPoint.x, worldPoint.y, worldPoint.z, 1f);
                return new Vector3(clip.x / clip.w * .5f + .5f, clip.y / clip.w * .5f + .5f, clip.w);
            }

            private IDisposable Acquire(LovePlusCameraPresentationController.FullActivityFramingSource source)
            {
                var lease = controller.AcquireFullActivityFraming(source);
                leases.Add(lease);
                return lease;
            }

            private void WithoutRefresh(Action action, string message)
            {
                // A different valid FOV makes an unintended recomputation
                // observable without adding a production-only test counter.
                camera.fieldOfView = 71f;
                action();
                Need(camera.fieldOfView == 71f, message);
                controller.RefreshViewport();
            }

            private void WithRefresh(Action action, string message)
            {
                camera.fieldOfView = 71f;
                action();
                Need(camera.fieldOfView != 71f, message);
            }

            private void ExpectFraming(bool full, string message, bool lunchBox = false, bool presentBox = false, bool lplus = false)
            {
                var expected = full && !presentBox && !lplus
                    ? LovePlusCameraPresentationController.FullActivityVerticalFieldOfView(20, camera.aspect)
                    : LovePlusCameraPresentationController.PortableVerticalFieldOfView(20, camera.aspect);
                if (presentBox && camera.aspect < 1f)
                    expected = 2f * Mathf.Atan(LovePlusCameraPresentationController.PresentBoxApertureScale * Mathf.Tan(expected * .5f * Mathf.Deg2Rad)) * Mathf.Rad2Deg;
                Need(Mathf.Abs(camera.fieldOfView - expected) < .0001f, message);
                Need((bool)Get("appliedStoryFraming") == !full,
                    "activity aperture and portable story translation disagree: " + message);
                Need(Equals(nativePose, Get("currentPose")) && controller.CurrentSelector == 0 &&
                    controller.OriginalFieldOfViewDegrees == 20,
                    "framing modified the selected native pose: " + message);
                Need(root.transform.localToWorldMatrix == rootMatrix && camera.rect == viewport,
                    "framing modified model transforms or the camera viewport: " + message);
                if (full)
                {
                    var args = new[] { nativePose, null, null };
                    typeof(LovePlusCameraPresentationController).GetMethod("GetWorldPosePoints", Private)
                        .Invoke(controller, args);
                    var nativePosition = (Vector3)args[1];
                    var nativeTarget = (Vector3)args[2];
                    var rotation = Quaternion.LookRotation(nativeTarget - nativePosition, root.transform.up);
                    var fraction = presentBox ? LovePlusCameraPresentationController.PresentBoxUpwardViewportFraction :
                        lunchBox ? LovePlusCameraPresentationController.LunchBoxUpwardViewportFraction : 0f;
                    var viewHeight = 2f * Vector3.Distance(nativePosition, nativeTarget) *
                        Mathf.Tan(expected * .5f * Mathf.Deg2Rad);
                    var offset = rotation * Vector3.down * (viewHeight * fraction);
                    Need(Vector3.Distance(camera.transform.position, nativePosition + offset) < .00001f &&
                        Vector3.Distance((Vector3)Get("currentLookAtWorld"), nativeTarget + offset) < .00001f,
                        "food-only offset or FullActivity priority is incorrect: " + message);
                    var projected = camera.WorldToViewportPoint(nativeTarget);
                    var clip = camera.projectionMatrix * camera.worldToCameraMatrix *
                        new Vector4(nativeTarget.x, nativeTarget.y, nativeTarget.z, 1f);
                    var matrixViewport = new Vector3(clip.x / clip.w * .5f + .5f,
                        clip.y / clip.w * .5f + .5f, clip.w);
                    var pixelRect = camera.pixelRect;
                    // Unity's native screen projection rounds the viewport's
                    // pixel edges before normalizing by the original fractional
                    // pixelRect. Preserve the exact geometric fraction as a
                    // separate assertion; pixel quantization is not a tolerance.
                    var roundedPixels = Rect.MinMaxRect(Mathf.Round(pixelRect.xMin), Mathf.Round(pixelRect.yMin),
                        Mathf.Round(pixelRect.xMax), Mathf.Round(pixelRect.yMax));
                    var expectedProjected = new Vector2(
                        (roundedPixels.xMin + matrixViewport.x * roundedPixels.width - pixelRect.xMin) / pixelRect.width,
                        (roundedPixels.yMin + matrixViewport.y * roundedPixels.height - pixelRect.yMin) / pixelRect.height);
                    var projectionDetails =
                        $"; actual={projected.ToString("R")}, expectedY={.5f + fraction:R}, " +
                        $"matrixViewport={matrixViewport.ToString("R")}, graphics={SystemInfo.graphicsDeviceType}, " +
                        $"axis={controller.CharacterAxis}, rect={camera.rect.ToString("R")}, " +
                        $"pixelRect={pixelRect.ToString("R")}, roundedPixels={roundedPixels.ToString("R")}, " +
                        $"expectedProjected={expectedProjected.ToString("R")}, aspect={camera.aspect:R}, fov={camera.fieldOfView:R}, " +
                        $"camera={camera.transform.position.ToString("R")}, target={nativeTarget.ToString("R")}, " +
                        $"lookAt={((Vector3)Get("currentLookAtWorld")).ToString("R")}, projection={camera.projectionMatrix.ToString("R")}";
                    Need(Mathf.Abs(matrixViewport.x - .5f) < .00001f &&
                        Mathf.Abs(matrixViewport.y - (.5f + fraction)) < .00001f,
                        "lunchbox scene shift is not the shared look-at-plane fraction: " + message + projectionDetails);
                    Need(Mathf.Abs(projected.x - expectedProjected.x) < .00001f &&
                        Mathf.Abs(projected.y - expectedProjected.y) < .00001f,
                        "native viewport projection differs from rounded pixel-edge mapping: " + message + projectionDetails);
                    var position = camera.transform.position;
                    controller.RefreshViewport();
                    controller.RefreshViewport();
                    Need(camera.transform.position == position,
                        "repeated refresh accumulated a camera translation: " + message);
                }
            }

            private object Get(string field) => typeof(LovePlusCameraPresentationController).GetField(field, Private).GetValue(controller);
            private void Set(string field, object value) => typeof(LovePlusCameraPresentationController).GetField(field, Private).SetValue(controller, value);
            private void Need(bool value, string message)
            {
                if (!value) throw new InvalidOperationException("Activity framing: " + message);
                checks++;
            }

            public void Dispose()
            {
                try
                {
                    foreach (var lease in leases) lease.Dispose();
                    controller.SetFullActivityFraming(false);
                    controller.EndPhotographyCoordinates();
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(cameraObject);
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
        }

        public static void RunFromCommandLine()
        {
            try { Verify(); UnityEditor.EditorApplication.Exit(0); }
            catch (Exception error) { Debug.LogException(error); UnityEditor.EditorApplication.Exit(1); }
        }
    }
}
