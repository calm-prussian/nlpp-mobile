using System;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace LovePlus.Demo
{
    //17bc40 reads Framebuffer+14 (D24S8), not the color image. After
    //1db02c swizzles its bytes,1d5564's red byte is precisely stencil.
    //Export the actual material-written stencil; never infer it from RGB,
    //photo alpha, object names, or a replacement character silhouette.
    public static class LovePlusPhotographyStencilCapture
    {
        public static RenderTexture CreateTarget(int width, int height)
        {
            var depth = GraphicsFormat.D24_UNorm_S8_UInt;
            if (!SystemInfo.IsFormatSupported(depth, FormatUsage.Render))
                depth = GraphicsFormat.D32_SFloat_S8_UInt;
            if (!SystemInfo.IsFormatSupported(depth, FormatUsage.Render))
                throw new NotSupportedException("当前设备不支持摄影模板缓冲。");
            var descriptor = new RenderTextureDescriptor(width, height, RenderTextureFormat.ARGB32, 0)
            {
                depthStencilFormat = depth,
                msaaSamples = 1
            };
            return RenderTexture.GetTemporary(descriptor);
        }

        public static byte[] ReadMask(RenderTexture photograph)
        {
            if (photograph == null || !photograph.IsCreated())
                throw new ArgumentException("Photography target is unavailable.", nameof(photograph));
            if (photograph.depthStencilFormat != GraphicsFormat.D24_UNorm_S8_UInt &&
                photograph.depthStencilFormat != GraphicsFormat.D32_SFloat_S8_UInt)
                throw new InvalidOperationException("Photography target has no verified stencil attachment.");
            var shader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyStencilMask");
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("摄影模板读取着色器不可用。");
            var material = new Material(shader);
            var target = RenderTexture.GetTemporary(photograph.width, photograph.height, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Texture2D pixels = null;
            var previous = RenderTexture.active;
            var matrixPushed = false;
            try
            {
                Graphics.SetRenderTarget(target.colorBuffer, photograph.depthBuffer);
                GL.Clear(false, true, Color.white);
                GL.PushMatrix(); matrixPushed = true;
                GL.LoadOrtho();
                if (!material.SetPass(0)) throw new InvalidOperationException("摄影模板读取通道不可用。");
                GL.Begin(GL.QUADS);
                GL.Vertex3(0, 0, 0); GL.Vertex3(1, 0, 0);
                GL.Vertex3(1, 1, 0); GL.Vertex3(0, 1, 0);
                GL.End();
                GL.PopMatrix(); matrixPushed = false;
                pixels = new Texture2D(photograph.width, photograph.height, TextureFormat.RGBA32, false, true);
                pixels.ReadPixels(new Rect(0, 0, photograph.width, photograph.height), 0, 0);
                pixels.Apply(false, false);
                return pixels.GetRawTextureData<byte>().ToArray();
            }
            finally
            {
                if (matrixPushed) GL.PopMatrix();
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(material);
            }
        }
    }
}
