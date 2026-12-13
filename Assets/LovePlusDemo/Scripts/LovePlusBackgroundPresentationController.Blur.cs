using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusBackgroundPresentationController
    {
        private const int BlurTextureLongEdge = 1280;
        private const int BlurPassCount = 1;
        private const float MaximumBackgroundBlurBlend = 1f;
        private const float CenterEnterHalfWidth = .14f;
        private const float CenterExitHalfWidth = .22f;
        private const float BlurFadeInDuration = 1.2f;
        private const float BlurFadeOutDuration = .8f;
        private static readonly int BlurredBackgroundId = Shader.PropertyToID("_BlurredBackground");
        private static readonly int BlurBlendId = Shader.PropertyToID("_BackgroundBlurBlend");
        private static readonly int BlurAxisId = Shader.PropertyToID("_BlurAxis");

        private bool backgroundBlurEnabled;
        private Func<GameObject> backgroundBlurActor;
        private bool backgroundBlurActorCentered;
        private float backgroundBlurProgress;
        private float backgroundBlurBlend;
        private Material backgroundBlurMaterial;
        private Texture backgroundBlurSource;
        private RenderTexture blurredBackground;
        private readonly List<Renderer> backgroundBlurActorRenderers = new List<Renderer>();
        private readonly Plane[] backgroundBlurFrustum = new Plane[6];

        internal void BindBackgroundBlurActor(Func<GameObject> actor) => backgroundBlurActor = actor;

        internal void SetBackgroundBlurEnabled(bool enabled)
        {
            if (backgroundBlurEnabled == enabled) return;
            backgroundBlurEnabled = enabled;
            if (!enabled) ReleaseBackgroundBlurTexture();
        }

        internal void UpdateBackgroundBlur(float elapsed)
        {
            if (!backgroundBlurEnabled || spriteMaterial == null) return;
            var source = Current?.Resource.status == "static_jpeg" ? spriteRenderer.sprite?.texture : null;
            if (blurredBackground != null && (source == null || backgroundBlurSource != source))
                ReleaseBackgroundBlurTexture();
            if (source == null || !spriteRenderer.enabled)
            {
                backgroundBlurActorCentered = false;
                backgroundBlurProgress = 0f;
                SetBackgroundBlurBlend(0f);
                return;
            }

            var actor = backgroundBlurActor?.Invoke();
            var targetCentered = false;
            if (actor != null && TryGetVisibleActorBounds(actor, out var bounds))
            {
                var viewport = worldCamera.WorldToViewportPoint(bounds.center);
                var up = worldCamera.transform.up;
                var extent = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z)));
                var top = worldCamera.WorldToViewportPoint(bounds.center + up * extent).y;
                var bottom = worldCamera.WorldToViewportPoint(bounds.center - up * extent).y;
                var verticallyOnScreen = viewport.z > 0f && top > .15f && bottom < .85f;
                if (verticallyOnScreen)
                {
                    var centerOffset = Mathf.Abs(viewport.x - .5f);
                    var threshold = backgroundBlurActorCentered ? CenterExitHalfWidth : CenterEnterHalfWidth;
                    targetCentered = centerOffset <= threshold;
                }
            }

            backgroundBlurActorCentered = targetCentered;
            var targetProgress = targetCentered ? 1f : 0f;
            var duration = targetCentered ? BlurFadeInDuration : BlurFadeOutDuration;
            var step = elapsed > 0f ? elapsed / duration : 0f;
            backgroundBlurProgress = Mathf.MoveTowards(backgroundBlurProgress, targetProgress, step);
            var blend = Mathf.SmoothStep(0f, 1f, backgroundBlurProgress);
            SetBackgroundBlurBlend(blend > 0f && EnsureBackgroundBlurTexture(source) ? blend : 0f);
        }

        private bool TryGetVisibleActorBounds(GameObject actor, out Bounds bounds)
        {
            bounds = default;
            if (!actor.activeInHierarchy) return false;
            var found = false;
            actor.GetComponentsInChildren(false, backgroundBlurActorRenderers);
            foreach (var renderer in backgroundBlurActorRenderers)
            {
                if (!renderer.enabled || renderer.forceRenderingOff ||
                    (worldCamera.cullingMask & (1 << renderer.gameObject.layer)) == 0) continue;
                if (found) bounds.Encapsulate(renderer.bounds);
                else bounds = renderer.bounds;
                found = true;
            }
            backgroundBlurActorRenderers.Clear();
            if (!found) return false;
            GeometryUtility.CalculateFrustumPlanes(worldCamera, backgroundBlurFrustum);
            return GeometryUtility.TestPlanesAABB(backgroundBlurFrustum, bounds);
        }

        private void SetBackgroundBlurBlend(float blend)
        {
            if (backgroundBlurBlend == blend) return;
            backgroundBlurBlend = blend;
            spriteMaterial?.SetFloat(BlurBlendId, blend * MaximumBackgroundBlurBlend);
        }

        private bool EnsureBackgroundBlurTexture(Texture source)
        {
            if (backgroundBlurSource == source && blurredBackground != null && blurredBackground.IsCreated())
                return true;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return false;
            if (backgroundBlurMaterial == null)
            {
                var shader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/BackgroundBlur");
                if (shader == null || !shader.isSupported) return false;
                backgroundBlurMaterial = new Material(shader);
            }

            ReleaseCachedBlurTexture();
            var maxSourceEdge = Mathf.Max(source.width, source.height);
            var ratio = Mathf.Min(1f, (float)BlurTextureLongEdge / maxSourceEdge);
            var width = Mathf.Max(1, Mathf.RoundToInt(source.width * ratio));
            var height = Mathf.Max(1, Mathf.RoundToInt(source.height * ratio));
            var axisScale = Mathf.Min(1f, (float)maxSourceEdge / BlurTextureLongEdge);
            blurredBackground = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
            {
                name = "Softened LovePlus Background",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var previous = RenderTexture.active;
            var intermediate = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
            try
            {
                intermediate.filterMode = FilterMode.Bilinear;
                Graphics.Blit(source, blurredBackground);
                // The paired bilinear taps must be adjacent in the reduced texture.
                for (var pass = 0; pass < BlurPassCount; pass++)
                {
                    backgroundBlurMaterial.SetVector(BlurAxisId, new Vector4(axisScale / width, 0, 0, 0));
                    Graphics.Blit(blurredBackground, intermediate, backgroundBlurMaterial);
                    backgroundBlurMaterial.SetVector(BlurAxisId, new Vector4(0, axisScale / height, 0, 0));
                    Graphics.Blit(intermediate, blurredBackground, backgroundBlurMaterial);
                }
                backgroundBlurSource = source;
                spriteMaterial.SetTexture(BlurredBackgroundId, blurredBackground);
                return true;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(intermediate);
            }
        }

        private void ReleaseBackgroundBlurTexture()
        {
            backgroundBlurActorCentered = false;
            backgroundBlurProgress = 0f;
            SetBackgroundBlurBlend(0);
            ReleaseCachedBlurTexture();
        }

        private void ReleaseCachedBlurTexture()
        {
            backgroundBlurSource = null;
            if (blurredBackground == null) return;
            spriteMaterial?.SetTexture(BlurredBackgroundId, null);
            blurredBackground.Release();
            DestroyBlurObject(blurredBackground);
            blurredBackground = null;
        }

        private void ReleaseBackgroundBlur()
        {
            ReleaseBackgroundBlurTexture();
            DestroyBlurObject(backgroundBlurMaterial);
        }

        private static void DestroyBlurObject(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }
    }
}
