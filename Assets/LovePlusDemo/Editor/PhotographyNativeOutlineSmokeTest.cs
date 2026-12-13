using System;
using System.Linq;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class PhotographyNativeOutlineSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var shader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyNativeOutline");
            if (shader == null) throw new InvalidOperationException("Native outline shader was not imported.");
            var target = LovePlusPhotographyStencilCapture.CreateTarget(32, 48);
            var depth = new Texture2D(64, 64, TextureFormat.RGBA32, false, true);
            var old = RenderTexture.active;
            try
            {
                depth.filterMode = FilterMode.Bilinear; // Shader explicitly samples exact texel centres.
                depth.wrapMode = TextureWrapMode.Clamp; // Shader explicitly performs original Repeat.
                foreach (var difference in new[] { 0, 1, 2, 3, 4, 8, 32, 127 })
                {
                    var pixels = new Color32[64 * 64];
                    for (var y = 0; y < 64; ++y)
                    for (var x = 0; x < 64; ++x)
                        pixels[y * 64 + x] = new Color32(0, (byte)(128 + (x >= 48 ? difference : 0)), 0, 0);
                    depth.SetPixels32(pixels); depth.Apply(false, false);
                    Graphics.SetRenderTarget(target);
                    GL.Clear(true, true, Color.white);
                    LovePlusPhotographyNativeOutline.Apply(target, depth,
                        LovePlusPhotographyNativeOutline.DepthEncoding.PackedD24S8Rgba,
                        new Vector2Int(64, 48), new Vector2Int(32, 48), shader);
                    var mask = LovePlusPhotographyStencilCapture.ReadMask(target);
                    var expectedAlpha = LovePlusPhotographyNativeOutline.AlphaByte(128, 128 + difference, 128);
                    Need(mask[(20 * 32 + 15) * 4] == (expectedAlpha == 0 ? 255 : 0), "Original three-sample gradient/alpha stencil differs.");
                    Need(mask[(20 * 32 + 10) * 4] == 255, "Uniform depth was turned into a silhouette mask.");
                    Need(mask[(20 * 32 + 31) * 4] == (expectedAlpha == 0 ? 255 : 0), "Original padded-surface Repeat boundary differs.");
                    var photo = Read(target);
                    Need(photo[20 * 32 + 15].r == 255 || expectedAlpha != 0, "Rejected alpha darkened the photograph.");
                    Need(photo[20 * 32 + 15].r < 255 || expectedAlpha == 0, "Accepted original outline did not darken the photograph.");
                    Need(mask.SequenceEqual(LovePlusPhotographyStencilCapture.ReadMask(target)), "Outline mask read mutated stencil.");
                }
                Debug.Log("LOVEPLUS_PHOTOGRAPHY_NATIVE_OUTLINE_PASS: actual GPU three-point D24-high-byte gradients, alpha threshold, color/stencil, Repeat boundary; synthetic depth input, NOT production scene9 capture.");
            }
            finally
            {
                RenderTexture.active = old;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(depth);
            }
        }
        private static Color32[] Read(RenderTexture target)
        {
            var old = RenderTexture.active;
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false, true);
            try
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                return pixels.GetPixels32();
            }
            finally { RenderTexture.active = old; UnityEngine.Object.DestroyImmediate(pixels); }
        }
        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
