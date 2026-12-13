using System;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo.Editor
{
    public static class PhotographySceneDepthSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var cameraObject = new GameObject("Original scene9 depth probe");
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var source = new Material(LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit"));
            var variant = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlitPhotographyDepth");
            var copy = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyDepthAttachmentCopy");
            var transparent = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false; camera.orthographic = true; camera.orthographicSize = 1;
                camera.aspect = 32f / 48; camera.nearClipPlane = .1f; camera.farClipPlane = 10;
                quad.transform.position = Vector3.forward;
                quad.GetComponent<Renderer>().sharedMaterial = source;
                source.SetFloat("_NativeCull", (float)CullMode.Off);
                source.SetFloat("_NativeZTest", (float)CompareFunction.LessEqual);
                source.SetFloat("_NativeZWrite", 1);
                source.SetFloat("_NativeAlphaTest", 0);
                var pass = LovePlusPhotographySceneDepth.Pass.Perspective(new Vector4(0, 0, 100, 0), 50, 250, 0);
                var draws = new[] { new LovePlusPhotographySceneDepth.Draw(quad.GetComponent<Renderer>(), 0, source, variant) };
                var expected = (float)(Math.Floor((-62.5 * pass.Scale) * 0xffffff) / 0xffffff);
                var normal = Read(camera, draws, pass, copy);
                Need(Math.Abs(normal - expected) < 0.000001f, "Actual material W-depth differs from original plane/126f5c scale: actual=" + normal.ToString("R") + " expected=" + expected.ToString("R"));
                VerifyRetainedBackground(camera, draws, pass);
                VerifyLivePreview(camera, quad, source, draws, pass);
                source.SetFloat("_NativeZWrite", 0);
                Need(Math.Abs(Read(camera, draws, pass, copy) - 1) < 0.000001f, "Native ZWrite=0 was replaced with a silhouette depth.");
                source.SetFloat("_NativeZWrite", 1);
                transparent.SetPixel(0, 0, Color.clear); transparent.Apply(); source.mainTexture = transparent;
                source.SetFloat("_NativeAlphaTest", 1); source.SetFloat("_NativeAlphaFunction", 6); source.SetFloat("_NativeAlphaReference", 128);
                Need(Math.Abs(Read(camera, draws, pass, copy) - 1) < 0.000001f, "Original material alpha rejection did not discard depth.");
                Debug.Log("LOVEPLUS_PHOTOGRAPHY_SCENE_DEPTH_PASS: real original-material fragment, W-depth plane/scale, alpha rejection and ZWrite preservation; controlled one-draw input, NOT scene9 owner list recovery.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(source); UnityEngine.Object.DestroyImmediate(transparent);
                UnityEngine.Object.DestroyImmediate(quad); UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }
        private static float Read(Camera camera, LovePlusPhotographySceneDepth.Draw[] draws,
            LovePlusPhotographySceneDepth.Pass pass, Shader copy)
        {
            var originalTarget = camera.targetTexture;
            var originalMask = camera.cullingMask;
            var originalClear = camera.clearFlags;
            var surface = LovePlusPhotographySceneDepth.CaptureScene9(camera, draws, pass,
                new Vector2Int(64, 48), new Vector2Int(32, 48), copy);
            Need(camera.targetTexture == originalTarget && camera.cullingMask == originalMask && camera.clearFlags == originalClear,
                "Scene9 capture changed its borrowed presentation camera.");
            var pixels = new Texture2D(64, 64, TextureFormat.RGBAFloat, false, true);
            var old = RenderTexture.active;
            try
            {
                RenderTexture.active = surface;
                pixels.ReadPixels(new Rect(0, 0, 64, 64), 0, 0); pixels.Apply();
                return pixels.GetPixel(48, 40).r;
            }
            finally
            {
                RenderTexture.active = old;
                RenderTexture.ReleaseTemporary(surface); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
        private static void VerifyRetainedBackground(Camera camera, LovePlusPhotographySceneDepth.Draw[] draws,
            LovePlusPhotographySceneDepth.Pass pass)
        {
            var target = LovePlusPhotographyStencilCapture.CreateTarget(64, 64);
            var pixels = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var old = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                GL.Clear(true, true, new Color(.1f, .2f, .8f, 1));
                LovePlusPhotographySceneDepth.RenderScene9Color(camera, draws, pass, target);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 64, 64), 0, 0); pixels.Apply();
                var corner = pixels.GetPixel(0, 0);
                Need(Math.Abs(corner.r - .1f) < .02f && Math.Abs(corner.b - .8f) < .02f,
                    "Scene9 erased the preceding background color pass.");
                var center = pixels.GetPixel(32, 32);
                Need(center.r > .8f && center.g > .8f,
                    "Original scene9 material color did not composite over the retained background.");
            }
            finally
            {
                RenderTexture.active = old; RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static void VerifyLivePreview(Camera camera, GameObject actor, Material source,
            LovePlusPhotographySceneDepth.Draw[] draws, LovePlusPhotographySceneDepth.Pass pass)
        {
            var foreground = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var foregroundMaterial = new Material(Shader.Find("Unlit/Color"));
            var target = LovePlusPhotographyStencilCapture.CreateTarget(64, 64);
            var pixels = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var originalOff = actor.GetComponent<Renderer>().forceRenderingOff;
            try
            {
                foregroundMaterial.color = Color.blue;
                foreground.GetComponent<Renderer>().sharedMaterial = foregroundMaterial;
                foreground.transform.position = new Vector3(0, 0, .5f);
                foreground.transform.localScale = Vector3.one * 3;
                camera.targetTexture = target;
                Color ReadCenter()
                {
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 64, 64), 0, 0); pixels.Apply();
                    return pixels.GetPixel(32, 32);
                }
                var baseline = ReadCenter();
                Need(baseline.b > .8f && baseline.r < .05f, "Preview fixture lacks an occluding background.");
                using (var preview = new LovePlusPhotographyPreview(camera,
                    () => new LovePlusPhotographyPreview.Frame(draws, pass)))
                {
                    var visible = ReadCenter();
                    Need(visible.r > .8f && visible.g > .8f, "Live scene8 depth still occludes scene9 actor.");
                    Need(actor.GetComponent<Renderer>().forceRenderingOff == originalOff,
                        "Live preview failed to restore renderer visibility after its camera.");
                    preview.Suspend(true);
                    var suspended = ReadCenter();
                    Need(suspended.b > .8f && suspended.r < .05f, "Explicit photo capture cannot suspend live preview.");
                    preview.Suspend(false);
                    Need(ReadCenter().r > .8f, "Preview did not resume after capture.");
                }
                Need(ReadCenter().r < .05f, "Disposed preview left a scene9 command attached.");
                Debug.Log("LOVEPLUS_PHOTOGRAPHY_PREVIEW_PASS: actual occluding scene8, shared camera, scene9 clear/draw, capture suspend/resume and disposal.");
            }
            finally
            {
                camera.targetTexture = previousTarget; RenderTexture.active = previousActive;
                UnityEngine.Object.DestroyImmediate(foreground); UnityEngine.Object.DestroyImmediate(foregroundMaterial);
                UnityEngine.Object.DestroyImmediate(pixels); RenderTexture.ReleaseTemporary(target);
            }
        }

        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
