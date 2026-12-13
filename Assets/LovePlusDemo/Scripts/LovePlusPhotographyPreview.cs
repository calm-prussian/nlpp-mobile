using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo
{
    // 6a70cc selects the same Layer+1a8 camera for scenes8/9, then clears
    // scene9 depth (flags0x80002242). Keep this separation in live view too.
    public sealed class LovePlusPhotographyPreview : IDisposable
    {
        public readonly struct Frame
        {
            public readonly IReadOnlyList<LovePlusPhotographySceneDepth.Draw> Draws;
            public readonly LovePlusPhotographySceneDepth.Pass Pass;
            public readonly IReadOnlyList<Renderer> ForegroundRenderers;
            public Frame(IReadOnlyList<LovePlusPhotographySceneDepth.Draw> draws,
                LovePlusPhotographySceneDepth.Pass pass,
                IReadOnlyList<Renderer> foregroundRenderers = null)
            {
                Draws = draws;
                Pass = pass;
                ForegroundRenderers = foregroundRenderers;
            }
        }

        public const int DefaultLiveViewportOutlineMaxLongEdge = 960;
        private static readonly int PhotoNativeEyePlaneId = Shader.PropertyToID("_PhotoNativeEyePlane");
        private static readonly int PhotoNativeClipZPlaneId = Shader.PropertyToID("_PhotoNativeClipZPlane");
        private static readonly int PhotoNativeRangeId = Shader.PropertyToID("_PhotoNativeRange");
        private static readonly int PhotoNativeDepthScaleId = Shader.PropertyToID("_PhotoNativeDepthScale");
        private static readonly int PhotoNativeDepthOffsetId = Shader.PropertyToID("_PhotoNativeDepthOffset");
        private static readonly int NativeCharacterClipRangeId = Shader.PropertyToID("_NativeCharacterClipRange");
        private static readonly int NativeDepthAttachmentId = Shader.PropertyToID("_NativeDepthAttachment");

        private readonly Camera camera;
        private readonly Func<Frame> readFrame;
        private readonly Action<Exception> reportFailure;
        private readonly bool useViewportOutline;
        private readonly int maxViewportOutlineLongEdge;
        private readonly CommandBuffer commands = new CommandBuffer { name = "Photography live scene9" };
        private readonly Dictionary<Material, Material> materials = new Dictionary<Material, Material>();
        private readonly Dictionary<Material, Material> foregroundMaterials = new Dictionary<Material, Material>();
        private readonly Dictionary<Renderer, bool> hidden = new Dictionary<Renderer, bool>();
        private RenderTexture nativeScene, nativeDepth;
        private Vector2Int outlineVisibleExtent;
        private Material depthCopy;
        private LovePlusPhotographyNativeOutline.Submission outline;
        private bool attached;
        private bool suspended;
        private bool disposed;
        private bool renderingFrame, framePrepared;
        private Exception frameFailure;
        public LovePlusPhotographyPreview(Camera camera, Func<Frame> readFrame, Action<Exception> reportFailure = null,
            bool useViewportOutline = false, int maxViewportOutlineLongEdge = 0)
        {
            this.camera = camera != null ? camera : throw new ArgumentNullException(nameof(camera));
            this.readFrame = readFrame ?? throw new ArgumentNullException(nameof(readFrame));
            this.reportFailure = reportFailure;
            this.useViewportOutline = useViewportOutline;
            this.maxViewportOutlineLongEdge = maxViewportOutlineLongEdge > 0 ? maxViewportOutlineLongEdge : 0;
            Camera.onPreCull += BeforeRender;
            Camera.onPostRender += AfterRender;
        }

        public void Suspend(bool value)
        {
            suspended = value;
            if (value) RestoreFrame();
        }

        public void RenderFrame()
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusPhotographyPreview));
            if (suspended || renderingFrame) throw new InvalidOperationException("Photography frame is unavailable.");
            framePrepared = false;
            frameFailure = null;
            renderingFrame = true;
            try
            {
                camera.Render();
                // Native camera event boundaries may consume a managed error.
                // A shutter must never publish a background-only success frame.
                if (frameFailure != null) ExceptionDispatchInfo.Capture(frameFailure).Throw();
                if (!framePrepared) throw new InvalidOperationException("Photography frame was not submitted.");
            }
            finally { renderingFrame = false; }
        }

        private void BeforeRender(Camera rendering)
        {
            if (rendering != camera || suspended || disposed) return;
            framePrepared = false;
            frameFailure = null;
            try
            {
                RestoreFrame();
                var frame = readFrame();
                commands.Clear();
                var viewport = camera.targetTexture != null
                    ? new Rect(0, 0, camera.targetTexture.width, camera.targetTexture.height)
                    : camera.pixelRect;
                EnsureOutline(viewport);
                foreach (var draw in frame.Draws)
                {
                    if (draw.Renderer == null || draw.Material == null || draw.DepthVariant == null)
                        throw new InvalidOperationException("Live scene9 draw owner is unavailable.");
                    if (!materials.TryGetValue(draw.Material, out var material))
                    {
                        material = LovePlusPhotographyMaterialCopy.Clone(draw.Material, draw.DepthVariant);
                        materials.Add(draw.Material, material);
                    }
                    else LovePlusPhotographyMaterialCopy.Copy(draw.Material, material, draw.DepthVariant);
                    var pass = frame.Pass;
                    material.SetVector(PhotoNativeEyePlaneId, pass.EyePlane);
                    material.SetVector(PhotoNativeClipZPlaneId, pass.ClipZPlane);
                    material.SetVector(PhotoNativeRangeId, new Vector4(pass.Near, pass.Far, 0, 0));
                    material.SetFloat(PhotoNativeDepthScaleId, pass.Scale);
                    material.SetFloat(PhotoNativeDepthOffsetId, pass.Offset);
                    if (!hidden.ContainsKey(draw.Renderer)) hidden.Add(draw.Renderer, draw.Renderer.forceRenderingOff);
                }
                PrepareForegroundMaterials(frame);
                // Story photography samples scene9 at the output resolution.
                // Original-size paths keep the padded 256x512 depth surface.
                commands.SetRenderTarget(nativeScene);
                commands.ClearRenderTarget(true, true, Color.clear, 1);
                commands.SetViewport(new Rect(nativeScene.width - outlineVisibleExtent.x,
                    nativeScene.height - outlineVisibleExtent.y, outlineVisibleExtent.x, outlineVisibleExtent.y));
                EnqueueDraws(frame);
                EnqueueForegroundRenderers(frame);
                // A deferred Blit must bind the attachment at execution time;
                // Material.SetTexture's subresource is lost on this path.
                commands.SetGlobalTexture(NativeDepthAttachmentId, nativeScene, RenderTextureSubElement.Depth);
                commands.Blit(null, nativeDepth, depthCopy, 0);

                // Preserve scene8 color, replay scene9 with its separate depth,
                // and apply cmd0x39 before the Canvas renders its controls.
                commands.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                commands.SetViewport(viewport);
                commands.ClearRenderTarget(true, false, Color.clear, 1);
                EnqueueDraws(frame);
                EnqueueForegroundRenderers(frame);
                outline.Enqueue(commands, camera.targetTexture != null);
                foreach (var renderer in hidden.Keys) renderer.forceRenderingOff = true;
                camera.AddCommandBuffer(CameraEvent.AfterForwardAlpha, commands);
                attached = true;
                framePrepared = true;
            }
            catch (Exception error)
            {
                frameFailure = error;
                RestoreFrame();
                if (!renderingFrame)
                {
                    if (reportFailure == null) throw;
                    reportFailure(error);
                }
            }
        }

        private void EnqueueDraws(Frame frame)
        {
            commands.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
            foreach (var draw in frame.Draws)
                commands.DrawRenderer(draw.Renderer, materials[draw.Material], draw.Submesh, 0);
        }

        private void PrepareForegroundMaterials(Frame frame)
        {
            var foreground = frame.ForegroundRenderers;
            if (foreground == null || foreground.Count == 0) return;
            var pass = frame.Pass;
            var range = new Vector4(Mathf.Min(pass.Near, 5f), Mathf.Max(pass.Far, 2000f), 0, 0);
            for (var i = 0; i < foreground.Count; i++)
            {
                var renderer = foreground[i];
                if (renderer == null || !renderer.enabled || renderer.forceRenderingOff ||
                    !renderer.gameObject.activeInHierarchy ||
                    (camera.cullingMask & (1 << renderer.gameObject.layer)) == 0)
                    continue;
                if (!hidden.ContainsKey(renderer)) hidden.Add(renderer, renderer.forceRenderingOff);
                var shared = renderer.sharedMaterials;
                if (shared == null) continue;
                for (var submesh = 0; submesh < shared.Length; submesh++)
                {
                    var mat = shared[submesh];
                    if (mat == null || !LovePlusCharacterDrawSubmission.TryGetDepthShader(mat.shader, out var depthVariant))
                        continue;
                    if (!foregroundMaterials.TryGetValue(mat, out var cloned))
                    {
                        cloned = LovePlusPhotographyMaterialCopy.Clone(mat, depthVariant);
                        foregroundMaterials.Add(mat, cloned);
                    }
                    else LovePlusPhotographyMaterialCopy.Copy(mat, cloned, depthVariant);
                    cloned.SetVector(NativeCharacterClipRangeId, Vector4.zero);
                    cloned.SetVector(PhotoNativeEyePlaneId, pass.EyePlane);
                    cloned.SetVector(PhotoNativeClipZPlaneId, pass.ClipZPlane);
                    cloned.SetVector(PhotoNativeRangeId, range);
                    cloned.SetFloat(PhotoNativeDepthScaleId, pass.Scale);
                    cloned.SetFloat(PhotoNativeDepthOffsetId, pass.Offset);
                }
            }
        }

        private void EnqueueForegroundRenderers(Frame frame)
        {
            var foreground = frame.ForegroundRenderers;
            if (foreground == null || foreground.Count == 0) return;
            commands.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
            for (var i = 0; i < foreground.Count; i++)
            {
                var renderer = foreground[i];
                if (renderer == null || !renderer.enabled || renderer.forceRenderingOff ||
                    !renderer.gameObject.activeInHierarchy ||
                    (camera.cullingMask & (1 << renderer.gameObject.layer)) == 0)
                    continue;
                var shared = renderer.sharedMaterials;
                if (shared == null) continue;
                for (var submesh = 0; submesh < shared.Length; submesh++)
                {
                    var mat = shared[submesh];
                    if (mat == null) continue;
                    var drawMaterial = foregroundMaterials.TryGetValue(mat, out var cloned) ? cloned : mat;
                    commands.DrawRenderer(renderer, drawMaterial, submesh, 0);
                }
            }
        }

        private void EnsureOutline(Rect viewport)
        {
            var limit = SystemInfo.maxTextureSize - 1;
            Vector2Int visible;
            if (useViewportOutline)
            {
                var w = Mathf.Clamp(Mathf.RoundToInt(viewport.width), 1, limit);
                var h = Mathf.Clamp(Mathf.RoundToInt(viewport.height), 1, limit);
                if (maxViewportOutlineLongEdge > 0)
                {
                    var longEdge = Mathf.Max(w, h);
                    if (longEdge > maxViewportOutlineLongEdge)
                    {
                        var scale = (float)maxViewportOutlineLongEdge / longEdge;
                        w = Mathf.Clamp(Mathf.RoundToInt(w * scale), 1, limit);
                        h = Mathf.Clamp(Mathf.RoundToInt(h * scale), 1, limit);
                    }
                }
                visible = new Vector2Int(w, h);
            }
            else
            {
                visible = new Vector2Int(240, 320);
            }
            if (outline != null && visible == outlineVisibleExtent) return;
            ReleaseOutline();
            var copyShader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyDepthAttachmentCopy");
            var outlineShader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyNativeOutline");
            if (copyShader == null || !copyShader.isSupported || outlineShader == null || !outlineShader.isSupported)
                throw new InvalidOperationException("Live photography outline shaders are unavailable.");
            try
            {
                // The outline taps cross a texel boundary. Keep a clear border
                // at the wrap seam without allocating a power-of-two HD target.
                var extent = useViewportOutline ? visible + Vector2Int.one : new Vector2Int(256, 512);
                nativeScene = LovePlusPhotographyStencilCapture.CreateTarget(extent.x, extent.y);
                nativeDepth = RenderTexture.GetTemporary(extent.x, extent.y, 0,
                    RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
                depthCopy = new Material(copyShader);
                outline = new LovePlusPhotographyNativeOutline.Submission(nativeDepth,
                    LovePlusPhotographyNativeOutline.DepthEncoding.NativeNormalizedDepth,
                    extent, visible, outlineShader);
                outlineVisibleExtent = visible;
            }
            catch { ReleaseOutline(); throw; }
        }

        private void ReleaseOutline()
        {
            outline?.Dispose(); outline = null;
            if (depthCopy != null) UnityEngine.Object.DestroyImmediate(depthCopy);
            depthCopy = null;
            if (nativeDepth != null) RenderTexture.ReleaseTemporary(nativeDepth);
            if (nativeScene != null) RenderTexture.ReleaseTemporary(nativeScene);
            nativeDepth = nativeScene = null;
        }

        private void AfterRender(Camera rendering)
        {
            if (rendering == camera) RestoreFrame();
        }

        private void RestoreFrame()
        {
            if (attached && camera != null) camera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, commands);
            attached = false;
            foreach (var entry in hidden) if (entry.Key != null) entry.Key.forceRenderingOff = entry.Value;
            hidden.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Camera.onPreCull -= BeforeRender;
            Camera.onPostRender -= AfterRender;
            RestoreFrame();
            commands.Release();
            foreach (var material in materials.Values) UnityEngine.Object.DestroyImmediate(material);
            materials.Clear();
            foreach (var material in foregroundMaterials.Values) UnityEngine.Object.DestroyImmediate(material);
            foregroundMaterials.Clear();
            ReleaseOutline();
        }
    }
}
