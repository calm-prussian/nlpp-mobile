using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusPortraitFramingSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = LovePlusCameraPresetDocument.FromJson(LovePlus.Content.LovePlusResources.Load<TextAsset>(
                "LovePlusDemo/Runtime/unity_camera_presets_v1").text);
            var output = Path.GetFullPath("build/portrait-framing-r55");
            Directory.CreateDirectory(output);
            foreach (var girl in new[] { "manaka", "rinko", "nene" })
            {
                var root = new GameObject("Framing coordinate");
                root.transform.position = new Vector3(0, -1.26f, 0);
                root.transform.rotation = Quaternion.Euler(0, 180, 0);
                root.transform.localScale = Vector3.one * 1.55f;
                var axis = girl == "manaka" ? 0 : girl == "rinko" ? 2 : 1;
                var presentation = root.AddComponent<LovePlusCharacterPresentationController>();
                presentation.MotionCharacterAxis = axis;
                var avatar = root.AddComponent<LovePlusCharacterAvatarController>();
                avatar.Initialize(presentation, null);
                var resource = "LovePlusDemo/Characters/" + girl + "_opening_presentation_animated";
                avatar.LoadBaseVisual(LovePlus.Content.LovePlusResources.Load<GameObject>(resource), resource, LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(resource));
                var model = avatar.ActiveVisual;
                presentation.SetDatabase(LovePlusPresentationDocument.FromJson(LovePlus.Content.LovePlusResources.Load<TextAsset>(
                    "LovePlusDemo/Runtime/unity_presentation_v3").text));
                presentation.RequestMotion(1, false);
                presentation.TickNativePresentation(0);
                presentation.SamplePresentationPose();
                LovePlusNativeBoneMatrices.Bind(model).Publish();
                var cameraObject = new GameObject("Framing camera", typeof(Camera));
                try
                {
                    var camera = cameraObject.GetComponent<Camera>();
                    camera.aspect = 1216f / 2688f;
                    var controller = cameraObject.AddComponent<LovePlusCameraPresentationController>();
                    controller.Initialize(camera, root.transform, document, axis);
                    controller.SetCamera(0);
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(.78f, .94f, .93f);
                    var pose = camera.transform.position;
                    var rotation = camera.transform.rotation;
                    var scale = root.transform.localScale;
                    Capture(camera, Path.Combine(output, girl + "-portrait.png"));
                    foreach (var aspect in new[] { 1216f / 2688f, .6f, .75f })
                    {
                        camera.aspect = aspect;
                        camera.fieldOfView = LovePlusCameraPresentationController.PortableVerticalFieldOfView(20, aspect);
                        var face = ProjectBounds(camera, model.GetComponentsInChildren<Renderer>()
                            .Where(value => value.name.StartsWith("face", StringComparison.Ordinal)));
                        if (face.size.x < .35f || face.size.x > 1f || face.max.y > 1.05f || face.center.y < .55f)
                            throw new InvalidOperationException($"Portrait head framing failed: girl={girl}, aspect={aspect}, face={face}");
                        if (camera.transform.position != pose || camera.transform.rotation != rotation || root.transform.localScale != scale)
                            throw new InvalidOperationException("Portrait composition changed native camera pose or model proportions");
                        Debug.Log($"LOVEPLUS_PORTRAIT_FRAMING_CASE_OK: girl={girl}, aspect={aspect}, face={face}");
                    }
                    camera.aspect = 1216f / 2688f;
                    camera.fieldOfView = 2 * Mathf.Atan(Mathf.Tan(10 * Mathf.Deg2Rad) * (400f / 240f) / camera.aspect) * Mathf.Rad2Deg;
                    Capture(camera, Path.Combine(output, girl + "-previous.png"));

                    if (girl == "nene")
                    {
                        if (!document.TryGet(180, axis, out var a000SidePreset))
                            throw new InvalidOperationException(
                                "a000 object 0 Nene camera selector 180 did not resolve");
                        controller.SetCamera(180);

                        var nativeYaw = Quaternion.AngleAxis(
                            -LovePlusCameraPresentationController.OriginalTurnUnitsToDegrees(
                                LovePlusCameraPresentationController.OriginalDegreesToTurnUnits(
                                    a000SidePreset.orientation_angle_a_degrees)),
                            Vector3.up);
                        var nativePosition = nativeYaw * (new Vector3(
                            a000SidePreset.position_original_cm[0],
                            a000SidePreset.position_original_cm[1],
                            a000SidePreset.position_original_cm[2]) / 100f);
                        var nativeLookAt = nativeYaw * (new Vector3(
                            a000SidePreset.look_at_original_cm[0],
                            a000SidePreset.look_at_original_cm[1],
                            a000SidePreset.look_at_original_cm[2]) / 100f);
                        var expectedUnityPosition = root.transform.TransformPoint(
                            new Vector3(-nativePosition.x, nativePosition.y, nativePosition.z));
                        var expectedUnityLookAt = root.transform.TransformPoint(
                            new Vector3(-nativeLookAt.x, nativeLookAt.y, nativeLookAt.z));
                        if (Vector3.Distance(camera.transform.position, expectedUnityPosition) >= .0001f ||
                            Vector3.Angle(
                                camera.transform.forward,
                                expectedUnityLookAt - expectedUnityPosition) >= .001f)
                            throw new InvalidOperationException(
                                "a000 object 0 Nene side camera did not share the glTF X-axis reflection");
                    }
                    if (girl == "manaka")
                    {
                        controller.SetCamera(0);
                        VerifyBackgroundBlur(camera, model, Path.GetFullPath("build/bugs-20261203-010"));
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                    UnityEngine.Object.DestroyImmediate(cameraObject);
                }
            }
            Debug.Log("LOVEPLUS_PORTRAIT_FRAMING_OK: 3 characters x 3 portrait aspects; native camera transform and model scale unchanged");
        }

        private static void VerifyBackgroundBlur(Camera camera, GameObject model, string output)
        {
            Directory.CreateDirectory(output);
            var background = camera.gameObject.AddComponent<LovePlusBackgroundPresentationController>();
            background.Initialize(camera, LovePlusBackgroundDocument.FromJson(
                LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_backgrounds_v1").text));
            background.SetUseHighDefinitionAssets(true);
            background.SetBackground(10027u, 0u);
            var material = camera.GetComponentInChildren<SpriteRenderer>().sharedMaterial;
            var visible = true;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            void Configure(string method, object value) =>
                typeof(LovePlusBackgroundPresentationController).GetMethod(method, flags)
                    .Invoke(background, new[] { value });
            void Update(float seconds) => Configure("UpdateBackgroundBlur", seconds);
            Configure("BindBackgroundBlurActor", (Func<GameObject>)(() => visible ? model : null));
            var originalPosition = model.transform.position;
            Capture(camera, Path.Combine(output, "background-sharp.png"));
            Configure("SetBackgroundBlurEnabled", true);
            var center = camera.WorldToViewportPoint(model.GetComponentInChildren<Renderer>().bounds.center);
            var edge = camera.ViewportToWorldPoint(new Vector3(.25f, center.y, center.z));
            model.transform.position += edge - camera.ViewportToWorldPoint(center);
            Update(1.5f);
            var entranceBlend = material.GetFloat("_BackgroundBlurBlend");
            if (entranceBlend != 0f)
                throw new InvalidOperationException("A side entrance must remain sharp until the heroine reaches center.");

            model.transform.position = originalPosition;
            Update(.15f);
            var firstBlend = material.GetFloat("_BackgroundBlurBlend");
            Update(.15f);
            var secondBlend = material.GetFloat("_BackgroundBlurBlend");
            Update(1.5f);
            var centerBlend = material.GetFloat("_BackgroundBlurBlend");
            if (firstBlend <= 0f || firstBlend >= .3f || secondBlend <= firstBlend || secondBlend >= .5f || !Mathf.Approximately(centerBlend, 1f))
                throw new InvalidOperationException($"A centered actor must slowly fade in the background blur (first={firstBlend}, second={secondBlend}, center={centerBlend}).");
            Capture(camera, Path.Combine(output, "background-softened.png"));

            model.transform.position = originalPosition + camera.transform.right * 30f;
            Update(.1f);
            var leavingBlend = material.GetFloat("_BackgroundBlurBlend");
            if (leavingBlend <= 0f || leavingBlend >= centerBlend)
                throw new InvalidOperationException("Leaving the frame must fade out smoothly rather than snapping.");
            Update(1f);
            if (material.GetFloat("_BackgroundBlurBlend") != 0f)
                throw new InvalidOperationException("An off-screen actor blurred the background.");

            model.transform.position = originalPosition;
            Update(1.5f);
            visible = false;
            Update(.1f);
            var hidingBlend = material.GetFloat("_BackgroundBlurBlend");
            if (hidingBlend <= 0f || hidingBlend >= centerBlend)
                throw new InvalidOperationException("Hiding the actor must fade out smoothly.");
            Update(1f);
            if (material.GetFloat("_BackgroundBlurBlend") != 0f)
                throw new InvalidOperationException("A suppressed actor left the background blurred.");
            Configure("SetBackgroundBlurEnabled", false);
            if (material.GetTexture("_BlurredBackground") != null)
                throw new InvalidOperationException("Disabling background blur must release the cached texture.");
            Debug.Log($"LOVEPLUS_BACKGROUND_BLUR_OK: centered={centerBlend:F3}, entry={entranceBlend:F3}, first={firstBlend:F3}, hiding={hidingBlend:F3}");
        }

        private static Bounds ProjectBounds(Camera camera, System.Collections.Generic.IEnumerable<Renderer> renderers)
        {
            var initialized = false;
            var result = new Bounds();
            foreach (var renderer in renderers)
            for (var corner = 0; corner < 8; corner++)
            {
                var b = renderer.bounds;
                var point = camera.WorldToViewportPoint(new Vector3((corner & 1) == 0 ? b.min.x : b.max.x,
                    (corner & 2) == 0 ? b.min.y : b.max.y, (corner & 4) == 0 ? b.min.z : b.max.z));
                if (!initialized) { result = new Bounds(point, Vector3.zero); initialized = true; }
                else result.Encapsulate(point);
            }
            if (!initialized) throw new InvalidOperationException("No actual face renderers in portrait fixture");
            return result;
        }

        private static void Capture(Camera camera, string path)
        {
            var target = new RenderTexture(608, 1344, 24);
            var pixels = new Texture2D(608, 1344, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 608, 1344), 0, 0);
                pixels.Apply();
                File.WriteAllBytes(path, pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
