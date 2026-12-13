using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusOptionMenuFrame : MaskableGraphic
    {
        private const float EdgeFeather = .28f;

        // Source shadow profile in the 218×44 frame. The center RGB is 52.
        // The outer and inner offsets spread the shadow at the curved ends.
        private static readonly (float depth, float outer, float inner, byte alpha)[] ShadowRows =
        {
            (17, 1.5f, 5, 0),
            (29, 1.5f, 7, 45),
            (34, 3, 10, 85),
            (37.5f, 4, 13, 102),
            (38.5f, 5, 13, 85),
            (39.5f, 5, 13, 68),
            (40.5f, 6, 13, 34),
            (41.5f, 7, 13, 17),
            (42.5f, 8, 13, 0)
        };

        private bool highlighted;

        public LovePlusOptionMenuFrame()
        {
            useLegacyMeshGeneration = false;
        }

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

            var opacity = color.a;
            var previous = -1;
            foreach (var shadow in ShadowRows)
            {
                var tint = new Color32(52, 52, 52, (byte)Mathf.RoundToInt(shadow.alpha * opacity));
                AddRow(mesh, rect.yMax - shadow.depth, rect.xMin + shadow.inner, rect.xMax - shadow.inner,
                    shadow.inner - shadow.outer, tint, ref previous);
            }

            var top = highlighted ? new Color32(114, 255, 255, 255) : new Color32(208, 208, 208, 255);
            var bottom = highlighted ? new Color32(113, 255, 255, 255) : top;
            AddFace(mesh, rect, 0, 37, 3, 6.5f, top, bottom, opacity);
            AddFace(mesh, rect, 3, 34, 6.4f, 4.8f, Color.white, Color.white, opacity);
            // Scale the authored 44-high face and its shadow together. The
            // label remains independent, so reducing height does not squash text.
            var scaleY = rect.height / 44f;
            if (!Mathf.Approximately(scaleY, 1))
            {
                var vertex = UIVertex.simpleVert;
                for (var i = 0; i < mesh.currentVertCount; i++)
                {
                    mesh.PopulateUIVertex(ref vertex, i);
                    var position = vertex.position;
                    position.y = rect.yMax + (position.y - rect.yMax) * scaleY;
                    vertex.position = position;
                    mesh.SetUIVertex(vertex, i);
                }
            }
        }

        private static void AddFace(VertexHelper mesh, Rect rect, float top, float bottom,
            float inset, float capDepth, Color32 topTint, Color32 bottomTint, float opacity)
        {
            var halfHeight = (bottom - top) / 2;
            var radius = (halfHeight * halfHeight + capDepth * capDepth) / (2 * capDepth);
            var previous = -1;
            const int segments = 32;
            for (var i = 0; i <= segments; i++)
            {
                var fraction = (float)i / segments;
                var fromCenter = (2 * fraction - 1) * halfHeight;
                var cut = radius - Mathf.Sqrt(radius * radius - fromCenter * fromCenter);
                var tint = Color32.Lerp(topTint, bottomTint, fraction);
                tint.a = (byte)Mathf.RoundToInt(tint.a * opacity);
                AddRow(mesh, rect.yMax - Mathf.Lerp(top, bottom, fraction),
                    rect.xMin + inset + cut, rect.xMax - inset - cut - 1,
                    EdgeFeather, tint, ref previous);
            }
        }

        private static void AddRow(VertexHelper mesh, float y, float left, float right,
            float feather, Color32 tint, ref int previous)
        {
            var row = mesh.currentVertCount;
            var clear = tint;
            clear.a = 0;
            mesh.AddVert(new Vector2(left - feather, y), clear, Vector2.zero);
            mesh.AddVert(new Vector2(left, y), tint, Vector2.zero);
            mesh.AddVert(new Vector2(right, y), tint, Vector2.zero);
            mesh.AddVert(new Vector2(right + feather, y), clear, Vector2.zero);
            if (previous >= 0)
            {
                for (var column = 0; column < 3; column++)
                {
                    mesh.AddTriangle(previous + column, previous + column + 1, row + column + 1);
                    mesh.AddTriangle(previous + column, row + column + 1, row + column);
                }
            }
            previous = row;
        }
    }
}
