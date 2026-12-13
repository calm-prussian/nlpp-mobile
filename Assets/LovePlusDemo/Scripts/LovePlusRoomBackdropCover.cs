using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Keeps the upright/sideways room sprite covering the full viewport, including resize frames.</summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class LovePlusRoomBackdropCover : MonoBehaviour
    {
        private Image image;
        private Vector2 previousSize;
        private Sprite previousSprite;
        private float previousRotation;

        public void Initialize(Image value) { image = value; Refresh(); }
        private void OnRectTransformDimensionsChange() => Refresh();
        private void LateUpdate()
        {
            if (image == null) return;
            if (previousSize != ((RectTransform)transform).rect.size || previousSprite != image.sprite ||
                !Mathf.Approximately(previousRotation, image.rectTransform.localEulerAngles.z)) Refresh();
        }
        private void Refresh()
        {
            if (image == null) return;
            previousSize = ((RectTransform)transform).rect.size;
            previousSprite = image.sprite;
            previousRotation = image.rectTransform.localEulerAngles.z;
            Fit(image, (RectTransform)transform);
        }
        internal static void Fit(Image image, RectTransform viewport)
        {
            if (image == null || image.sprite == null || viewport == null) return;
            var source = image.sprite.rect.size;
            var area = viewport.rect.size;
            if (source.x <= 0 || source.y <= 0 || area.x <= 0 || area.y <= 0) return;
            // Bleed one physical pixel beneath the mask to avoid rounded
            // raster coordinates exposing a seam at the viewport's edges.
            var canvas = image.GetComponentInParent<Canvas>();
            area += Vector2.one * (2f / Mathf.Max(.01f, canvas == null ? 1 : canvas.scaleFactor));
            var rect = image.rectTransform;
            var quarterTurn = Mathf.Abs(Mathf.Sin(rect.localEulerAngles.z * Mathf.Deg2Rad)) > .5f;
            var scale = quarterTurn ? Mathf.Max(area.y / source.x, area.x / source.y)
                : Mathf.Max(area.x / source.x, area.y / source.y);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = source * scale;
        }
    }
}
