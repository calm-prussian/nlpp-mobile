using System;
using LovePlus.Scenario;
using UnityEngine;
namespace LovePlus.Demo
{
    public sealed partial class LovePlusBackgroundPresentationController : IScenarioBackgroundOffsetSink
    {
        private readonly LovePlusBackgroundOffsetState backgroundOffset = new LovePlusBackgroundOffsetState();
        public float BackgroundOffsetAmount => backgroundOffset.Value;
        public byte BackgroundOffsetMode => backgroundOffset.Mode;
        public bool IsBackgroundOffsetPending => spriteRenderer != null && backgroundOffset.Elapsed < backgroundOffset.Duration;
        public void SetBackgroundOffset(byte mode, uint durationMilliseconds)
        {
            if (spriteRenderer == null) return;
            //5b177c clears vibration even for an invalid or unchanged offset request.
            backgroundVibrationPreset = 0;
            backgroundVibrationPhaseMinutes = 0;
            backgroundVibrationOffset = Vector2.zero;
            backgroundOffset.Set(mode, durationMilliseconds);
            ApplyBackgroundVibration();
        }
        public void AdvanceBackgroundOffset(ulong nanoseconds)
        {
            backgroundOffset.Advance(nanoseconds);
            ApplyBackgroundVibration();
        }
        private Vector2 BackgroundOffsetPixels()
        {
            if (spriteRenderer == null || spriteRenderer.sprite == null || !spriteRenderer.enabled || worldCamera == null)
                return Vector2.zero;
            //14bf58 uses half the image width beyond the visible aperture,
            //truncated to original pixels. Use the actual rotated/upright sprite
            //and current viewport so HD replacements preserve the same crop.
            var activeCameraHeight = worldCamera.orthographic ? worldCamera.orthographicSize * 2f :
                2f * BackgroundDistance * Mathf.Tan(worldCamera.fieldOfView * Mathf.Deg2Rad * .5f);
            var rect = worldCamera.pixelRect;
            var aspect = rect.height > 0 ? rect.width / rect.height : worldCamera.aspect;
            var activeCameraWidth = activeCameraHeight * aspect;
            if (activeCameraWidth <= 0) return Vector2.zero;
            var backdropMagnification = spriteRenderer.sprite != solidColorSprite
                ? CurrentPhotographyBackdropScale
                : 1f;
            var unzoomedCameraWidth = activeCameraWidth * backdropMagnification;
            var textureWidth = currentStaticImageIsUpright ? spriteRenderer.sprite.bounds.size.x : spriteRenderer.sprite.bounds.size.y;
            var visibleNativeWidth = textureWidth * spriteRenderer.transform.localScale.x / unzoomedCameraWidth * OriginalPortraitWidth;
            var excess = Math.Max(0, (visibleNativeWidth - OriginalPortraitWidth) * .5f);
            var nativePixels = (int)(backgroundOffset.Value * excess);
            var targetWidth = worldCamera.targetTexture != null ? worldCamera.targetTexture.width : Screen.width;
            return new Vector2(nativePixels * backdropMagnification * targetWidth / OriginalPortraitWidth, 0);
        }
    }
}
