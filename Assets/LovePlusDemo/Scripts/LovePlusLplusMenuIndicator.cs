using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Independent L+ navigation / lamp layers; never depends on a font glyph.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusLplusMenuIndicator : MaskableGraphic
    {
        public enum Kind { Navigation, Off, On }
        public Kind Mode { get; private set; }
        public void Configure(Kind mode) { Mode = mode; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0) return;
            var cyan = LovePlusLplusMenuFrame.NativeCyan;
            Disc(10, Color.white);
            Disc(8.3f, Mode == Kind.On ? Color.black : cyan);
            if (Mode == Kind.Navigation)
            {
                // Hollow left chevron, matching the original flipped Icn pane.
                Stroke(new Vector2(11.5f, 5.6f), new Vector2(7.2f, 10), 2.2f, Color.white);
                Stroke(new Vector2(7.2f, 10), new Vector2(11.5f, 14.4f), 2.2f, Color.white);
            }
            else if (Mode == Kind.On)
            {
                Disc(6.6f, new Color32(0, 122, 24, 255));
                Disc(5.7f, new Color32(0, 214, 39, 255));
                Disc(4.7f, new Color32(0, 255, 46, 255));
                Disc(3.4f, new Color32(75, 255, 101, 255), new Vector2(9.2f, 11.1f));
            }
            else
            {
                Disc(6.3f, new Color32(204, 201, 171, 255));
                Disc(5.3f, new Color32(237, 236, 214, 255));
                Disc(4.1f, new Color32(247, 247, 231, 255));
            }

            void Vertex(Vector2 point, Color tint)
                => mesh.AddVert(new Vector2(rect.xMin + point.x / 20 * rect.width,
                    rect.yMin + point.y / 20 * rect.height), tint * color, Vector2.zero);
            void Disc(float radius, Color tint, Vector2? at = null)
            {
                var center = at ?? new Vector2(10, 10);
                var start = mesh.currentVertCount; Vertex(center, tint);
                const int segments = 80;
                for (var i = 0; i <= segments; i++)
                {
                    var angle = i * Mathf.PI * 2 / segments;
                    Vertex(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius, tint);
                    if (i > 0) mesh.AddTriangle(start, start + i, start + i + 1);
                }
            }
            void Stroke(Vector2 from, Vector2 to, float width, Color tint)
            {
                var normal = Vector2.Perpendicular((to - from).normalized) * (width / 2);
                var start = mesh.currentVertCount;
                Vertex(from + normal, tint); Vertex(to + normal, tint);
                Vertex(to - normal, tint); Vertex(from - normal, tint);
                mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
            }
        }
    }
}
