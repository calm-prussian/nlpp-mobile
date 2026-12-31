using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusCharacterDrawSubmission
    {
        private static readonly int OutlinePhotoNativeEyePlaneId = Shader.PropertyToID("_PhotoNativeEyePlane");
        private static readonly int OutlinePhotoNativeClipZPlaneId = Shader.PropertyToID("_PhotoNativeClipZPlane");
        private static readonly int OutlinePhotoNativeRangeId = Shader.PropertyToID("_PhotoNativeRange");
        private static readonly int OutlinePhotoNativeDepthScaleId = Shader.PropertyToID("_PhotoNativeDepthScale");
        private static readonly int OutlinePhotoNativeDepthOffsetId = Shader.PropertyToID("_PhotoNativeDepthOffset");
        private static readonly int OutlineNativeCharacterClipRangeId = Shader.PropertyToID("_NativeCharacterClipRange");
        private static readonly int OutlineNativeDepthAttachmentId = Shader.PropertyToID("_NativeDepthAttachment");
        private static readonly int OutlineNativeColorMaskId = Shader.PropertyToID("_NativeColorMask");
        private static readonly int OutlineNativeZWriteId = Shader.PropertyToID("_NativeZWrite");
        private static readonly int OutlineNativeStencilWriteMaskId = Shader.PropertyToID("_NativeStencilWriteMask");

        private sealed class CachedOutlineDepthMaterial
        {
            public Material Material;
            public int SyncedGeneration;
            public int SyncedLightingPreset;
        }

        private bool regularOutlineEnabled = true;
        private Func<bool> regularOutlineSuspended;
        private bool suppressRegularOutline;
        private CommandBuffer regularOutlinePrepassCommands;
        private CommandBuffer regularOutlineCommands;
        private bool regularOutlineAttached;
        private RenderTexture regularOutlineSceneRt;
        private RenderTexture regularOutlineDepthRt;
        private Vector2Int regularOutlineVisibleExtent;
        private Material regularOutlineDepthCopy;
        private LovePlusPhotographyNativeOutline.Submission regularOutlineSubmission;
        private readonly Dictionary<Material, CachedOutlineDepthMaterial> regularOutlineDepthMaterials =
            new Dictionary<Material, CachedOutlineDepthMaterial>();
        private readonly List<Material> regularOutlineSharedMaterialsScratch = new List<Material>(4);
        private int regularOutlineSyncGeneration = 1;
        private bool regularOutlineUnsupportedDevice;

        private void InvalidateRegularOutlineMaterialSync()
        {
            unchecked { regularOutlineSyncGeneration++; }
        }

        public bool RegularOutlineEnabled => regularOutlineEnabled;
        public bool IsRegularOutlineAttached => regularOutlineAttached;

        public void ConfigureRegularOutline(bool enabled, Func<bool> suspended = null)
        {
            regularOutlineEnabled = enabled;
            regularOutlineSuspended = suspended;
            if (!enabled)
                ReleaseRegularOutlineTargets();
        }

        public void SetRegularOutlineEnabled(bool enabled)
        {
            if (regularOutlineEnabled == enabled) return;
            regularOutlineEnabled = enabled;
            if (!enabled)
                ReleaseRegularOutlineTargets();
        }

        private void AttachRegularOutlineIfReady(
            Camera current,
            int[] order,
            int characterDrawCount,
            Vector4 clipRange,
            Vector4 clipPlane)
        {
            if (!regularOutlineEnabled ||
                suppressRegularOutline ||
                regularOutlineUnsupportedDevice ||
                current == null ||
                current != camera ||
                characterDrawCount <= 0 ||
                clipRange.z == 0f ||
                clipRange.x <= 0f ||
                clipRange.y <= clipRange.x ||
                regularOutlineSuspended?.Invoke() == true)
            {
                return;
            }

            var viewport = current.targetTexture != null
                ? new Rect(0f, 0f, current.targetTexture.width, current.targetTexture.height)
                : current.pixelRect;
            if (viewport.width <= 2f || viewport.height <= 2f)
                return;

            if (!TryEnsureRegularOutlineResources(viewport))
                return;

            LovePlusPhotographySceneDepth.Pass pass;
            try
            {
                pass = LovePlusPhotographySceneDepth.Pass.Perspective(clipPlane, clipRange.x, clipRange.y, 0f);
            }
            catch
            {
                return;
            }

            if (regularOutlinePrepassCommands == null)
                regularOutlinePrepassCommands = new CommandBuffer { name = "Original character cmd39 depth prepass" };
            else
                regularOutlinePrepassCommands.Clear();

            if (regularOutlineCommands == null)
                regularOutlineCommands = new CommandBuffer { name = "Original character cmd39 depth outline" };
            else
                regularOutlineCommands.Clear();

            // Render the 1x offscreen depth surface BEFORE ForwardOpaque/ForwardAlpha draw into
            // CameraTarget, so an MSAA CameraTarget (WorldResolution 2x/4x) never unbinds and
            // re-binds mid-pass on mobile TBDR GPUs (Vulkan / OpenGL ES / Metal).
            regularOutlinePrepassCommands.SetRenderTarget(regularOutlineSceneRt);
            regularOutlinePrepassCommands.ClearRenderTarget(true, true, Color.clear, 1f);
            regularOutlinePrepassCommands.SetViewport(new Rect(
                regularOutlineSceneRt.width - regularOutlineVisibleExtent.x,
                regularOutlineSceneRt.height - regularOutlineVisibleExtent.y,
                regularOutlineVisibleExtent.x,
                regularOutlineVisibleExtent.y));
            regularOutlinePrepassCommands.SetViewProjectionMatrices(current.worldToCameraMatrix, current.projectionMatrix);

            var drawnCount = 0;
            var cullingMask = current.cullingMask;
            var characterRange = new Vector4(pass.Near, pass.Far, 0f, 0f);
            var foregroundRange = new Vector4(Mathf.Min(pass.Near, 5f), Mathf.Max(pass.Far, 2000f), 0f, 0f);

            // 1. Opaque scene surfaces (tables) that share depth-variant shaders, if any.
            for (var s = 0; s < sceneSurfaces.Count; s++)
            {
                var renderers = sceneSurfaces[s].Renderers;
                for (var r = 0; r < renderers.Length; r++)
                    drawnCount += TryEnqueueOutlineDepthRenderer(regularOutlinePrepassCommands, renderers[r], cullingMask, pass, foregroundRange, clearCharacterClip: true);
            }

            // 2. Character draws in composite order.
            for (var o = 0; o < order.Length; o++)
            {
                var group = draws[order[o]];
                for (var r = 0; r < group.Length; r++)
                    drawnCount += TryEnqueueOutlineDepthRenderer(regularOutlinePrepassCommands, group[r], cullingMask, pass, characterRange, clearCharacterClip: false);
            }

            if (drawnCount <= 0)
            {
                regularOutlinePrepassCommands.Clear();
                return;
            }

            regularOutlinePrepassCommands.SetGlobalTexture(
                OutlineNativeDepthAttachmentId,
                regularOutlineSceneRt,
                RenderTextureSubElement.Depth);
            regularOutlinePrepassCommands.Blit(null, regularOutlineDepthRt, regularOutlineDepthCopy, 0);

            regularOutlinePrepassCommands.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            regularOutlinePrepassCommands.SetViewport(viewport);
            regularOutlinePrepassCommands.SetViewProjectionMatrices(current.worldToCameraMatrix, current.projectionMatrix);
            if (current.clearFlags == CameraClearFlags.SolidColor || current.clearFlags == CameraClearFlags.Color)
                regularOutlinePrepassCommands.ClearRenderTarget(true, true, current.backgroundColor, 1f);
            else if (current.clearFlags == CameraClearFlags.Depth)
                regularOutlinePrepassCommands.ClearRenderTarget(true, false, Color.clear, 1f);

            regularOutlineCommands.SetViewport(viewport);
            regularOutlineSubmission.Enqueue(regularOutlineCommands, current.targetTexture != null);

            current.AddCommandBuffer(CameraEvent.BeforeForwardOpaque, regularOutlinePrepassCommands);
            current.AddCommandBuffer(CameraEvent.AfterForwardAlpha, regularOutlineCommands);
            regularOutlineAttached = true;
        }

        private int TryEnqueueOutlineDepthRenderer(
            CommandBuffer targetCommands,
            Renderer renderer,
            int cullingMask,
            LovePlusPhotographySceneDepth.Pass pass,
            Vector4 range,
            bool clearCharacterClip)
        {
            if (renderer == null ||
                !renderer.enabled ||
                renderer.forceRenderingOff ||
                !renderer.gameObject.activeInHierarchy ||
                (cullingMask & (1 << renderer.gameObject.layer)) == 0)
            {
                return 0;
            }

            regularOutlineSharedMaterialsScratch.Clear();
            renderer.GetSharedMaterials(regularOutlineSharedMaterialsScratch);
            if (regularOutlineSharedMaterialsScratch.Count == 0) return 0;
            var currentPreset = LovePlus.Models.LovePlusNativeLighting.ScenePreset;
            var count = 0;
            for (var submesh = 0; submesh < regularOutlineSharedMaterialsScratch.Count; submesh++)
            {
                var sourceMat = regularOutlineSharedMaterialsScratch[submesh];
                if (sourceMat == null || !TryGetDepthShader(sourceMat.shader, out var depthVariant))
                    continue;
                var zWrite = sourceMat.HasFloat(OutlineNativeZWriteId) ? sourceMat.GetFloat(OutlineNativeZWriteId) : 1f;
                var stencilWrite = sourceMat.HasFloat(OutlineNativeStencilWriteMaskId) ? sourceMat.GetFloat(OutlineNativeStencilWriteMaskId) : 0f;
                if (zWrite == 0f && stencilWrite == 0f)
                    continue;
                Material depthMat;
                if (!regularOutlineDepthMaterials.TryGetValue(sourceMat, out var cached) || cached?.Material == null)
                {
                    depthMat = LovePlusPhotographyMaterialCopy.Clone(sourceMat, depthVariant);
                    // Regular outline only reads RenderTextureSubElement.Depth from regularOutlineSceneRt;
                    // masking off color writes saves mobile RGBA color blend/store bandwidth.
                    depthMat.SetFloat(OutlineNativeColorMaskId, 0f);
                    regularOutlineDepthMaterials[sourceMat] = new CachedOutlineDepthMaterial
                    {
                        Material = depthMat,
                        SyncedGeneration = regularOutlineSyncGeneration,
                        SyncedLightingPreset = currentPreset,
                    };
                }
                else if (cached.SyncedGeneration != regularOutlineSyncGeneration ||
                         cached.SyncedLightingPreset != currentPreset ||
                         cached.Material.shader != depthVariant)
                {
                    depthMat = cached.Material;
                    LovePlusPhotographyMaterialCopy.Copy(sourceMat, depthMat, depthVariant);
                    depthMat.SetFloat(OutlineNativeColorMaskId, 0f);
                    cached.SyncedGeneration = regularOutlineSyncGeneration;
                    cached.SyncedLightingPreset = currentPreset;
                }
                else
                {
                    depthMat = cached.Material;
                    LovePlusPhotographyMaterialCopy.SyncOutlineDepthDynamicState(sourceMat, depthMat);
                }

                if (clearCharacterClip)
                    depthMat.SetVector(OutlineNativeCharacterClipRangeId, Vector4.zero);
                depthMat.SetVector(OutlinePhotoNativeEyePlaneId, pass.EyePlane);
                depthMat.SetVector(OutlinePhotoNativeClipZPlaneId, pass.ClipZPlane);
                depthMat.SetVector(OutlinePhotoNativeRangeId, range);
                depthMat.SetFloat(OutlinePhotoNativeDepthScaleId, pass.Scale);
                depthMat.SetFloat(OutlinePhotoNativeDepthOffsetId, pass.Offset);
                targetCommands.DrawRenderer(renderer, depthMat, submesh, 0);
                count++;
            }
            regularOutlineSharedMaterialsScratch.Clear();
            return count;
        }

        private bool TryEnsureRegularOutlineResources(Rect viewport)
        {
            var limit = Mathf.Max(16, SystemInfo.maxTextureSize - 1);
            var w = Mathf.Clamp(Mathf.RoundToInt(viewport.width), 1, limit);
            var h = Mathf.Clamp(Mathf.RoundToInt(viewport.height), 1, limit);
            var longEdge = Mathf.Max(w, h);
            if (longEdge > LovePlusPhotographyPreview.DefaultLiveViewportOutlineMaxLongEdge)
            {
                var scale = (float)LovePlusPhotographyPreview.DefaultLiveViewportOutlineMaxLongEdge / longEdge;
                w = Mathf.Clamp(Mathf.RoundToInt(w * scale), 1, limit);
                h = Mathf.Clamp(Mathf.RoundToInt(h * scale), 1, limit);
            }
            var visible = new Vector2Int(w, h);
            if (regularOutlineSubmission != null && visible == regularOutlineVisibleExtent)
                return true;

            ReleaseRegularOutlineTargets();
            var copyShader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyDepthAttachmentCopy");
            var outlineShader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/PhotographyNativeOutline");
            if (copyShader == null || !copyShader.isSupported || outlineShader == null || !outlineShader.isSupported)
                return false;

            try
            {
                var extent = visible + Vector2Int.one;
                regularOutlineSceneRt = LovePlusPhotographyStencilCapture.CreateTarget(extent.x, extent.y);
                regularOutlineDepthRt = RenderTexture.GetTemporary(
                    extent.x, extent.y, 0, RenderTextureFormat.RFloat, RenderTextureReadWrite.Linear);
                regularOutlineDepthCopy = new Material(copyShader);
                regularOutlineSubmission = new LovePlusPhotographyNativeOutline.Submission(
                    regularOutlineDepthRt,
                    LovePlusPhotographyNativeOutline.DepthEncoding.NativeNormalizedDepth,
                    extent,
                    visible,
                    outlineShader);
                regularOutlineVisibleExtent = visible;
                return true;
            }
            catch (NotSupportedException)
            {
                regularOutlineUnsupportedDevice = true;
                ReleaseRegularOutlineTargets();
                return false;
            }
            catch
            {
                ReleaseRegularOutlineTargets();
                return false;
            }
        }

        private void DetachRegularOutline(Camera targetCamera)
        {
            if (regularOutlineAttached && targetCamera != null)
            {
                if (regularOutlinePrepassCommands != null)
                    targetCamera.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque, regularOutlinePrepassCommands);
                if (regularOutlineCommands != null)
                    targetCamera.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, regularOutlineCommands);
            }
            regularOutlineAttached = false;
        }

        private void ReleaseRegularOutlineTargets()
        {
            regularOutlineSubmission?.Dispose();
            regularOutlineSubmission = null;
            if (regularOutlineDepthCopy != null)
                UnityEngine.Object.DestroyImmediate(regularOutlineDepthCopy);
            regularOutlineDepthCopy = null;
            if (regularOutlineDepthRt != null)
                RenderTexture.ReleaseTemporary(regularOutlineDepthRt);
            regularOutlineDepthRt = null;
            if (regularOutlineSceneRt != null)
                RenderTexture.ReleaseTemporary(regularOutlineSceneRt);
            regularOutlineSceneRt = null;
            regularOutlineVisibleExtent = Vector2Int.zero;
        }

        private void ReleaseRegularOutlineResources()
        {
            ReleaseRegularOutlineTargets();
            regularOutlinePrepassCommands?.Release();
            regularOutlinePrepassCommands = null;
            regularOutlineCommands?.Release();
            regularOutlineCommands = null;
            foreach (var entry in regularOutlineDepthMaterials.Values)
            {
                if (entry?.Material != null)
                    UnityEngine.Object.DestroyImmediate(entry.Material);
            }
            regularOutlineDepthMaterials.Clear();
            regularOutlineSharedMaterialsScratch.Clear();
        }
    }
}
