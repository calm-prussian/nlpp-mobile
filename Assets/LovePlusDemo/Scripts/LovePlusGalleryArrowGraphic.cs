using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Shared, resolution-independent gallery navigation arrow.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusGalleryArrowGraphic : MaskableGraphic
    {
        public bool PointsRight { get; private set; }

        public void Configure(bool pointsRight)
        {
            PointsRight = pointsRight;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Disc(new Vector2(14, 13.4f), 13.5f, new Color32(80, 91, 91, 32));
            Disc(new Vector2(14, 14), 13, new Color32(150, 165, 165, 255));
            Disc(new Vector2(14, 14), 11.6f, Color.white);
            var first = mesh.currentVertCount;
            var tint = new Color32(67, 78, 79, 255);
            // Center the triangle's centroid on the ring.
            var direction = PointsRight ? 1 : -1;
            var baseX = 14 - 3 * direction;
            Vertex(new Vector2(14 + 6 * direction, 14), tint);
            Vertex(new Vector2(baseX, 8.2f), tint);
            Vertex(new Vector2(baseX, 19.8f), tint);
            mesh.AddTriangle(first, first + 1, first + 2);

            void Disc(Vector2 center, float radius, Color tint)
            {
                const int segments = 96;
                var start = mesh.currentVertCount;
                Vertex(center, tint);
                for (var i = 0; i <= segments; i++)
                {
                    var angle = i * Mathf.PI * 2 / segments;
                    Vertex(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, tint);
                    if (i > 0) mesh.AddTriangle(start, start + i, start + i + 1);
                }
            }

            void Vertex(Vector2 point, Color tint)
            {
                var rect = rectTransform.rect;
                mesh.AddVert(new Vector3(rect.xMin + point.x / 28 * rect.width,
                    rect.yMin + point.y / 28 * rect.height), tint * color, Vector2.zero);
            }
        }
    }
}
