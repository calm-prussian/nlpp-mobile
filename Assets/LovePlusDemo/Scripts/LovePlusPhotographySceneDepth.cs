using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo
{
    // Replays ONLY the explicit, ordered scene9 owner submissions. It deliberately
    // does not discover all camera/world renderers or infer ownership from names.
    public static class LovePlusPhotographySceneDepth
    {
        public readonly struct Draw
        {
            public readonly Renderer Renderer;
            public readonly int Submesh;
            public readonly Material Material;
            public readonly Shader DepthVariant;
            public Draw(Renderer renderer, int submesh, Material material, Shader depthVariant)
            {
                Renderer = renderer; Submesh = submesh; Material = material; DepthVariant = depthVariant;
            }
        }

        public readonly struct Pass
        {
            public readonly Vector4 EyePlane, ClipZPlane;
            public readonly float Near, Far, Scale, Offset;
            // 6a7738 -> cmd3a -> 126f5c. The SDK truncates float32's low
            // seven mantissa bits when encoding its negative reciprocal as f24.
            public static Pass Perspective(Vector4 eyePlane, float near, float far, float depthOffset)
            {
                var coefficient = -far / (far - near);
                var clipZPlane = eyePlane * coefficient;
                clipZPlane.w += near * far / (far - near);
                var bits = BitConverter.SingleToInt32Bits(-1f / far);
                var scale = BitConverter.Int32BitsToSingle(bits & ~127);
                return new Pass(eyePlane, clipZPlane, near, far, scale, depthOffset);
            }

            public Pass(Vector4 eyePlane, Vector4 clipZPlane, float near, float far, float scale, float offset)
            {
                if (!(near > 0 && far > near && scale < 0) || float.IsInfinity(scale) || float.IsNaN(offset))
                    throw new ArgumentException("Original scene9 camera/pass depth inputs are unavailable.");
                EyePlane = eyePlane; ClipZPlane = clipZPlane; Near = near; Far = far; Scale = scale; Offset = offset;
            }
        }

        // Scene8/background color has already been drawn. Original scene9
        // clears depth/stencil, retains color, then draws its own ordered owners.
        public static void RenderScene9Color(Camera camera, IReadOnlyList<Draw> orderedDraws,
            Pass pass, RenderTexture photograph)
        {
            if (photograph == null || !photograph.IsCreated())
                throw new ArgumentException("Photography color target is unavailable.");
            Submit(camera, orderedDraws, pass, photograph,
                new Rect(0, 0, photograph.width, photograph.height), false);
        }

        // Caller owns the returned temporary and must ReleaseTemporary it.
        public static RenderTexture CaptureScene9(Camera camera, IReadOnlyList<Draw> orderedDraws, Pass pass,
            Vector2Int framebufferExtent, Vector2Int visibleExtent, Shader attachmentCopy)
        {
            if (attachmentCopy == null || !attachmentCopy.isSupported)
                throw new ArgumentException("Scene9 depth copy shader is unavailable.");
            var width = framebufferExtent.x; var height = Mathf.NextPowerOfTwo(framebufferExtent.y);
            if (width <= 0 || (width & (width - 1)) != 0 || visibleExtent.x <= 0 || visibleExtent.y <= 0 ||
                visibleExtent.x > width || visibleExtent.y > framebufferExtent.y)
                throw new ArgumentException("Original framebuffer extent is invalid.");
            var depth = LovePlusPhotographyStencilCapture.CreateTarget(width, height);
            var result = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
            var copy = new Material(attachmentCopy);
            var previous = RenderTexture.active;
            var succeeded = false;
            try
            {
                Submit(camera, orderedDraws, pass, depth,
                    new Rect(width - visibleExtent.x, height - visibleExtent.y, visibleExtent.x, visibleExtent.y), true);
                copy.SetTexture("_NativeDepthAttachment", depth, RenderTextureSubElement.Depth);
                Graphics.Blit(null, result, copy, 0);
                succeeded = true;
                return result;
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(copy);
                RenderTexture.ReleaseTemporary(depth);
                if (!succeeded) RenderTexture.ReleaseTemporary(result);
            }
        }

        private static void Submit(Camera camera, IReadOnlyList<Draw> orderedDraws, Pass pass,
            RenderTexture target, Rect viewport, bool captureDepth)
        {
            if (camera == null || orderedDraws == null)
                throw new ArgumentException("Actual scene9 submissions are unavailable.");
            var commands = new CommandBuffer { name = "Original scene9 owner submissions" };
            var materials = new List<Material>();
            var previous = RenderTexture.active;
            try
            {
                // A camera may resolve an intermediate color buffer after this
                // event. Submit color to that logical target, otherwise its
                // resolve overwrites our directly written photograph. The
                // depth-only pass must write the explicit attachment read below.
                if (captureDepth) commands.SetRenderTarget(target);
                else commands.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                // Unity translates logical far depth for reversed-Z backends.
                commands.ClearRenderTarget(true, captureDepth, Color.clear, 1);
                commands.SetViewport(viewport);
                commands.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
                foreach (var draw in orderedDraws)
                {
                    if (draw.Renderer == null || draw.Material == null || draw.DepthVariant == null || !draw.DepthVariant.isSupported || draw.Submesh < 0)
                        throw new InvalidOperationException("Incomplete actual scene9 draw record.");
                    if (!draw.Renderer.enabled || !draw.Renderer.gameObject.activeInHierarchy)
                        throw new InvalidOperationException("Scene9 list contains a draw rejected by its visible owner.");
                    if (!draw.Material.HasProperty("_NativeZWrite") || !draw.Material.HasProperty("_NativeAlphaTest"))
                        throw new InvalidOperationException("Scene9 material has no verified native render state.");
                    var material = LovePlusPhotographyMaterialCopy.Clone(draw.Material, draw.DepthVariant);
                    materials.Add(material);
                    material.SetVector("_PhotoNativeEyePlane", pass.EyePlane);
                    material.SetVector("_PhotoNativeClipZPlane", pass.ClipZPlane);
                    material.SetVector("_PhotoNativeRange", new Vector4(pass.Near, pass.Far, 0, 0));
                    material.SetFloat("_PhotoNativeDepthScale", pass.Scale);
                    material.SetFloat("_PhotoNativeDepthOffset", pass.Offset);
                    commands.DrawRenderer(draw.Renderer, material, draw.Submesh, 0);
                }
                var oldTarget = camera.targetTexture;
                var oldMask = camera.cullingMask;
                var oldClear = camera.clearFlags;
                // A real camera render supplies the built-in per-camera state
                // absent from standalone ExecuteCommandBuffer submissions.
                camera.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, commands);
                try
                {
                    camera.targetTexture = target;
                    camera.cullingMask = 0;
                    camera.clearFlags = CameraClearFlags.Nothing;
                    camera.Render();
                }
                finally
                {
                    camera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, commands);
                    camera.targetTexture = oldTarget;
                    camera.cullingMask = oldMask;
                    camera.clearFlags = oldClear;
                }
            }
            finally
            {
                RenderTexture.active = previous;
                commands.Release();
                foreach (var material in materials) UnityEngine.Object.DestroyImmediate(material);
            }
        }
    }
}
