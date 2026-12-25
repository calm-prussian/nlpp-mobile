using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo.Editor
{
    public static class PhotographyStencilCaptureSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var cameraObject = new GameObject("Photo stencil validation camera");
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var material = new Material(LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit"));
            var target = LovePlusPhotographyStencilCapture.CreateTarget(64, 64);
            Texture2D transparent = null;
            var previous = RenderTexture.active;
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.gray;
                camera.orthographic = true;
                camera.orthographicSize = 1;
                camera.nearClipPlane = .1f;
                camera.farClipPlane = 10;
                camera.cullingMask = 1 << 31;
                camera.targetTexture = target;
                quad.layer = 31;
                quad.transform.position = Vector3.forward;
                quad.GetComponent<Renderer>().sharedMaterial = material;
                material.SetFloat("_NativeCull", (float)CullMode.Off);
                material.SetFloat("_NativeZTest", (float)CompareFunction.Always);
                material.SetFloat("_NativeAlphaTest", 0);
                material.SetFloat("_NativeStencilCompare", (float)CompareFunction.Always);
                material.SetFloat("_NativeStencilReadMask", 255);
                material.SetFloat("_NativeStencilWriteMask", 255);
                material.SetFloat("_NativeStencilPass", (float)StencilOp.Replace);
                foreach (var reference in new[] { 0, 1, 2, 128, 255 })
                {
                    material.SetFloat("_NativeStencilRef", reference);
                    camera.Render();
                    var photo = ReadPixels(target);
                    var mask = LovePlusPhotographyStencilCapture.ReadMask(target);
                    Need(mask[(32 * 64 + 32) * 4] == (reference == 0 ? 255 : 0), "Actual stencil reference was not exported.");
                    Need(mask[(4 * 64 + 4) * 4] == 255, "Clear stencil became foreground.");
                    Need(mask.SequenceEqual(LovePlusPhotographyStencilCapture.ReadMask(target)), "Reading the mask changed stencil.");
                    Need(photo.SequenceEqual(ReadPixels(target)), "Reading the mask changed the color photograph.");
                }
                material.SetFloat("_NativeColorMask", 0);
                material.SetFloat("_NativeZWrite", 0);
                camera.Render();
                Need(LovePlusPhotographyStencilCapture.ReadMask(target)[(32 * 64 + 32) * 4] == 0,
                    "Mask was inferred from color or depth writes instead of stencil.");
                transparent = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                transparent.SetPixel(0, 0, Color.clear); transparent.Apply();
                material.mainTexture = transparent;
                material.SetFloat("_NativeAlphaTest", 1);
                material.SetFloat("_NativeAlphaFunction", 6); //PICA Greater
                material.SetFloat("_NativeAlphaReference", 128);
                camera.Render();
                Need(LovePlusPhotographyStencilCapture.ReadMask(target).Where((_, i) => i % 4 == 0).All(value => value == 255),
                    "A fragment rejected by the actual native alpha test wrote mask pixels.");
                Debug.Log("LOVEPLUS_PHOTOGRAPHY_STENCIL_CAPTURE_PASS: actual material refs0/1/2/128/255, alpha rejection, color/depth independence, repeat read and photograph preservation.");
            }
            finally
            {
                RenderTexture.active = previous;
                cameraObject.GetComponent<Camera>().targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(quad);
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(material);
                if (transparent != null) UnityEngine.Object.DestroyImmediate(transparent);
            }
        }

        public static void RunFilterOpaqueAlphaRegressionFromCommandLine()
        {
            const int width = 32;
            const int height = 32;
            var filters = new[] { 2, 3, 4, 5, 14, 15, 16, 17 };
            var mask = new byte[width * height * 4];
            for (var i = 0; i < mask.Length; i += 4) mask[i] = mask[i + 1] = mask[i + 2] = mask[i + 3] = 255;

            foreach (var filter in filters)
            {
                var state = new Scenario.ScenarioGameState();
                Scenario.LovePlusCameraWork.InitializeNewPlayer(state);
                var work = new Scenario.LovePlusCameraWork(state);
                work.ApplyOriginalSelection(2, filter);
                Scenario.LovePlusLoverSharedStock.InitializeNewPlayer(state);
                var stock = new Scenario.LovePlusLoverSharedStock(state, Scenario.LovePlusLoverItemInventory.CreateNew());
                stock.Acquire(0, filter, new DateTime(2012, 7, 15));
                var session = new Scenario.LovePlusPhotographySession(state, stock);
                session.BindPoseOwners(_ => 2u, () => 201, _ => 0, false);
                session.Create();
                session.Prepare2D(0, 60);

                // Left half simulates framebuffer skin pixels whose native TEV face mask wrote alpha=0;
                // right half has identical RGB with alpha=255.
                var splitAlpha = new byte[width * height * 4];
                var allOpaque = new byte[width * height * 4];
                for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var offset = (y * width + x) * 4;
                    splitAlpha[offset] = allOpaque[offset] = 220;
                    splitAlpha[offset + 1] = allOpaque[offset + 1] = 195;
                    splitAlpha[offset + 2] = allOpaque[offset + 2] = 180;
                    splitAlpha[offset + 3] = x < width / 2 ? (byte)0 : (byte)255;
                    allOpaque[offset + 3] = 255;
                }

                // Prove the raw filter kernel itself skips alpha=0 (preserving 3DS 512x256 padding semantics),
                // which is why the capture seam must apply 1daa58 opaque-crop alpha before filtering.
                var rawSplit = session.FilterCapturedPixels((byte[])splitAlpha.Clone(), width, height,
                    session.RequiresSceneMask ? mask : null);
                var rawLeft = rawSplit[(16 * width + 4) * 4];
                var rawRight = rawSplit[(16 * width + 24) * 4];
                Need(rawLeft != rawRight,
                    $"Expected raw filter {filter} to distinguish alpha=0 padding from alpha=255 pixels (got {rawLeft} vs {rawRight}).");

                var expected = session.FilterCapturedPixels((byte[])allOpaque.Clone(), width, height,
                    session.RequiresSceneMask ? mask : null);
                var actual = LovePlusDemoBootstrap.ApplyCapturedFilter(session, splitAlpha, width, height,
                    session.RequiresSceneMask ? mask : null);
                Need(actual.SequenceEqual(expected),
                    $"Filter {filter} produced a luminance seam on alpha=0 skin pixels after ApplyCapturedFilter.");
                for (var a = 3; a < actual.Length; a += 4)
                    Need(actual[a] == 255, $"Filter {filter} left non-opaque output alpha {actual[a]}.");
            }
            Debug.Log("LOVEPLUS_PHOTOGRAPHY_FILTER_ALPHA_PASS: filters=2,3,4,5,14,15,16,17");
        }
        private static byte[] ReadPixels(RenderTexture target)
        {
            var previous = RenderTexture.active;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false, true);
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply(false, false);
                return pixels.GetRawTextureData<byte>().ToArray();
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(pixels); }
        }
        private static void Need(bool condition, string error)
        { if (!condition) throw new InvalidOperationException(error); }
    }
}
