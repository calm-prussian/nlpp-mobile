using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Aligns visible caption geometry in parent-local UI coordinates.</summary>
    public static class LovePlusTextGeometry
    {
        public static void AlignInk(Text text, Rect contentRect, Vector2 opticalOffset = default)
        {
            var rect = text.rectTransform;
            rect.sizeDelta = contentRect.size;
            rect.anchoredPosition = contentRect.center;
            text.alignment = TextAnchor.MiddleLeft;
            text.alignByGeometry = true;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            if (text.font == null || string.IsNullOrEmpty(text.text)) return;
            if (text.font.dynamic)
                text.font.RequestCharactersInTexture(text.text, text.fontSize, text.fontStyle);
            var generator = text.cachedTextGenerator;
            if (!generator.Populate(text.text, text.GetGenerationSettings(rect.rect.size))) return;
            var vertices = generator.verts;
            var count = vertices.Count - 4; // TextGenerator appends an unused quad.
            if (count <= 0) return;
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (var i = 0; i < count; i += 4)
            {
                if ((vertices[i].position - vertices[i + 2].position).sqrMagnitude < .0001f) continue;
                for (var j = 0; j < 4; j++)
                {
                    var point = (Vector2)vertices[i + j].position;
                    min = Vector2.Min(min, point);
                    max = Vector2.Max(max, point);
                }
            }
            if (float.IsInfinity(min.x)) return;
            var units = 1f / text.pixelsPerUnit;
            // Font-atlas padding is measured in generated pixels, just like
            // the vertices. Convert both by pixelsPerUnit on scaled canvases.
            rect.anchoredPosition = new Vector2(contentRect.xMin - min.x * units,
                contentRect.center.y - (min.y + max.y) * .5f * units) + opticalOffset * units;
        }
    }
}
