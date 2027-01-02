using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusBackgroundPresentationController
    {
        private static readonly int DokodemoMainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int DokodemoMaskTexId = Shader.PropertyToID("_MaskTex");
        private static readonly int DokodemoFadeColorId = Shader.PropertyToID("_FadeColor");
        private static readonly int DokodemoFadeAmountId = Shader.PropertyToID("_FadeAmount");

        private Sprite dokodemoCustomSprite;
        private Texture2D dokodemoPhotoTexture;
        private Texture2D dokodemoNormalizedPhotoTexture;
        private Texture2D dokodemoMaskTexture;
        private bool dokodemoMaskVisible;
        private bool dokodemoCameraCallbacksRegistered;
        private bool dokodemoBufferAttached;
        private CommandBuffer dokodemoMaskCommands;
        private Material dokodemoMaskMaterial;
        private Mesh dokodemoQuadMesh;

        private Texture2D EffectiveDokodemoPhotoTexture =>
            dokodemoNormalizedPhotoTexture != null ? dokodemoNormalizedPhotoTexture : dokodemoPhotoTexture;

        public bool HasDokodemoForegroundMask =>
            dokodemoMaskVisible && EffectiveDokodemoPhotoTexture != null && dokodemoMaskTexture != null;

        private static void DestroyDokodemoObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        private void BindDokodemoPhotoTexture(Texture2D photoTexture)
        {
            if (ReferenceEquals(dokodemoPhotoTexture, photoTexture) &&
                (photoTexture == null ||
                 LovePlusDokodemoDateUi.IsFiveByThreeAspect(photoTexture.width, photoTexture.height) ||
                 dokodemoNormalizedPhotoTexture != null))
            {
                return;
            }
            if (dokodemoNormalizedPhotoTexture != null)
            {
                DestroyDokodemoObject(dokodemoNormalizedPhotoTexture);
                dokodemoNormalizedPhotoTexture = null;
            }
            dokodemoPhotoTexture = photoTexture;
            if (photoTexture == null ||
                LovePlusDokodemoDateUi.IsFiveByThreeAspect(photoTexture.width, photoTexture.height))
            {
                return;
            }

            // Legacy non-5:3 spot photos are center-cropped to 5:3 once so both the
            // background SpriteRenderer and the 160x96 (5:3) foreground mask share [0..1] UVs 1:1.
            var srcW = photoTexture.width;
            var srcH = photoTexture.height;
            if (photoTexture.isReadable)
            {
                var cropped = LovePlusDokodemoDateUi.CropPixels32ToAspect(
                    photoTexture.GetPixels32(), srcW, srcH,
                    LovePlusDokodemoDateUi.DokodemoPhotoAspect,
                    out var dstW, out var dstH);
                dokodemoNormalizedPhotoTexture = new Texture2D(dstW, dstH, TextureFormat.RGBA32, false)
                {
                    name = "Dokodemo 5x3 Normalized Backdrop",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                dokodemoNormalizedPhotoTexture.SetPixels32(cropped);
                dokodemoNormalizedPhotoTexture.Apply(false, false);
                return;
            }

            var srcAspect = (float)srcW / srcH;
            int targetW, targetH;
            if (srcAspect > LovePlusDokodemoDateUi.DokodemoPhotoAspect)
            {
                targetH = srcH;
                targetW = Math.Clamp(Mathf.RoundToInt(srcH * LovePlusDokodemoDateUi.DokodemoPhotoAspect), 1, srcW);
            }
            else
            {
                targetW = srcW;
                targetH = Math.Clamp(Mathf.RoundToInt(srcW / LovePlusDokodemoDateUi.DokodemoPhotoAspect), 1, srcH);
            }
            var scale = new Vector2((float)targetW / srcW, (float)targetH / srcH);
            var offset = new Vector2((1f - scale.x) * 0.5f, (1f - scale.y) * 0.5f);
            var rt = RenderTexture.GetTemporary(targetW, targetH, 0, RenderTextureFormat.ARGB32);
            var prevActive = RenderTexture.active;
            try
            {
                Graphics.Blit(photoTexture, rt, scale, offset);
                RenderTexture.active = rt;
                dokodemoNormalizedPhotoTexture = new Texture2D(targetW, targetH, TextureFormat.RGBA32, false)
                {
                    name = "Dokodemo 5x3 Normalized Backdrop",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                dokodemoNormalizedPhotoTexture.ReadPixels(new Rect(0f, 0f, targetW, targetH), 0, 0, false);
                dokodemoNormalizedPhotoTexture.Apply(false, false);
            }
            finally
            {
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>
        /// Implements 758 setDateEditBG / 760 setDateEditBGVisible: displays a custom
        /// どこでもデート photograph on Recovered LovePlus Background at full cover scale.
        /// </summary>
        public void SetDokodemoPhotoBackdrop(Texture2D photoTexture, bool visible)
        {
            EnsureDokodemoCameraCallbacks();
            BindDokodemoPhotoTexture(photoTexture);
            if (dokodemoCustomSprite != null)
            {
                DestroyDokodemoObject(dokodemoCustomSprite);
                dokodemoCustomSprite = null;
            }

            var effectivePhoto = EffectiveDokodemoPhotoTexture;
            if (effectivePhoto == null || !visible)
            {
                if (spriteRenderer != null && effectivePhoto == null)
                    spriteRenderer.sprite = null;
                SetBackgroundVisible(visible && effectivePhoto != null);
                return;
            }

            dynamicPresentation?.SetVisible(false);
            dynamicPresentation?.SetRoomAuxiliaryBackgroundVisible(false);
            staticImageBackgroundId = 0u;
            dokodemoCustomSprite = Sprite.Create(
                effectivePhoto,
                new Rect(0f, 0f, effectivePhoto.width, effectivePhoto.height),
                new Vector2(0.5f, 0.5f),
                100f);
            dokodemoCustomSprite.name = "Dokodemo Spot Backdrop";
            currentStaticImageIsUpright = true;
            currentStaticImageIsHighDefinition = false;
            if (spriteRenderer != null)
            {
                spriteRenderer.sprite = dokodemoCustomSprite;
                spriteRenderer.enabled = true;
            }
            backgroundVisible = true;
            ApplyStoryPhotographyBackdropPose();
            RefreshViewport();
            ApplyBackgroundFade();
        }

        /// <summary>
        /// Implements 759 setDateEditMask / 761 setDateEditMaskVisible (DateEditMaskDraw pass 21):
        /// composites the foreground-masked photo pixels at CameraEvent.BeforeImageEffects after both
        /// the 3D heroine and her cmd 0x39 depth outline (and live/captured photography passes).
        /// </summary>
        public void SetDokodemoForegroundMask(Texture2D photoTexture, Texture2D maskTexture, bool visible)
        {
            EnsureDokodemoCameraCallbacks();
            if (photoTexture != null)
                BindDokodemoPhotoTexture(photoTexture);
            dokodemoMaskTexture = maskTexture;
            dokodemoMaskVisible = visible && EffectiveDokodemoPhotoTexture != null && dokodemoMaskTexture != null;
        }

        public void ClearDokodemoCompositing()
        {
            dokodemoMaskVisible = false;
            dokodemoPhotoTexture = null;
            dokodemoMaskTexture = null;
            if (dokodemoCustomSprite != null)
            {
                if (spriteRenderer != null && ReferenceEquals(spriteRenderer.sprite, dokodemoCustomSprite))
                    spriteRenderer.sprite = null;
                DestroyDokodemoObject(dokodemoCustomSprite);
                dokodemoCustomSprite = null;
            }
            if (dokodemoNormalizedPhotoTexture != null)
            {
                DestroyDokodemoObject(dokodemoNormalizedPhotoTexture);
                dokodemoNormalizedPhotoTexture = null;
            }
            DetachDokodemoCommandBuffer(worldCamera);
        }

        private void EnsureDokodemoCameraCallbacks()
        {
            if (dokodemoCameraCallbacksRegistered) return;
            Camera.onPreRender += HandleDokodemoPreRender;
            Camera.onPostRender += HandleDokodemoPostRender;
            dokodemoCameraCallbacksRegistered = true;
        }

        private void HandleDokodemoPreRender(Camera current)
        {
            if (current == null || !ReferenceEquals(current, worldCamera))
                return;
            DetachDokodemoCommandBuffer(current);
            var effectivePhoto = EffectiveDokodemoPhotoTexture;
            if (!dokodemoMaskVisible || !backgroundVisible ||
                effectivePhoto == null || dokodemoMaskTexture == null ||
                spriteRenderer == null || spriteRenderer.sprite == null)
            {
                return;
            }

            if (!EnsureDokodemoResources())
                return;

            var bounds = spriteRenderer.sprite.bounds;
            UpdateDokodemoQuadMesh(bounds);

            dokodemoMaskMaterial.SetTexture(DokodemoMainTexId, effectivePhoto);
            dokodemoMaskMaterial.SetTexture(DokodemoMaskTexId, dokodemoMaskTexture);
            dokodemoMaskMaterial.SetColor(DokodemoFadeColorId, backgroundFadeColor);
            dokodemoMaskMaterial.SetFloat(DokodemoFadeAmountId, backgroundFadeAmount);

            dokodemoMaskCommands.Clear();
            dokodemoMaskCommands.SetViewProjectionMatrices(current.worldToCameraMatrix, current.projectionMatrix);
            dokodemoMaskCommands.DrawMesh(
                dokodemoQuadMesh,
                spriteRenderer.transform.localToWorldMatrix,
                dokodemoMaskMaterial,
                0,
                0);
            current.AddCommandBuffer(CameraEvent.BeforeImageEffects, dokodemoMaskCommands);
            dokodemoBufferAttached = true;
        }

        private void HandleDokodemoPostRender(Camera current)
        {
            if (current == null || !ReferenceEquals(current, worldCamera))
                return;
            DetachDokodemoCommandBuffer(current);
        }

        private void DetachDokodemoCommandBuffer(Camera current)
        {
            if (!dokodemoBufferAttached || dokodemoMaskCommands == null)
                return;
            if (current != null)
                current.RemoveCommandBuffer(CameraEvent.BeforeImageEffects, dokodemoMaskCommands);
            dokodemoBufferAttached = false;
        }

        private bool EnsureDokodemoResources()
        {
            if (dokodemoMaskMaterial == null)
            {
                var shader = Resources.Load<Shader>("DokodemoForegroundMask") ??
                             Shader.Find("LovePlusDemo/Shaders/DokodemoForegroundMask");
                if (shader == null) return false;
                dokodemoMaskMaterial = new Material(shader)
                {
                    name = "LovePlus Dokodemo Foreground Mask Material",
                    hideFlags = HideFlags.HideAndDontSave,
                };
            }
            if (dokodemoMaskCommands == null)
            {
                dokodemoMaskCommands = new CommandBuffer
                {
                    name = "LovePlus Dokodemo Foreground Mask",
                };
            }
            if (dokodemoQuadMesh == null)
            {
                dokodemoQuadMesh = new Mesh
                {
                    name = "Dokodemo Foreground Quad",
                    hideFlags = HideFlags.HideAndDontSave,
                };
                dokodemoQuadMesh.vertices = new[]
                {
                    Vector3.zero,
                    Vector3.right,
                    Vector3.one,
                    Vector3.up,
                };
                dokodemoQuadMesh.SetUVs(0, new[]
                {
                    new Vector2(0f, 0f),
                    new Vector2(1f, 0f),
                    new Vector2(1f, 1f),
                    new Vector2(0f, 1f),
                });
                dokodemoQuadMesh.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
            }
            return true;
        }

        private void UpdateDokodemoQuadMesh(Bounds spriteBounds)
        {
            var min = spriteBounds.min;
            var max = spriteBounds.max;
            dokodemoQuadMesh.vertices = new[]
            {
                new Vector3(min.x, min.y, 0f),
                new Vector3(max.x, min.y, 0f),
                new Vector3(max.x, max.y, 0f),
                new Vector3(min.x, max.y, 0f),
            };
            dokodemoQuadMesh.bounds = spriteBounds;
        }
    }
}
