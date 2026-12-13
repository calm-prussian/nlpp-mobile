using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Mail frame, translucent header and square pattern in logical UI pixels.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusMailComposePanelGraphic : MaskableGraphic
    {
        internal const float BorderThickness = 3;
        internal const float DividerThickness = 1;
        internal const float HeaderHeight = 36;
        internal static readonly Color32 FrameColor = new Color32(186, 186, 186, 255);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            const float radius = 8;
            const float step = .5f;
            var inner = Rect.MinMaxRect(rect.xMin + BorderThickness, rect.yMin + BorderThickness,
                rect.xMax - BorderThickness, rect.yMax - BorderThickness);
            var divider = rect.yMax - HeaderHeight;
            // Non-overlapping strips: the opaque border never sits behind the fill.
            for (var y = rect.yMin; y < rect.yMax; y += step)
            {
                var height = Mathf.Min(step, rect.yMax - y);
                var sampleY = y + height / 2;
                var outerInset = Inset(rect, radius, sampleY);
                var left = rect.xMin + outerInset;
                var right = rect.xMax - outerInset;
                if (sampleY < inner.yMin || sampleY >= inner.yMax)
                {
                    Quad(new Rect(left, y, right - left, height), FrameColor);
                    continue;
                }
                var innerInset = Inset(inner, radius - BorderThickness, sampleY);
                var innerLeft = inner.xMin + innerInset;
                var innerRight = inner.xMax - innerInset;
                Quad(new Rect(left, y, innerLeft - left, height), FrameColor);
                Quad(new Rect(innerLeft, y, innerRight - innerLeft, height), sampleY >= divider
                    ? new Color(.88f, .88f, .88f, .56f) : new Color(.66f, .68f, .71f, .36f));
                Quad(new Rect(innerRight, y, right - innerRight, height), FrameColor);
            }
            const float square = 3;
            for (var y = inner.yMin + 1.5f; y + square <= divider - DividerThickness / 2; y += 5)
            for (var x = inner.xMin + 1.5f; x + square < inner.xMax - 1; x += 5)
                Quad(new Rect(x, y, square, square), new Color(1, 1, 1, .60f));
            Quad(new Rect(inner.xMin, divider - DividerThickness / 2, inner.width, DividerThickness), FrameColor);

            void Quad(Rect area, Color tint)
            {
                if (area.width <= 0 || area.height <= 0) return;
                var start = mesh.currentVertCount;
                mesh.AddVert(new Vector2(area.xMin, area.yMin), tint * color, Vector2.zero);
                mesh.AddVert(new Vector2(area.xMin, area.yMax), tint * color, Vector2.zero);
                mesh.AddVert(new Vector2(area.xMax, area.yMax), tint * color, Vector2.zero);
                mesh.AddVert(new Vector2(area.xMax, area.yMin), tint * color, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start, start + 2, start + 3);
            }
        }

        private static float Inset(Rect rect, float radius, float y)
        {
            var edge = Mathf.Min(y - rect.yMin, rect.yMax - y);
            return edge >= radius ? 0 : radius - Mathf.Sqrt(Mathf.Max(0,
                radius * radius - (radius - edge) * (radius - edge)));
        }
    }
}
