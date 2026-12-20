using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public enum LovePlusAiTouchKind
    {
        None = 0,
        HeadTap = 1,
        HeadStroke = 2,
        FaceTouch = 3,
        ShoulderTap = 4,
        HandTouch = 5
    }

    /// <summary>
    /// Transparent background raycast target behind AI UI controls that forwards
    /// taps and gentle strokes on the 3D upper-body heroine to MCB skeleton hit resolution.
    /// </summary>
    public sealed class LovePlusAiTouchSurface : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        private Func<Vector2, byte> resolveRegion;
        private Action<LovePlusAiTouchKind, byte> onTouch;
        private Action onBackgroundTap;
        private Vector2 downPosition;
        private byte initialRegion;
        private byte strokeHeadHits;
        private float totalDragPixels;
        private bool tracking;
        private bool pointerActive;

        public static LovePlusAiTouchSurface Attach(Transform parent, Func<Vector2, byte> regionResolver,
            Action<LovePlusAiTouchKind, byte> handler, Action backgroundTapHandler = null)
        {
            var go = new GameObject("AI Character Touch Surface", typeof(RectTransform), typeof(Image), typeof(LovePlusAiTouchSurface));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var image = go.GetComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = true;

            var surface = go.GetComponent<LovePlusAiTouchSurface>();
            surface.resolveRegion = regionResolver;
            surface.onTouch = handler;
            surface.onBackgroundTap = backgroundTapHandler;
            return surface;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (resolveRegion == null || onTouch == null) return;
            pointerActive = true;
            downPosition = eventData.position;
            totalDragPixels = 0f;
            strokeHeadHits = 0;
            initialRegion = resolveRegion(eventData.position);
            tracking = initialRegion != 0;
            if (IsHeadRegion(initialRegion)) strokeHeadHits = 1;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!pointerActive || resolveRegion == null) return;
            totalDragPixels += eventData.delta.magnitude;
            if (!tracking) return;
            var current = resolveRegion(eventData.position);
            if (IsHeadRegion(current))
                strokeHeadHits = (byte)Mathf.Min(255, strokeHeadHits + 1);
            else if (initialRegion == 0 && current != 0)
                initialRegion = current;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!pointerActive || resolveRegion == null || onTouch == null) return;
            pointerActive = false;
            var wasTracking = tracking;
            tracking = false;
            var endRegion = resolveRegion(eventData.position);
            var effectiveRegion = initialRegion != 0 ? initialRegion : endRegion;
            if (!wasTracking || effectiveRegion == 0)
            {
                if (totalDragPixels < 22f)
                    onBackgroundTap?.Invoke();
                return;
            }

            var kind = ClassifyGesture(effectiveRegion, totalDragPixels, strokeHeadHits,
                Vector2.Distance(downPosition, eventData.position));
            if (kind != LovePlusAiTouchKind.None)
                onTouch(kind, effectiveRegion);
        }

        public static LovePlusAiTouchKind ClassifyGesture(byte region, float totalDragPixels, int headHits, float netDisplacement)
        {
            if (region == 0 || region >= 24) return LovePlusAiTouchKind.None;
            if (IsHeadRegion(region) || headHits >= 2)
                return totalDragPixels >= 28f ? LovePlusAiTouchKind.HeadStroke : LovePlusAiTouchKind.HeadTap;
            // Ignore accidental long screen swipes across torso/face.
            if (netDisplacement > 75f) return LovePlusAiTouchKind.None;
            if (IsFaceRegion(region)) return LovePlusAiTouchKind.FaceTouch;
            if (IsHandRegion(region)) return LovePlusAiTouchKind.HandTouch;
            return LovePlusAiTouchKind.ShoulderTap;
        }

        public static bool IsHeadRegion(byte region) =>
            region == 1 || region == 2 || region == 12 || region == 13;

        public static bool IsFaceRegion(byte region) =>
            region == 3 || region == 4 || region == 5 || region == 9 || region == 10 || region == 11;

        public static bool IsHandRegion(byte region) =>
            region == 22 || region == 23;
    }
}
