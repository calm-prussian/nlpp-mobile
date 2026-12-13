using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Aspect-preserving CG viewport with bounded, focal-point-preserving pinch and drag.</summary>
    public sealed class LovePlusGalleryImageViewport : MonoBehaviour, IDragHandler, IScrollHandler
    {
        private RawImage image;
        private Vector2 fittedSize;
        private Vector2 pan;
        private int firstFinger = -1;
        private int secondFinger = -1;
        private Vector2 previousMidpoint;
        private float previousDistance;
        public float Zoom { get; private set; } = 1;
        public Vector2 PanOffset => pan;
        public bool AllowZoom { get; set; } = true;
        private RectTransform Viewport => (RectTransform)transform;

        public void Configure(Texture texture, Rect uv, Vector2 displaySize,
            bool fillViewport = false, bool preserveView = false, bool fitWidth = false)
        {
            if (image == null)
            {
                var rect = LovePlusGalleryMenuStyle.Rect("CG Image", transform, Vector2.zero, Vector2.zero);
                image = rect.gameObject.AddComponent<RawImage>();
                image.raycastTarget = false;
            }
            image.texture = texture;
            image.uvRect = uv;
            var available = Viewport.rect.size;
            var scale = fitWidth ? available.x / displaySize.x : fillViewport
                ? Mathf.Max(available.x / displaySize.x, available.y / displaySize.y)
                : Mathf.Min(available.x / displaySize.x, available.y / displaySize.y);
            var previousSize = fittedSize;
            fittedSize = displaySize * scale;
            if (preserveView)
            {
                pan = new Vector2(
                    previousSize.x > 0 ? pan.x * fittedSize.x / previousSize.x : 0,
                    previousSize.y > 0 ? pan.y * fittedSize.y / previousSize.y : 0);
                ApplyTransform();
            }
            else ResetView();
        }

        public void ResetView()
        {
            Zoom = 1;
            pan = Vector2.zero;
            firstFinger = secondFinger = -1;
            ApplyTransform();
        }

        public void ApplyGesture(Vector2 previousFocus, Vector2 focus, float factor)
        {
            if (!AllowZoom || image == null || factor <= 0 || float.IsNaN(factor)) return;
            var next = Mathf.Clamp(Zoom * factor, 1, 4);
            pan = focus - (previousFocus - pan) * (next / Zoom);
            Zoom = next;
            ApplyTransform();
        }

        private void ApplyTransform()
        {
            if (image == null) return;
            var limit = Vector2.Max(Vector2.zero, (fittedSize * Zoom - Viewport.rect.size) / 2);
            pan = new Vector2(Mathf.Clamp(pan.x, -limit.x, limit.x), Mathf.Clamp(pan.y, -limit.y, limit.y));
            image.rectTransform.sizeDelta = fittedSize * Zoom;
            image.rectTransform.anchoredPosition = pan;
        }

        public void OnDrag(PointerEventData data)
        {
            if (!AllowZoom || Input.touchCount > 1 || firstFinger >= 0) return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Viewport, data.position - data.delta, data.pressEventCamera, out var before);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Viewport, data.position, data.pressEventCamera, out var after);
            ApplyGesture(before, after, 1);
        }

        public void OnScroll(PointerEventData data)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Viewport, data.position, data.enterEventCamera, out var focus);
            ApplyGesture(focus, focus, Mathf.Pow(1.15f, data.scrollDelta.y));
        }

        private void Update()
        {
            if (!AllowZoom || Input.touchCount != 2)
            {
                firstFinger = secondFinger = -1;
                return;
            }
            var a = Input.GetTouch(0);
            var b = Input.GetTouch(1);
            var canvas = GetComponentInParent<Canvas>();
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Viewport, a.position, camera, out var localA);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(Viewport, b.position, camera, out var localB);
            var midpoint = (localA + localB) / 2;
            var distance = Vector2.Distance(localA, localB);
            if (firstFinger != a.fingerId || secondFinger != b.fingerId)
            {
                if (!Viewport.rect.Contains(localA) || !Viewport.rect.Contains(localB)) return;
                firstFinger = a.fingerId;
                secondFinger = b.fingerId;
            }
            else if (previousDistance > .01f) ApplyGesture(previousMidpoint, midpoint, distance / previousDistance);
            previousMidpoint = midpoint;
            previousDistance = distance;
        }
    }
}
