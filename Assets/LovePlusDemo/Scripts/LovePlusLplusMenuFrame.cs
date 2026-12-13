using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>05192 VO/VU frame: white caps, tinted L mask and translucent black B interior.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusLplusMenuFrame : MaskableGraphic
    {
        public static readonly Color32 NativeCyan = new Color32(169, 213, 214, 255);
        private bool highlighted;
        private const int Segments = 40;

        internal void SetHighlighted(bool value)
        {
            if (highlighted == value) return;
            highlighted = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0) return;
            var cyan = highlighted ? new Color32(113, 255, 255, 255) : NativeCyan;
            // Authored in the native 48-high strip. Caps retain their aspect
            // ratio while only the middle of the row stretches horizontally.
            Ring(new Shape(1, 44, 2, 8), new Shape(2, 42, 3, 7), new Color32(64, 64, 64, 100));
            Ring(new Shape(1.6f, 42.4f, 2.6f, 7), new Shape(2, 42, 3, 7), new Color32(230, 230, 230, 180));
            Ring(new Shape(2, 42, 3, 7), new Shape(4, 40, 5, 6), Color.white);
            Ring(new Shape(4, 40, 5, 6), new Shape(6, 38, 10, 6), cyan);
            Ring(new Shape(6, 38, 10, 6), new Shape(8, 36, 15, 5), Color.white);
            Fill(new Shape(8, 36, 15, 5), new Color32(0, 0, 0, 221));

            Vector2 Point(Shape shape, int index)
            {
                var onRight = index > Segments;
                var step = onRight ? index - Segments - 1 : index;
                var fraction = step / (float)Segments;
                if (onRight) fraction = 1 - fraction;
                var u = fraction * 2 - 1;
                var inset = shape.Inset + shape.Cap * (1 - Mathf.Sqrt(Mathf.Max(0, 1 - u * u)));
                var scale = rect.height / 48;
                return new Vector2(onRight ? rect.xMax - inset * scale : rect.xMin + inset * scale,
                    rect.yMax - Mathf.Lerp(shape.Top, shape.Bottom, fraction) * scale);
            }

            void Ring(Shape outer, Shape inner, Color tint)
            {
                var start = mesh.currentVertCount;
                var count = (Segments + 1) * 2;
                for (var i = 0; i < count; i++)
                {
                    mesh.AddVert(Point(outer, i), tint * color, Vector2.zero);
                    mesh.AddVert(Point(inner, i), tint * color, Vector2.zero);
                }
                for (var i = 0; i < count; i++)
                {
                    var a = start + i * 2; var b = start + (i + 1) % count * 2;
                    mesh.AddTriangle(a, b, b + 1); mesh.AddTriangle(a, b + 1, a + 1);
                }
            }

            void Fill(Shape shape, Color tint)
            {
                var start = mesh.currentVertCount;
                var count = (Segments + 1) * 2;
                mesh.AddVert(new Vector2(rect.center.x, rect.yMax - 22 * rect.height / 48), tint * color, Vector2.zero);
                for (var i = 0; i < count; i++) mesh.AddVert(Point(shape, i), tint * color, Vector2.zero);
                for (var i = 0; i < count; i++) mesh.AddTriangle(start, start + i + 1, start + (i + 1) % count + 1);
            }
        }

        private readonly struct Shape
        {
            public readonly float Top, Bottom, Inset, Cap;
            public Shape(float top, float bottom, float inset, float cap)
            { Top = top; Bottom = bottom; Inset = inset; Cap = cap; }
        }
    }
}
