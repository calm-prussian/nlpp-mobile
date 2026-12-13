using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    // Feature skins retain the common option's shallow circular end profile.
    // Section headings keep its proportional border; value/reward plates use
    // a single borderless face. The common option component is unchanged.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusDatePreparationPlateGraphic : MaskableGraphic
    {
        private Color face = Color.white;
        private bool bordered = true;
        public void Configure(Color fill, bool hasBorder = true)
        { face = fill; bordered = hasBorder; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0) return;
            var scale = rect.height / 37f;
            if (!bordered)
            {
                LovePlusDatePreparationGeometry.Face(mesh, rect, 3 * scale, 6.5f * scale, face, face, color.a);
                return;
            }
            LovePlusDatePreparationGeometry.Face(mesh, rect, 3 * scale, 6.5f * scale,
                new Color32(208, 208, 208, 255), new Color32(208, 208, 208, 255), color.a);
            var inner = Rect.MinMaxRect(rect.xMin + 3.4f * scale, rect.yMin + 3 * scale,
                rect.xMax - 3.4f * scale, rect.yMax - 3 * scale);
            LovePlusDatePreparationGeometry.Face(mesh, inner, 3 * scale, 4.8f * scale, face, face, color.a);
        }
    }

    internal static class LovePlusDatePreparationGeometry
    {
        internal static void Face(VertexHelper mesh, Rect rect, float inset, float capDepth,
            Color top, Color bottom, float opacity)
        {
            var half = rect.height / 2;
            var radius = (half * half + capDepth * capDepth) / (2 * capDepth);
            var previous = -1;
            const float feather = .22f;
            for (var i = 0; i <= 40; i++)
            {
                var fraction = i / 40f;
                var y = (2 * fraction - 1) * half;
                var cut = radius - Mathf.Sqrt(Mathf.Max(0, radius * radius - y * y));
                var tint = Color.Lerp(top, bottom, fraction); tint.a *= opacity;
                var clear = tint; clear.a = 0;
                var row = mesh.currentVertCount;
                var left = rect.xMin + inset + cut;
                var right = rect.xMax - inset - cut;
                var height = Mathf.Lerp(rect.yMax, rect.yMin, fraction);
                mesh.AddVert(new Vector2(left - feather, height), clear, Vector2.zero);
                mesh.AddVert(new Vector2(left, height), tint, Vector2.zero);
                mesh.AddVert(new Vector2(right, height), tint, Vector2.zero);
                mesh.AddVert(new Vector2(right + feather, height), clear, Vector2.zero);
                if (previous >= 0)
                    for (var column = 0; column < 3; column++)
                    {
                        mesh.AddTriangle(previous + column, previous + column + 1, row + column + 1);
                        mesh.AddTriangle(previous + column, row + column + 1, row + column);
                    }
                previous = row;
            }
        }

        internal static void Quad(VertexHelper mesh, Vector2 topLeft, Vector2 topRight,
            Vector2 bottomRight, Vector2 bottomLeft, Color tint)
        {
            var i = mesh.currentVertCount;
            mesh.AddVert(topLeft, tint, Vector2.zero); mesh.AddVert(topRight, tint, Vector2.zero);
            mesh.AddVert(bottomRight, tint, Vector2.zero); mesh.AddVert(bottomLeft, tint, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2); mesh.AddTriangle(i, i + 2, i + 3);
        }
    }
}
