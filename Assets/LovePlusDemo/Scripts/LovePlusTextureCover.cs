using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    [RequireComponent(typeof(RawImage))]
    public sealed class LovePlusTextureCover : MonoBehaviour
    {
        private RawImage image;
        private Rect source;
        public void Configure(Rect sourceUv) { image = GetComponent<RawImage>(); source = sourceUv; Refresh(); }
        private void OnRectTransformDimensionsChange() => Refresh();
        private void Refresh()
        {
            if (image == null || image.texture == null || source.width <= 0 || source.height <= 0) return;
            var size = image.rectTransform.rect.size;
            if (size.x <= 0 || size.y <= 0) return;
            var uv = source;
            var original = image.texture.width * uv.width / (image.texture.height * uv.height);
            var target = size.x / size.y;
            if (original > target) { var width = uv.width * target / original; uv.x += (uv.width - width) / 2; uv.width = width; }
            else { var height = uv.height * original / target; uv.y += (uv.height - height) / 2; uv.height = height; }
            image.uvRect = uv;
        }
    }
}
