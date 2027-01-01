using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    internal sealed class LovePlusWindowScrollView : ScrollRect
    {
        private const double IndicatorFadeSeconds = .18;
        private CanvasGroup indicator;
        private RectTransform indicatorThumb;
        private double lastMotion = double.NegativeInfinity;

        internal static ScrollRect Create(RectTransform window, float contentHeight, float topInset, float bottomInset,
            float scrollbarRightInset, float horizontalInset = 17f)
        {
            if (!(contentHeight >= 0) || float.IsInfinity(contentHeight))
                throw new System.ArgumentOutOfRangeException(nameof(contentHeight));

            var viewport = Child(window, "Window Scroll Viewport");
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(horizontalInset, bottomInset);
            viewport.offsetMax = new Vector2(-horizontalInset, -topInset);
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();

            var content = Child(viewport, "Window Scroll Content");
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(.5f, 1);
            content.sizeDelta = new Vector2(0, contentHeight);
            content.anchoredPosition = Vector2.zero;

            var track = Child(window, "Window Scrollbar");
            track.anchorMin = Vector2.right;
            track.anchorMax = Vector2.one;
            const float trackWidth = 4;
            track.offsetMin = new Vector2(-scrollbarRightInset - trackWidth, bottomInset);
            track.offsetMax = new Vector2(-scrollbarRightInset, -topInset);
            var group = track.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
            group.interactable = false;
            group.blocksRaycasts = false;

            var rail = track.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            rail.Configure(2);
            rail.color = new Color32(170, 170, 170, 80);
            rail.raycastTarget = false;
            var handle = Child(track, "Handle");
            handle.anchorMin = Vector2.zero;
            handle.anchorMax = Vector2.one;
            handle.offsetMin = handle.offsetMax = Vector2.zero;
            var thumb = handle.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            thumb.Configure(2);
            thumb.color = new Color32(170, 170, 170, 245);
            thumb.raycastTarget = false;

            var scroll = viewport.gameObject.AddComponent<LovePlusWindowScrollView>();
            scroll.indicator = group;
            scroll.indicatorThumb = handle;
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = MovementType.Clamped;
            scroll.scrollSensitivity = 25;
            return scroll;
        }

        public override void OnScroll(PointerEventData data)
        {
            if (!IsActive()) return;
            var before = content.anchoredPosition.y;
            base.OnScroll(data);
            ShowOnMotion(before);
        }

        public override void OnDrag(PointerEventData data)
        {
            if (!IsActive()) return;
            var before = content.anchoredPosition.y;
            base.OnDrag(data);
            ShowOnMotion(before);
        }

        protected override void LateUpdate()
        {
            if (!IsActive()) return;
            var before = content.anchoredPosition.y;
            var coasting = velocity.y != 0;
            base.LateUpdate();
            if (coasting) ShowOnMotion(before);
            UpdateIndicator(Time.unscaledTimeAsDouble);
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            StopMovement();
            HideIndicator();
        }

        protected override void OnDisable()
        {
            HideIndicator();
            base.OnDisable();
        }

        private bool CanScroll => viewport.rect.height > 0 && content.rect.height > viewport.rect.height;

        private void ShowOnMotion(float before)
        {
            if (!IsActive() || !CanScroll || Mathf.Approximately(before, content.anchoredPosition.y)) return;
            lastMotion = Time.unscaledTimeAsDouble;
            var size = viewport.rect.height / content.rect.height;
            var start = Mathf.Clamp01(verticalNormalizedPosition) * (1 - size);
            indicatorThumb.anchorMin = new Vector2(0, start);
            indicatorThumb.anchorMax = new Vector2(1, start + size);
            indicator.alpha = 1;
        }

        private void UpdateIndicator(double now)
        {
            indicator.alpha = CanScroll ? Mathf.Clamp01(1 - (float)((now - lastMotion) / IndicatorFadeSeconds)) : 0;
        }

        private void HideIndicator()
        {
            lastMotion = double.NegativeInfinity;
            if (indicator != null) indicator.alpha = 0;
        }

        private static RectTransform Child(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }
    }
}
