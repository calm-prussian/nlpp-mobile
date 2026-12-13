using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Reference-redrawn plate, not an enlarged low-resolution texture.
    /// The title shoulder and end caps retain their dimensions as width changes.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusResultPlateGraphic : MaskableGraphic
    {
        public const float BorderWidth = 1f;
        private static readonly Color32 BorderColor = new Color32(137, 141, 141, 255);
        protected override void OnPopulateMesh(VertexHelper helper)
        {
            helper.Clear();
            var r = rectTransform.rect;
            var points = new List<Vector2>();
            var top = r.yMax - 8f;
            points.Add(new Vector2(r.xMin + 10f, r.yMax));
            points.Add(new Vector2(r.xMin + 66f, r.yMax));
            points.Add(new Vector2(r.xMin + 71f, top));
            points.Add(new Vector2(r.xMax - 8f, top));
            for (var i = 0; i <= 12; i++)
            {
                var angle = (90f - i * 15f) * Mathf.Deg2Rad;
                points.Add(new Vector2(r.xMax - 8f + Mathf.Cos(angle) * 8f,
                    (top + r.yMin) * .5f + Mathf.Sin(angle) * (top - r.yMin) * .5f));
            }
            points.Add(new Vector2(r.xMin + 10f, r.yMin));
            for (var i = 0; i <= 12; i++)
            {
                var angle = (-90f - i * 15f) * Mathf.Deg2Rad;
                points.Add(new Vector2(r.xMin + 10f + Mathf.Cos(angle) * 10f,
                    r.center.y + Mathf.Sin(angle) * r.height * .5f));
            }
            // Arc endpoints share adjacent straight-edge vertices.
            for (var i = points.Count - 1; i > 0; i--)
                if ((points[i] - points[i - 1]).sqrMagnitude < .0001f) points.RemoveAt(i);
            if ((points[0] - points[points.Count - 1]).sqrMagnitude < .0001f)
                points.RemoveAt(points.Count - 1);
            AddPolygon(helper, points, r, BorderColor);
            var inner = new List<Vector2>(points.Count);
            for (var i = 0; i < points.Count; i++)
            {
                var incoming = (points[i] - points[(i + points.Count - 1) % points.Count]).normalized;
                var outgoing = (points[(i + 1) % points.Count] - points[i]).normalized;
                var a = new Vector2(incoming.y, -incoming.x);
                var b = new Vector2(outgoing.y, -outgoing.x);
                inner.Add(points[i] + (a + b) * (BorderWidth / Mathf.Max(.01f, 1f + Vector2.Dot(a, b))));
            }
            AddPolygon(helper, inner, r, color);
        }

        private static void AddPolygon(VertexHelper helper, List<Vector2> points, Rect r, Color tint)
        {
            var start = helper.currentVertCount;
            helper.AddVert(new Vector2(r.xMin + 48f, r.center.y), tint, Vector2.zero);
            foreach (var point in points) helper.AddVert(point, tint, Vector2.zero);
            for (var i = 0; i < points.Count; i++)
                helper.AddTriangle(start, start + i + 1, start + (i + 1) % points.Count + 1);
        }
    }
}
