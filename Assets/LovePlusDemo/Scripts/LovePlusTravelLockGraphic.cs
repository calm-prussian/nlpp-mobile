using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Resolution-independent redraw of the gallery's gray padlock.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class LovePlusTravelLockGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
            var rect = GetPixelAdjustedRect();
            Vector2 Point(float x, float y) => new Vector2(rect.xMin + rect.width * x, rect.yMin + rect.height * y);
            void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
            {
                var offset = vertices.currentVertCount;
                vertices.AddVert(a, tint, Vector2.zero);
                vertices.AddVert(b, tint, Vector2.zero);
                vertices.AddVert(c, tint, Vector2.zero);
                vertices.AddVert(d, tint, Vector2.zero);
                vertices.AddTriangle(offset, offset + 1, offset + 2);
                vertices.AddTriangle(offset, offset + 2, offset + 3);
            }
            void Arc(float x, float y, float outer, float inner, float angle, float sweep, Color tint)
            {
                const int steps = 16;
                Vector2 Across(float theta, float radius) => Point(x + Mathf.Cos(theta) * radius, y + Mathf.Sin(theta) * radius);
                for (var i = 0; i < steps; i++)
                {
                    var a = angle + sweep * i / steps;
                    var b = angle + sweep * (i + 1) / steps;
                    Quad(Across(a, outer), Across(a, inner), Across(b, inner), Across(b, outer), tint);
                }
            }
            Arc(.5f, .62f, .37f, .25f, 0, Mathf.PI, color);
            Quad(Point(.04f, .04f), Point(.96f, .04f), Point(.96f, .68f), Point(.04f, .68f), color);
            Arc(.5f, .46f, .105f, 0f, 0f, Mathf.PI * 2f, Color.white);
            Quad(Point(.466f, .17f), Point(.534f, .17f), Point(.534f, .46f), Point(.466f, .46f), Color.white);
        }
    }
}
