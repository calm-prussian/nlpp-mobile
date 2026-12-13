using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Resolution-independent redraws of the original gallery action symbols.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusGalleryActionIcon : MaskableGraphic
    {
        public bool Slideshow { get; set; }
        private static readonly Color32 Edge = new Color32(104, 132, 139, 255);
        private static readonly Color32 Pale = new Color32(219, 232, 235, 255);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (Slideshow)
            {
                Box(2, 4, 30, 28, Edge);
                Box(3.2f, 8.2f, 28.8f, 23.8f, Pale);
                Box(4.2f, 9.2f, 27.8f, 22.8f, new Color32(147, 172, 181, 255));
                for (var i = 0; i < 6; i++)
                {
                    var x = 3.4f + i * 4.5f;
                    Box(x, 5.3f, x + 3.2f, 7.1f, Color.white);
                    Box(x, 24.9f, x + 3.2f, 26.7f, Color.white);
                }
                Polygon(Color.white, new Vector2(12, 10.7f), new Vector2(22, 16), new Vector2(12, 21.3f));
            }
            else
            {
                Box(1.5f, 8, 24.5f, 29, Edge);
                Box(2.7f, 9.2f, 23.3f, 27.8f, Color.white);
                Box(4.5f, 5, 27.5f, 26, Edge);
                Box(5.7f, 6.2f, 26.3f, 24.8f, Pale);
                Box(7, 7.5f, 25, 23.5f, new Color32(159, 183, 190, 255));
                Line(new Vector2(20.4f, 10.6f), new Vector2(28.6f, 2.4f), 5, Color.white);
                Line(new Vector2(20.4f, 10.6f), new Vector2(28.6f, 2.4f), 3.2f, Edge);
                Disc(new Vector2(16, 16), 9, Color.white);
                Disc(new Vector2(16, 16), 7.7f, Edge);
                Disc(new Vector2(16, 16), 5.7f, Color.white);
                Disc(new Vector2(16, 16), 4.5f, Pale);
            }

            void Box(float left, float bottom, float right, float top, Color tint) =>
                Polygon(tint, new Vector2(left, bottom), new Vector2(right, bottom), new Vector2(right, top), new Vector2(left, top));

            void Line(Vector2 start, Vector2 end, float width, Color tint)
            {
                var delta = (end - start).normalized;
                var normal = new Vector2(-delta.y, delta.x) * width / 2;
                Polygon(tint, start - normal, end - normal, end + normal, start + normal);
            }

            void Disc(Vector2 center, float radius, Color tint)
            {
                var points = new Vector2[64];
                for (var i = 0; i < points.Length; i++)
                {
                    var angle = i * Mathf.PI * 2 / points.Length;
                    points[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                }
                Polygon(tint, points);
            }

            void Polygon(Color tint, params Vector2[] points)
            {
                var first = mesh.currentVertCount;
                var rect = rectTransform.rect;
                foreach (var point in points)
                    mesh.AddVert(new Vector3(rect.xMin + point.x / 32 * rect.width,
                        rect.yMin + point.y / 32 * rect.height), tint, Vector2.zero);
                for (var i = 1; i < points.Length - 1; i++) mesh.AddTriangle(first, first + i, first + i + 1);
            }
        }
    }
}
