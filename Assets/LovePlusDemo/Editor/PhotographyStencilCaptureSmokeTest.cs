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
