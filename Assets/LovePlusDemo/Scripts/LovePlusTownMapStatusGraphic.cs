using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Scalable redraws of the original map status symbols and level tab.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusTownMapStatusGraphic : MaskableGraphic
    {
        private int symbol;
        public void Configure(int value) { symbol = value; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            Vector2 P(float x, float y) => new Vector2(rect.xMin + x * rect.width / 20, rect.yMin + y * rect.height / 20);
            void Shape(Color tint, params Vector2[] points)
            {
                var first = mesh.currentVertCount;
                foreach (var point in points) mesh.AddVert(P(point.x, point.y), tint, Vector2.zero);
                for (var i = 1; i < points.Length - 1; i++) mesh.AddTriangle(first, first + i, first + i + 1);
            }
            void Stroke(float x, float y, float endX, float endY, float width, Color tint)
            {
                var a = new Vector2(x, y); var b = new Vector2(endX, endY);
                var d = (b - a).normalized; var n = new Vector2(-d.y, d.x) * width / 2;
                Shape(tint, a - n, a + n, b + n, b - n);
            }
            void Disk(float x, float y, float radius, Color tint)
            {
                var first = mesh.currentVertCount; mesh.AddVert(P(x, y), tint, Vector2.zero);
                const int count = 32;
                for (var i = 0; i <= count; i++)
                {
                    var a = i * Mathf.PI * 2 / count;
                    mesh.AddVert(P(x + radius * Mathf.Cos(a), y + radius * Mathf.Sin(a)), tint, Vector2.zero);
                }
                for (var i = 0; i < count; i++) mesh.AddTriangle(first, first + i + 1, first + i + 2);
            }
            var gold = new Color32(226, 176, 71, 255);
            var green = new Color32(126, 183, 153, 255);
            var cyan = new Color32(104, 188, 206, 255);
            var purple = new Color32(163, 124, 192, 255);
            switch (symbol)
            {
                case 0: // Sn: sensibility, painter's palette.
                    var palette = new List<Vector2>();
                    for (var i = 0; i <= 32; i++)
                    {
                        var a = i * Mathf.PI * 2 / 32;
                        palette.Add(new Vector2(10 + Mathf.Cos(a) * 8.5f, 10 + Mathf.Sin(a) * 6.6f));
                    }
                    Shape(gold, palette.ToArray());
                    Disk(13.8f, 7.6f, 2.8f, Color.white);
                    foreach (var point in new[] { new Vector2(5, 10), new Vector2(6.5f, 13.7f), new Vector2(10.5f, 14.5f), new Vector2(14.5f, 12.5f) })
                        Disk(point.x, point.y, 1.15f, Color.white);
                    Stroke(3, 2, 14.5f, 14, 1.3f, gold); break;
                case 1: // Kw: knowledge, graduation cap.
                    Shape(green, new Vector2(4, 9), new Vector2(4, 4), new Vector2(10, 2), new Vector2(16, 4), new Vector2(16, 9));
                    Shape(green, new Vector2(0, 12), new Vector2(10, 17), new Vector2(20, 12), new Vector2(10, 7));
                    Stroke(18.2f, 11.4f, 18.2f, 3.5f, 1, green); Disk(18.2f, 3, 1, green); break;
                case 2: // Mv: movement, running figure.
                    Disk(13, 16.5f, 2.2f, cyan);
                    Stroke(10, 13.2f, 7.7f, 7.8f, 3, cyan);
                    Stroke(10, 12.7f, 14.1f, 10.5f, 2.1f, cyan);
                    Stroke(14.1f, 10.5f, 17.6f, 12.2f, 1.8f, cyan);
                    Stroke(9.6f, 12.7f, 6.1f, 14, 2, cyan);
                    Stroke(6.1f, 14, 3.7f, 11.2f, 1.8f, cyan);
                    Stroke(8.4f, 8.8f, 12.4f, 6.2f, 2.4f, cyan);
                    Stroke(12.4f, 6.2f, 16.1f, 2.8f, 2.1f, cyan);
                    Stroke(8.2f, 8.8f, 5.8f, 4, 2.4f, cyan);
                    Stroke(5.8f, 4, 1.9f, 4.5f, 2.1f, cyan); break;
                case 3: // Cm: charm, two four-point sparkles.
                    void Star(float x, float y, float w, float h)
                    {
                        Shape(purple, new Vector2(x, y), new Vector2(x, y + h), new Vector2(x + w * .28f, y + h * .25f),
                            new Vector2(x + w, y), new Vector2(x + w * .28f, y - h * .25f),
                            new Vector2(x, y - h), new Vector2(x - w * .28f, y - h * .25f),
                            new Vector2(x - w, y), new Vector2(x - w * .28f, y + h * .25f), new Vector2(x, y + h));
                    }
                    Star(8, 11, 6, 9); Star(16, 5, 3.2f, 4.8f); break;
                case 4:
                case 5:
                    Shape(symbol == 4 ? new Color32(228, 110, 108, 255) : new Color32(101, 173, 219, 255),
                        new Vector2(2, symbol == 4 ? 2 : 18), new Vector2(18, symbol == 4 ? 2 : 18),
                        new Vector2(10, symbol == 4 ? 18 : 2)); break;
                case 6: // Original level0 is a round ring, rather than a font's narrow digit.
                    var center = rect.center;
                    const int segments = 48;
                    var radius = Mathf.Min(rect.width, rect.height) * .44f;
                    for (var i = 0; i < segments; i++)
                    {
                        var first = mesh.currentVertCount;
                        var a = i * Mathf.PI * 2 / segments; var b = (i + 1) * Mathf.PI * 2 / segments;
                        foreach (var point in new[] { center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius,
                            center + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius,
                            center + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * (radius - 1),
                            center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (radius - 1) })
                            mesh.AddVert(point, Color.black, Vector2.zero);
                        mesh.AddTriangle(first, first + 1, first + 2); mesh.AddTriangle(first, first + 2, first + 3);
                    }
                    break;
                case 7: // One connected level tab + progress frame, with a2px outline.
                    const float barHeight = 13;
                    const float barRadius = 6;
                    const float strokeWidth = 2;
                    var barTop = rect.yMin + barHeight;
                    var tabRight = rect.xMin + rect.width * .55f;
                    var points = new List<Vector2> { new Vector2(rect.xMin + barRadius, rect.yMin) };
                    void Curve(List<Vector2> path, Vector2 control, Vector2 to)
                    {
                        var from = path[path.Count - 1];
                        for (var step = 1; step <= 12; step++)
                        {
                            var t = step / 12f;
                            path.Add((1 - t) * (1 - t) * from + 2 * (1 - t) * t * control + t * t * to);
                        }
                    }
                    Curve(points, new Vector2(rect.xMin, rect.yMin), new Vector2(rect.xMin, rect.yMin + barRadius));
                    points.Add(new Vector2(rect.xMin, rect.yMax - 9));
                    Curve(points, new Vector2(rect.xMin, rect.yMax), new Vector2(rect.xMin + 10, rect.yMax));
                    points.Add(new Vector2(tabRight - 15, rect.yMax));
                    Curve(points, new Vector2(tabRight - 7, rect.yMax), new Vector2(tabRight - 3, barTop + 7));
                    points.Add(new Vector2(tabRight, barTop));
                    points.Add(new Vector2(rect.xMax - barRadius, barTop));
                    Curve(points, new Vector2(rect.xMax, barTop), new Vector2(rect.xMax, barTop - barRadius));
                    points.Add(new Vector2(rect.xMax, rect.yMin + barRadius));
                    Curve(points, new Vector2(rect.xMax, rect.yMin), new Vector2(rect.xMax - barRadius, rect.yMin));
                    var origin = mesh.currentVertCount;
                    foreach (var point in points) mesh.AddVert(point, Color.white, Vector2.zero);
                    for (var i = 1; i < points.Count - 1; i++) mesh.AddTriangle(origin, origin + i, origin + i + 1);
                    var border = new Color32(147, 147, 147, 255);
                    void Outline(List<Vector2> path, bool closed)
                    {
                        for (var i = 0; i < (closed ? path.Count : path.Count - 1); i++)
                        {
                            var a = path[i]; var b = path[(i + 1) % path.Count]; var d = (b - a).normalized;
                            var n = new Vector2(-d.y, d.x) * strokeWidth / 2;
                            var start = mesh.currentVertCount;
                            foreach (var point in new[] { a - n, a + n, b + n, b - n }) mesh.AddVert(point, border, Vector2.zero);
                            mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
                            // Round joins prevent subpixel cracks between the curved segments.
                            var joint = mesh.currentVertCount; mesh.AddVert(a, border, Vector2.zero);
                            for (var segment = 0; segment <= 12; segment++)
                            {
                                var angle = segment * Mathf.PI * 2 / 12;
                                mesh.AddVert(a + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * strokeWidth / 2, border, Vector2.zero);
                            }
                            for (var segment = 0; segment < 12; segment++) mesh.AddTriangle(joint, joint + segment + 1, joint + segment + 2);
                        }
                    }
                    Outline(points, true);
                    var divider = new List<Vector2> { new Vector2(rect.xMin, barTop - barRadius) };
                    Curve(divider, new Vector2(rect.xMin, barTop), new Vector2(rect.xMin + barRadius, barTop));
                    divider.Add(new Vector2(tabRight, barTop));
                    Outline(divider, false);
                    break;
            }
        }
    }
}
