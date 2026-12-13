using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace LovePlus.Demo
{
    // Cmd39 only. The input is the actual original scene submission's depth
    // surface after its own clear/draw sequence, not arbitrary world depth.
    public static class LovePlusPhotographyNativeOutline
    {
        public enum DepthEncoding { NativeNormalizedDepth, PackedD24S8Rgba }

        public static int AlphaByte(int g0, int g1, int g2, int threshold = 76, int opacity = 114)
        {
            if ((uint)g0 > 255 || (uint)g1 > 255 || (uint)g2 > 255 ||
                (uint)threshold > 255 || (uint)opacity > 255) throw new ArgumentOutOfRangeException();
            var px = Math.Min(255, Math.Max(0, g1 - g0) * 4);
            var py = Math.Min(255, Math.Max(0, g2 - g0) * 4);
            var nx = Math.Min(255, Math.Max(0, g0 - g1) * 4);
            var ny = Math.Min(255, Math.Max(0, g0 - g2) * 4);
            var axes = Math.Min(255, (px + nx) * 4) + Math.Min(255, (py + ny) * 4);
            var result = Math.Max(0, Math.Min(255, axes * 2) - threshold);
            return (int)Math.Floor(result * opacity / 255.0 + .5);
        }

        public static void Apply(RenderTexture photograph, Texture sceneDepth, DepthEncoding encoding,
            Vector2Int originalFramebufferExtent, Vector2Int originalVisibleExtent, Shader shader,
            float width = 1f, float threshold = .3f, byte opacity = 114)
        {
            if (photograph == null || !photograph.IsCreated() || sceneDepth == null || shader == null || !shader.isSupported)
                throw new InvalidOperationException("Original photography outline inputs are unavailable.");
            if (photograph.depthStencilFormat != GraphicsFormat.D24_UNorm_S8_UInt &&
                photograph.depthStencilFormat != GraphicsFormat.D32_SFloat_S8_UInt)
                throw new InvalidOperationException("Photography output has no stencil attachment.");
            var textureExtent = new Vector2Int(originalFramebufferExtent.x, Mathf.NextPowerOfTwo(originalFramebufferExtent.y));
            if (textureExtent.x <= 0 || (textureExtent.x & (textureExtent.x - 1)) != 0 ||
                originalVisibleExtent.x <= 0 || originalVisibleExtent.y <= 0 ||
                originalVisibleExtent.x > originalFramebufferExtent.x || originalVisibleExtent.y > originalFramebufferExtent.y ||
                sceneDepth.width != textureExtent.x || sceneDepth.height != textureExtent.y)
                throw new InvalidOperationException("Depth surface does not match the original padded framebuffer extent.");
            if (sceneDepth == photograph)
                throw new InvalidOperationException("The sampled depth surface must be distinct from the color/stencil destination.");
            if (float.IsNaN(width) || float.IsInfinity(width) || float.IsNaN(threshold) || float.IsInfinity(threshold))
                throw new ArgumentException("Nonfinite original outline parameters.");
            using var submission = new Submission(sceneDepth, encoding, textureExtent,
                originalVisibleExtent, shader, width, threshold, opacity);
            var previous = RenderTexture.active;
            try
            {
                Graphics.SetRenderTarget(photograph);
                if (!submission.Material.SetPass(0)) throw new InvalidOperationException("Original outline shader could not bind.");
                Graphics.DrawMeshNow(submission.Mesh, Matrix4x4.identity);
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        // Persistent GPU resources for live rendering; also used by the shutter
        // path so native texel spacing and the quad cannot drift between them.
        public sealed class Submission : IDisposable
        {
            internal readonly Material Material;
            internal readonly Mesh Mesh;

            public Submission(Texture sceneDepth, DepthEncoding encoding, Vector2Int textureExtent,
                Vector2Int originalVisibleExtent, Shader shader, float width = 1f, float threshold = .3f, byte opacity = 114)
            {
                if (sceneDepth == null || shader == null || !shader.isSupported)
                    throw new ArgumentException("Native outline submission inputs are unavailable.");
                if (sceneDepth.width != textureExtent.x || sceneDepth.height != textureExtent.y)
                    throw new ArgumentException("Native outline depth extent differs.");
                var material = new Material(shader);
                var mesh = new Mesh { name = "Original cmd39 quad" };
                var x = originalVisibleExtent.x; var y = originalVisibleExtent.y;
                var px = textureExtent.x - x; var py = textureExtent.y - y;
                mesh.vertices = new[] { new Vector3(-.5f, y + .03125f - .5f, 0),
                    new Vector3(x + .03125f - .5f, y + .03125f - .5f, 0),
                    new Vector3(-.5f, -.5f, 0), new Vector3(x + .03125f - .5f, -.5f, 0) };
                mesh.uv = new[] { new Vector2(px, y + .03125f + py), new Vector2(x + .03125f + px, y + .03125f + py),
                    new Vector2(px, py), new Vector2(x + .03125f + px, py) };
                mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
                material.SetTexture("_NativeDepth", sceneDepth);
                material.SetVector("_NativeTextureExtent", new Vector4(textureExtent.x, textureExtent.y, 0, 0));
                material.SetVector("_NativeVisibleExtent", new Vector4(x, y, 0, 0));
                material.SetFloat("_NativeOutlineRadius", width - .5f);
                material.SetFloat("_NativeThresholdByte", unchecked((byte)(uint)(threshold * 255f)));
                material.SetFloat("_NativeOpacityByte", opacity);
                material.SetFloat("_NativePackedD24S8", encoding == DepthEncoding.PackedD24S8Rgba ? 1 : 0);

                Material = material;
                Mesh = mesh;
            }

            public void Enqueue(CommandBuffer commands, bool renderTexture)
            {
                Material.SetFloat("_NativeBackbuffer", renderTexture ? 0 : 1);
                commands.DrawMesh(Mesh, Matrix4x4.identity, Material, 0, 0);
            }

            public void Dispose()
            {
                UnityEngine.Object.DestroyImmediate(Mesh);
                UnityEngine.Object.DestroyImmediate(Material);
            }
        }
    }
}
