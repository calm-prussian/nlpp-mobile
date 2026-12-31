using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private static void ForceOpaqueAlphaInPlace(byte[] rgba)
        {
            if (rgba == null) return;
            for (var alpha = 3; alpha < rgba.Length; alpha += 4) rgba[alpha] = byte.MaxValue;
        }

        public static byte[] ApplyCapturedFilter(
            Scenario.LovePlusPhotographySession owner,
            byte[] capturedRgba,
            int width,
            int height,
            byte[] mask)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            // Original 1daa58 writes opaque alpha (0xFF) for every pixel inside
            // the photo crop before 178738 runs any camera filter. Face overlay
            // materials output their native TEV mask into framebuffer alpha
            // (0 on parts of the skin); forcing opaque alpha first prevents
            // 1d6c50 (AdjustExposure) and 1d6074 (Exposure) from treating skin
            // pixels as out-of-crop padding and creating a sharp face boundary.
            ForceOpaqueAlphaInPlace(capturedRgba);
            var filtered = owner.FilterCapturedPixels(capturedRgba, width, height, mask);
            ForceOpaqueAlphaInPlace(filtered);
            return filtered;
        }

        private static byte[] EncodeCapturedPhotographPng(
            byte[] rawRgba,
            GraphicsFormat format,
            int width,
            int height,
            bool alphaAlreadyOpaque)
        {
            if (!alphaAlreadyOpaque) ForceOpaqueAlphaInPlace(rawRgba);
            return ImageConversion.EncodeArrayToPNG(rawRgba, format, (uint)width, (uint)height);
        }

        private static Texture2D CreateCpuDownsampledPreviewTexture(byte[] rgba, int width, int height)
        {
            var thumbW = Mathf.Clamp(width / 8, 64, 192);
            var thumbH = Mathf.Max(64, Mathf.RoundToInt(thumbW * ((float)height / width)));
            var thumb = new Texture2D(thumbW, thumbH, TextureFormat.RGBA32, false);
            var dst = thumb.GetRawTextureData<byte>();
            for (var y = 0; y < thumbH; y++)
            {
                var srcY = Math.Min(height - 1, (y * height) / thumbH);
                var srcRow = srcY * width * 4;
                var dstRow = y * thumbW * 4;
                for (var x = 0; x < thumbW; x++)
                {
                    var srcIdx = srcRow + Math.Min(width - 1, (x * width) / thumbW) * 4;
                    var dstIdx = dstRow + x * 4;
                    dst[dstIdx] = rgba[srcIdx];
                    dst[dstIdx + 1] = rgba[srcIdx + 1];
                    dst[dstIdx + 2] = rgba[srcIdx + 2];
                    dst[dstIdx + 3] = byte.MaxValue;
                }
            }
            thumb.Apply(false, makeNoLongerReadable: true);
            return thumb;
        }

        private static Texture2D CreateGpuDownsampledPreviewTexture(RenderTexture source, int width, int height)
        {
            var thumbW = Mathf.Clamp(width / 8, 64, 192);
            var thumbH = Mathf.Max(64, Mathf.RoundToInt(thumbW * ((float)height / width)));
            var thumbTarget = RenderTexture.GetTemporary(thumbW, thumbH, 0, RenderTextureFormat.ARGB32);
            Texture2D thumb = null;
            try
            {
                Graphics.Blit(source, thumbTarget);
                RenderTexture.active = thumbTarget;
                thumb = new Texture2D(thumbW, thumbH, TextureFormat.RGBA32, false);
                thumb.ReadPixels(new Rect(0, 0, thumbW, thumbH), 0, 0);
                var dst = thumb.GetRawTextureData<byte>();
                for (var alpha = 3; alpha < dst.Length; alpha += 4) dst[alpha] = byte.MaxValue;
                thumb.Apply(false, makeNoLongerReadable: true);
                var result = thumb;
                thumb = null;
                return result;
            }
            finally
            {
                if (thumb != null) Destroy(thumb);
                RenderTexture.ReleaseTemporary(thumbTarget);
            }
        }

        private byte[] RenderLoverPhotograph(out int width, out int height)
        {
            var raw = CaptureLoverPhotographRaw(out width, out height, out var format, retainPreviewTexture: false, out _);
            return ImageConversion.EncodeArrayToPNG(raw, format, (uint)width, (uint)height);
        }

        private byte[] CaptureLoverPhotographRaw(
            out int width,
            out int height,
            out GraphicsFormat graphicsFormat,
            bool retainPreviewTexture,
            out Texture2D previewTexture) =>
            CaptureLoverPhotographRaw(out width, out height, out graphicsFormat, retainPreviewTexture, out previewTexture,
                deferOpaqueAlphaFixup: false, out _);

        private byte[] CaptureLoverPhotographRaw(
            out int width,
            out int height,
            out GraphicsFormat graphicsFormat,
            bool retainPreviewTexture,
            out Texture2D previewTexture,
            bool deferOpaqueAlphaFixup,
            out bool alphaAlreadyOpaque)
        {
            // The original CPU kernels operate on four-pixel blocks. Preserve
            // the HD output while keeping complete blocks at every screen size.
            var camera = worldCamera != null ? worldCamera : throw new InvalidOperationException("Photography camera is unavailable.");
            var owner = loverPhotography ?? throw new InvalidOperationException("Photography owner is unavailable.");
            var preview = loverPhotographyPreview;
            width = Math.Max(16, camera.pixelWidth & ~3);
            height = Math.Max(16, camera.pixelHeight & ~3);
            previewTexture = null;
            alphaAlreadyOpaque = false;
            RenderTexture target = null;
            LovePlusPhotographyPreview capture = null;
            Texture2D pixels = null;
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            var revealSpecialProps = owner.PrepareMatchedStoryFrame;
            preview?.Suspend(true);
            if (revealSpecialProps) scenarioFashionSession?.SetSpecialPhotographyPropsVisible(true);
            try
            {
                target = LovePlusPhotographyStencilCapture.CreateTarget(width, height);
                camera.targetTexture = target;
                // Use the same single camera render, logical color resolve,
                // scene9 depth/stencil and outline submission as the live view.
                // Separate color/depth camera renders can select a different
                // intermediate HDR/resolve path even for an unchanged actor.
                capture = new LovePlusPhotographyPreview(camera, CaptureLoverPhotographyFrameSource(),
                    useViewportOutline: true,
                    enableOutline: gameSettings?.EnableCharacterOutline != false);
                capture.RenderFrame();
                var mask = owner.RequiresSceneMask ? LovePlusPhotographyStencilCapture.ReadMask(target) : null;
                RenderTexture.active = target;
                pixels = new Texture2D(width, height, TextureFormat.RGBA32, false);
                graphicsFormat = pixels.graphicsFormat;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                byte[] rawBytes;
                if (owner.CapturedFilterItem >= 0)
                {
                    rawBytes = ApplyCapturedFilter(
                        owner, pixels.GetRawTextureData<byte>().ToArray(), width, height, mask);
                    alphaAlreadyOpaque = true;
                    if (retainPreviewTexture)
                        previewTexture = CreateCpuDownsampledPreviewTexture(rawBytes, width, height);
                }
                else
                {
                    // Original 1daa58 writes opaque alpha inside the photo crop.
                    // Scene blending alpha can be zero on correctly rendered skin.
                    rawBytes = pixels.GetRawTextureData<byte>().ToArray();
                    if (!deferOpaqueAlphaFixup)
                    {
                        ForceOpaqueAlphaInPlace(rawBytes);
                        alphaAlreadyOpaque = true;
                    }
                    if (retainPreviewTexture)
                        previewTexture = CreateGpuDownsampledPreviewTexture(target, width, height);
                }
                return rawBytes;
            }
            finally
            {
                if (revealSpecialProps) scenarioFashionSession?.SetSpecialPhotographyPropsVisible(false);
                capture?.Dispose();
                preview?.Suspend(false);
                // Camera.Render can run callbacks which retire this page. Only
                // release the preview and camera captured by this invocation.
                if (camera != null) camera.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                if (target != null) RenderTexture.ReleaseTemporary(target);
                if (pixels != null) Destroy(pixels);
            }
        }
    }
}
