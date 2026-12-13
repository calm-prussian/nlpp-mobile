using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusLplusBubbleGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            Vector2 Point(float x, float y) => new Vector2(rect.xMin + x / 128 * rect.width, rect.yMin + y / 32 * rect.height);
            void Vertex(float x, float y, Color tint) => mesh.AddVert(Point(x, y), tint * color, Vector2.zero);
            var edge = new Color32(76, 80, 80, 255);
            Vertex(57, 9, edge); Vertex(64, 0, edge); Vertex(71, 9, edge); mesh.AddTriangle(0, 1, 2);
            // The original 128x32 body includes its tail; the caption and hit
            // rect sit four units above this canvas's center.
            const int steps = 80;
            var start = mesh.currentVertCount;
            for (var i = 0; i <= steps; i++)
            {
                var angle = i * Mathf.PI * 2 / steps;
                var right = Mathf.Cos(angle) >= 0;
                var center = right ? 116 : 12;
                Vertex(center + Mathf.Cos(angle) * 12, 20 + Mathf.Sin(angle) * 12, edge);
                Vertex(center + Mathf.Cos(angle) * 10.6f, 20 + Mathf.Sin(angle) * 10.6f, edge);
                if (i > 0)
                {
                    var p = start + (i - 1) * 2; var n = p + 2;
                    mesh.AddTriangle(p, n, n + 1); mesh.AddTriangle(p, n + 1, p + 1);
                }
            }
            var middle = mesh.currentVertCount;
            var fill = new Color(1, 1, 1, .78f);
            Vertex(64, 20, fill);
            for (var i = 0; i <= steps; i++)
            {
                var angle = i * Mathf.PI * 2 / steps;
                Vertex((Mathf.Cos(angle) >= 0 ? 116 : 12) + Mathf.Cos(angle) * 10.6f,
                    20 + Mathf.Sin(angle) * 10.6f, fill);
                if (i > 0) mesh.AddTriangle(middle, middle + i, middle + i + 1);
            }
        }
    }
}
