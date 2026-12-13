using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Independent solid end caps with straight inner cuts, a raised
    /// label joined to the top rule, and a thin bottom rule around the field.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusDatePowerRowGraphic : MaskableGraphic
    {
        private static readonly Color32[] Tabs = {
            new Color32(182, 235, 226, 255), new Color32(198, 225, 163, 255),
            new Color32(255, 220, 141, 255), new Color32(205, 179, 231, 255) };
        private int axis;
        public void Configure(int value) { axis = value; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0) return;
            var left = rect.xMin;
            var right = rect.xMax;
            var top = rect.yMax;
            var fieldLeft = left + 9;
            var fieldRight = right - 5;
            var white = new Color(1, 1, 1, color.a);
            var fieldTop = new Color32(23, 23, 23, 255);
            var fieldBottom = new Color32(108, 108, 108, 255);
            Gradient(mesh, new Vector2(fieldLeft, top - 10), new Vector2(fieldRight, top - 10),
                new Vector2(fieldRight, top - 41.5f), new Vector2(fieldLeft, top - 41.5f),
                fieldTop, fieldBottom, color.a);
            // The left arc begins at the label's upper border; the smaller
            //right arc begins at the horizontal rule's upper border.
            EndCap(mesh, Rect.MinMaxRect(left, top - 44, right, top), 9, true, white);
            EndCap(mesh, Rect.MinMaxRect(left, top - 44, right, top - 7), 5, false, white);
            // The label starts vertically above the straight inner face of
            // the left cap. Only its right shoulder slopes into the top rule.
            LovePlusDatePreparationGeometry.Quad(mesh,
                new Vector2(fieldLeft, top), new Vector2(left + 70, top),
                new Vector2(left + 77, top - 10), new Vector2(fieldLeft, top - 10), white);
            LovePlusDatePreparationGeometry.Quad(mesh,
                new Vector2(fieldLeft, top - 7), new Vector2(fieldRight, top - 7),
                new Vector2(fieldRight, top - 10), new Vector2(fieldLeft, top - 10), white);
            var tab = (Color)Tabs[axis]; tab.a *= color.a;
            LovePlusDatePreparationGeometry.Quad(mesh,
                new Vector2(fieldLeft, top - 1), new Vector2(left + 69, top - 1),
                new Vector2(left + 75, top - 9), new Vector2(fieldLeft, top - 9), tab);
            LovePlusDatePreparationGeometry.Quad(mesh,
                new Vector2(fieldLeft, top - 41.5f), new Vector2(fieldRight, top - 41.5f),
                new Vector2(fieldRight, top - 44), new Vector2(fieldLeft, top - 44), white);
        }

        private static void EndCap(VertexHelper mesh, Rect rect, float width, bool left, Color tint)
        {
            var previous = -1;
            var clear = tint; clear.a = 0;
            for (var step = 0; step <= 40; step++)
            {
                var fraction = step / 40f;
                var vertical = 2 * fraction - 1;
                var extension = width * Mathf.Sqrt(Mathf.Max(0, 1 - vertical * vertical));
                var cut = left ? rect.xMin + width : rect.xMax - width;
                var y = Mathf.Lerp(rect.yMax, rect.yMin, fraction);
                var row = mesh.currentVertCount;
                if (left)
                {
                    mesh.AddVert(new Vector2(cut - extension - .22f, y), clear, Vector2.zero);
                    mesh.AddVert(new Vector2(cut - extension, y), tint, Vector2.zero);
                    mesh.AddVert(new Vector2(cut, y), tint, Vector2.zero);
                }
                else
                {
                    mesh.AddVert(new Vector2(cut, y), tint, Vector2.zero);
                    mesh.AddVert(new Vector2(cut + extension, y), tint, Vector2.zero);
                    mesh.AddVert(new Vector2(cut + extension + .22f, y), clear, Vector2.zero);
                }
                if (previous >= 0)
                    for (var column = 0; column < 2; column++)
                    {
                        mesh.AddTriangle(previous + column, previous + column + 1, row + column + 1);
                        mesh.AddTriangle(previous + column, row + column + 1, row + column);
                    }
                previous = row;
            }
        }

        private static void Gradient(VertexHelper mesh, Vector2 topLeft, Vector2 topRight,
            Vector2 bottomRight, Vector2 bottomLeft, Color top, Color bottom, float opacity)
        {
            var i = mesh.currentVertCount;
            top.a *= opacity; bottom.a *= opacity;
            mesh.AddVert(topLeft, top, Vector2.zero); mesh.AddVert(topRight, top, Vector2.zero);
            mesh.AddVert(bottomRight, bottom, Vector2.zero); mesh.AddVert(bottomLeft, bottom, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2); mesh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
