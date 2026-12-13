using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LovePlus.Demo.Editor
{
    /// <summary>Exercise the common Home capture at the actual two-camera seam.</summary>
    public static class LovePlusCaptureCameraSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string ExpectedFailure = "capture cleanup probe";

        public static void RunFromCommandLine()
        {
            var output = Path.GetFullPath("build/lvr05-background-20261101/camera-regression");
            Directory.CreateDirectory(output);
            var objects = new System.Collections.Generic.List<Object>();
            T Keep<T>(T item) where T : Object { objects.Add(item); return item; }
            var hostObject = Keep(new GameObject("Capture test host"));
            var host = hostObject.AddComponent<LovePlusDemoBootstrap>();
            var world = Keep(new GameObject("Actual world camera", typeof(Camera))).GetComponent<Camera>();
            var oldUi = Keep(new GameObject("Original UI camera", typeof(Camera))).GetComponent<Camera>();
            var canvas = Keep(new GameObject("Capture canvas", typeof(Canvas), typeof(CanvasScaler))).GetComponent<Canvas>();
            var presentation = hostObject.AddComponent<LovePlusCameraPresentationController>();
            var shader = Shader.Find("Unlit/Color");
            Require(shader != null, "Missing control shader.");
            var green = Keep(new Material(shader) { color = Color.green });
            var red = Keep(new Material(shader) { color = Color.red });
            var worldTarget = Keep(new RenderTexture(111, 77, 24));
            var uiTarget = Keep(new RenderTexture(96, 64, 24));
            var oldActive = RenderTexture.active;
            var worldRenders = 0; var uiRenders = 0;
            Camera.CameraCallback onCull = camera =>
            {
                if (camera == world) worldRenders++;
                else if (camera.name == "Scenario UI Capture" || camera.name == "Home UI Capture")
                {
                    uiRenders++;
                    Require((camera.cullingMask & 1) == 0, "UI camera can render default-layer world geometry.");
                }
            };
            try
            {
                world.enabled = oldUi.enabled = false;
                world.transform.position = new Vector3(100, 0, -5);
                world.orthographic = true; world.orthographicSize = 1;
                world.clearFlags = CameraClearFlags.SolidColor; world.backgroundColor = Color.black;
                world.cullingMask = 1; world.targetTexture = worldTarget; world.aspect = 1.7f;
                oldUi.targetTexture = uiTarget;
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = oldUi;
                canvas.planeDistance = 2;
                var scaler = canvas.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(720, 1280);
                var marker = new GameObject("Blue UI marker", typeof(RectTransform), typeof(Image));
                marker.transform.SetParent(canvas.transform, false); marker.layer = 5;
                marker.GetComponent<Image>().color = Color.blue;
                ((RectTransform)marker.transform).sizeDelta = new Vector2(60, 60);
                var good = Keep(GameObject.CreatePrimitive(PrimitiveType.Quad));
                good.name = "Green actual-world geometry"; good.transform.position = new Vector3(100, 0, 0);
                good.transform.localScale = Vector3.one * 20; good.GetComponent<Renderer>().sharedMaterial = green;
                var decoy = Keep(GameObject.CreatePrimitive(PrimitiveType.Quad));
                decoy.name = "Red geometry visible only to legacy UI camera";
                decoy.transform.localScale = Vector3.one * 10; decoy.GetComponent<Renderer>().sharedMaterial = red;
                Set(host, "canvas", canvas); Set(host, "worldCamera", world); Set(host, "cameraPresentation", presentation);
                var capture = typeof(LovePlusHomeUiSmokeTest).GetMethod("Capture", BindingFlags.Static | BindingFlags.NonPublic);
                Action restored = () =>
                {
                    Require(world.targetTexture == worldTarget && Mathf.Approximately(world.aspect, 1.7f) && world.cullingMask == 1,
                        "Capture leaked world target/aspect/mask.");
                    Require(canvas.worldCamera == oldUi && canvas.renderMode == RenderMode.ScreenSpaceCamera &&
                        Mathf.Approximately(canvas.planeDistance, 2) && canvas.gameObject.layer == 0 && marker.layer == 5,
                        "Capture leaked UI ownership/layers.");
                    Require(RenderTexture.active == oldActive, "Capture leaked active render target.");
                };
                Camera.onPreCull += onCull;
                capture.Invoke(null, new object[] { host, output, "actual-world", (Action)(() => { }) });
                restored();
                foreach (var height in new[] { 1280, 1592 })
                {
                    var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    try
                    {
                        texture.LoadImage(File.ReadAllBytes(Path.Combine(output, "actual-world-" + height + ".png")));
                        var background = texture.GetPixel(texture.width / 4, texture.height / 2);
                        var overlay = texture.GetPixel(texture.width / 2, texture.height / 2);
                        Require(background.g > .9f && background.r < .1f && background.b < .1f,
                            "World pixels came from UI camera instead of actual camera.");
                        Require(overlay.b > .9f && overlay.r < .1f && overlay.g < .1f, "UI overlay missing over actual world.");
                    }
                    finally { Object.DestroyImmediate(texture); }
                }
                Require(worldRenders == 2 && uiRenders == 2, "Capture did not render each actual world/UI camera exactly once per frame.");
                try
                {
                    capture.Invoke(null, new object[] { host, output, "failure", (Action)(() => throw new InvalidOperationException(ExpectedFailure)) });
                    throw new InvalidOperationException("Expected capture failure was swallowed.");
                }
                catch (TargetInvocationException error) when (error.InnerException?.Message == ExpectedFailure) { }
                restored();
                Require(GameObject.Find("Scenario UI Capture") == null && GameObject.Find("Home UI Capture") == null,
                    "Failed capture leaked its camera.");
                Debug.Log("LOVEPLUS_CAPTURE_CAMERA_OK: actual world/default-layer decoy/UI overlay/two sizes/failure cleanup");
            }
            finally
            {
                Camera.onPreCull -= onCull; RenderTexture.active = oldActive;
                canvas.worldCamera = null; world.targetTexture = oldUi.targetTexture = null;
                for (var index = objects.Count - 1; index >= 0; index--) Object.DestroyImmediate(objects[index]);
            }
        }

        private static void Set(LovePlusDemoBootstrap host, string name, object value) =>
            typeof(LovePlusDemoBootstrap).GetField(name, Private).SetValue(host, value);
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
