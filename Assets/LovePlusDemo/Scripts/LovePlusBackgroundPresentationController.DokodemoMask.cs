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
        private Texture2D dokodemoMaskTexture;
        private bool dokodemoMaskVisible;
        private bool dokodemoCameraCallbacksRegistered;
        private bool dokodemoBufferAttached;
        private CommandBuffer dokodemoMaskCommands;
        private Material dokodemoMaskMaterial;
        private Mesh dokodemoQuadMesh;

        public bool HasDokodemoForegroundMask =>
            dokodemoMaskVisible && dokodemoPhotoTexture != null && dokodemoMaskTexture != null;

        /// <summary>
        /// Implements 758 setDateEditBG / 760 setDateEditBGVisible: displays a custom
        /// どこでもデート photograph on Recovered LovePlus Background at full cover scale.
        /// </summary>
        public void SetDokodemoPhotoBackdrop(Texture2D photoTexture, bool visible)
        {
            EnsureDokodemoCameraCallbacks();
            dokodemoPhotoTexture = photoTexture;
            if (dokodemoCustomSprite != null)
            {
                UnityEngine.Object.Destroy(dokodemoCustomSprite);
                dokodemoCustomSprite = null;
            }

            if (photoTexture == null || !visible)
            {
                if (spriteRenderer != null && photoTexture == null)
                    spriteRenderer.sprite = null;
                SetBackgroundVisible(visible && photoTexture != null);
                return;
            }

            dynamicPresentation?.SetVisible(false);
            dynamicPresentation?.SetRoomAuxiliaryBackgroundVisible(false);
            dokodemoCustomSprite = Sprite.Create(
                photoTexture,
                new Rect(0f, 0f, photoTexture.width, photoTexture.height),
                new Vector2(0.5f, 0.5f),
                100f);
            dokodemoCustomSprite.name = "Dokodemo Spot Backdrop";
            currentStaticImageIsUpright = true;
            currentStaticImageIsHighDefinition = true;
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
                dokodemoPhotoTexture = photoTexture;
            dokodemoMaskTexture = maskTexture;
            dokodemoMaskVisible = visible && dokodemoPhotoTexture != null && dokodemoMaskTexture != null;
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
                UnityEngine.Object.Destroy(dokodemoCustomSprite);
                dokodemoCustomSprite = null;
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
            if (!dokodemoMaskVisible || !backgroundVisible ||
                dokodemoPhotoTexture == null || dokodemoMaskTexture == null ||
                spriteRenderer == null || spriteRenderer.sprite == null)
            {
                return;
            }

            if (!EnsureDokodemoResources())
                return;

            var bounds = spriteRenderer.sprite.bounds;
            UpdateDokodemoQuadMesh(bounds);

            dokodemoMaskMaterial.SetTexture(DokodemoMainTexId, dokodemoPhotoTexture);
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
