using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusBackgroundPresentationController
    {
        private Quaternion storyPhotographyViewRotation = Quaternion.identity;
        private Func<float> photographyBackdropScale;

        public void BindPhotographyBackdropScale(Func<float> scaleResolver) =>
            photographyBackdropScale = scaleResolver;

        private float CurrentPhotographyBackdropScale
        {
            get
            {
                if (photographyBackdropScale == null) return 1f;
                var scale = photographyBackdropScale();
                return float.IsFinite(scale) && scale > 1f ? scale : 1f;
            }
        }

        public void SetStoryPhotographyBackdrop(Quaternion viewRotation)
        {
            if (storyPhotographyViewRotation.Equals(viewRotation)) return;
            storyPhotographyViewRotation = viewRotation;
            ApplyStoryPhotographyBackdropPose();
            RefreshViewport();
        }

        private void ApplyStoryPhotographyBackdropPose()
        {
            if (spriteRenderer == null) return;
            // The static image normally follows the camera. Cancel just the
            // viewfinder rotation so the image behaves like a plane in the scene.
            var inverse = Quaternion.Inverse(storyPhotographyViewRotation);
            var spriteTransform = spriteRenderer.transform;
            spriteTransform.localPosition = inverse * new Vector3(0, 0, BackgroundDistance);
            spriteTransform.localRotation = inverse * Quaternion.Euler(
                0, 0, currentStaticImageIsUpright ? 0 : SourceRotationDegrees);
        }

        private float CoverStoryPhotographyBackdrop(float viewWidth, float viewHeight,
            float imageWidth, float imageHeight, float scale)
        {
            if (storyPhotographyViewRotation.Equals(Quaternion.identity) || worldCamera.orthographic) return scale;
            // Intersect the four tilted viewport rays with the untilted image
            // plane. Keep the normal crop unless a corner would expose an edge.
            for (var corner = 0; corner < 4; corner++)
            {
                var ray = storyPhotographyViewRotation * new Vector3(
                    ((corner & 1) == 0 ? -.5f : .5f) * viewWidth,
                    ((corner & 2) == 0 ? -.5f : .5f) * viewHeight, BackgroundDistance);
                var extent = 2f * BackgroundDistance / ray.z;
                scale = Mathf.Max(scale, Mathf.Max(Mathf.Abs(ray.x) * extent / imageWidth,
                    Mathf.Abs(ray.y) * extent / imageHeight) * 1.01f);
            }
            return scale;
        }

        public Vector3? PhotographyNativeBackgroundOffset => dynamicPresentation?.PhotographyNativeBackgroundOffset;
        public void BeginPhotographyBackgroundState() => dynamicPresentation?.BeginPhotographyBackgroundState();
        public void BeginPhotographyPlacement(float[] centimeters) => dynamicPresentation?.BeginPhotographyPlacement(centimeters);
        public void EndPhotographyPlacement() => dynamicPresentation?.EndPhotographyPlacement();
        public void BeginNativePhotographyCoordinates() => dynamicPresentation?.BeginNativePhotographyCoordinates();
        public void EndNativePhotographyCoordinates() => dynamicPresentation?.EndNativePhotographyCoordinates();
        public void ObserveDirectPhotographyCamera(uint selector) =>
            dynamicPresentation?.ObserveDirectRoomCamera(unchecked((short)selector));
        public const int PhotographyAuxiliaryLayer = 29;
        private Func<DateTime?> photographyScriptClock;
        private DateTime? photographyBackgroundClock;
        private uint photographyBackgroundWeather;

        public void BindPhotographyScriptClock(Func<DateTime?> clock) => photographyScriptClock = clock;

        // Snapshot the script date and the post-5b0de8 weather of this background
        // request; asynchronous/lazy room loading must not use a later wall clock.
        private void CapturePhotographyBackgroundContext()
        {
            photographyBackgroundClock = photographyScriptClock?.Invoke();
            photographyBackgroundWeather = (uint)nativeLightingEnvironment;
        }

        public Task PreparePhotographyAuxiliaryAsync(short cameraSelector)
        {
            var scene = dynamicPresentation?.CurrentScene;
            if (scene == null || (uint)scene.Native.scene_type >= 9) return Task.CompletedTask;
            if (!photographyBackgroundClock.HasValue)
                throw new InvalidOperationException("摄影房间缺少原背景时间。");
            return dynamicPresentation.PrepareRoomAuxiliaryAsync(photographyBackgroundClock.Value,
                photographyBackgroundWeather, cameraSelector, PhotographyAuxiliaryLayer);
        }

        public void SetPhotographyAuxiliaryCamera(uint selector) =>
            dynamicPresentation?.SetRoomAuxiliaryCamera(unchecked((short)selector));
        public void SetPhotographyAuxiliaryScreen(bool visible) =>
            dynamicPresentation?.SetRoomAuxiliaryScreen(1, visible);
        public IReadOnlyList<Renderer> PhotographyAuxiliaryDraws =>
            dynamicPresentation?.GetRoomAuxiliaryDraws(1) ?? Array.Empty<Renderer>();
        public Transform PhotographyAuxiliaryTransform => dynamicPresentation?.GetRoomAuxiliaryTransform(1);
    }
}
