using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusMailMenuFrame : MaskableGraphic
    {
        internal const float ReferenceHeight = 32;
        internal const float FaceTop = 1.4f;
        internal const float FaceBottom = 27.6f;
        internal const float HighlightBorderWidth = 1.5f;
        internal const int FaceSegments = 32;
        private const float RightFaceFeather = .5f;

        // Depth and insets measured from the original 200×32 Mail_Btn02_Off.
        private static readonly (float depth, float inner, float outer, byte gray, byte alpha)[] RightShadow =
        {
            (2.5f, 9.5f, 7, 119, 0),
            (5.5f, 7, 5, 119, 119),
            (9.5f, 5.5f, 3, 102, 136),
            (16, 4.8f, 1.8f, 102, 153),
            (22, 5.7f, 2.5f, 92, 134),
            (25, 7.8f, 3.5f, 115, 120)
        };

        private const float JoinInset = 10.15f;
        private const float JoinOuter = 4.8f;

        // The lower strip continues the right fade at FaceBottom. Its center
        // retains the original shadow profile while the corner softens outward.
        private static readonly (float depth, float left, float inner, float outer,
            byte gray, byte alpha, byte edgeGray, byte edgeAlpha)[] BottomShadow =
        {
            (FaceBottom, 5.9f, JoinInset, JoinOuter, 238, 238, 155, 123),
            (28.5f, 6.5f, 9.9f, 5.6f, 119, 153, 110, 112),
            (29.5f, 7, 10, 6.6f, 0, 85, 72, 75),
            (30.5f, 8.5f, 10.5f, 7.5f, 0, 51, 68, 43),
            (31.5f, 10, 11, 8.5f, 0, 0, 68, 0)
        };

        private bool highlighted;

        public LovePlusMailMenuFrame()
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
            var scale = rect.height / ReferenceHeight;

            var previous = -1;
            foreach (var row in RightShadow)
            {
                FaceEdges(rect, row.depth, out _, out var faceRight);
                var inner = Mathf.Min(rect.xMax - row.inner * scale, faceRight - .25f * scale);
                AddStripRow(mesh, rect.yMax - row.depth * scale, inner,
                    rect.xMax - row.outer * scale, Shade(row.gray, row.alpha), Shade(0, 0), ref previous);
            }

            var join = BottomShadow[0];
            AddStripRow(mesh, rect.yMax - join.depth * scale, rect.xMax - join.inner * scale,
                rect.xMax - join.outer * scale, Shade(join.edgeGray, join.edgeAlpha), Shade(0, 0), ref previous);

            previous = -1;
            foreach (var row in BottomShadow)
            {
                var y = rect.yMax - row.depth * scale;
                var inner = rect.xMax - row.inner * scale;
                var tint = Shade(row.gray, row.alpha);
                var rowStart = mesh.currentVertCount;
                mesh.AddVert(new Vector2(rect.xMin + row.left * scale, y), tint, Vector2.zero);
                mesh.AddVert(new Vector2(inner - 4 * scale, y), tint, Vector2.zero);
                mesh.AddVert(new Vector2(inner, y), Shade(row.edgeGray, row.edgeAlpha), Vector2.zero);
                mesh.AddVert(new Vector2(rect.xMax - row.outer * scale, y), Shade(0, 0), Vector2.zero);
                ConnectStripRows(mesh, rowStart, 3, ref previous);
            }

            var face = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255 * color.a));
            if (highlighted) AddFace(mesh, rect, scale, new Color32(119, 255, 255, face.a), 0);
            AddFace(mesh, rect, scale, face, highlighted ? HighlightBorderWidth : 0);

            Color32 Shade(byte gray, byte alpha) =>
                new Color32(gray, gray, gray, (byte)Mathf.RoundToInt(alpha * color.a));
        }

        private static void AddFace(VertexHelper mesh, Rect rect, float scale, Color32 face, float inset)
        {
            var previous = -1;
            var faceEdge = face;
            faceEdge.a = 0;
            for (var i = 0; i <= FaceSegments; i++)
            {
                var depth = Mathf.Lerp(FaceTop + inset, FaceBottom - inset, (float)i / FaceSegments);
                FaceEdges(rect, depth, out var left, out var right, inset);
                var y = rect.yMax - depth * scale;
                var rowStart = mesh.currentVertCount;
                mesh.AddVert(new Vector2(left, y), face, Vector2.zero);
                mesh.AddVert(new Vector2(right, y), face, Vector2.zero);
                mesh.AddVert(new Vector2(right + RightFaceFeather * scale, y), faceEdge, Vector2.zero);
                ConnectStripRows(mesh, rowStart, 2, ref previous);
            }
        }

        internal static void FaceEdges(Rect rect, float depth, out float left, out float right, float inset = 0)
        {
            const float halfHeight = (FaceBottom - FaceTop) / 2;
            const float capDepth = 4.8f;
            const float radius = (halfHeight * halfHeight + capDepth * capDepth) / (2 * capDepth);
            var fromCenter = depth - (FaceTop + halfHeight);
            var cut = radius - Mathf.Sqrt(radius * radius - fromCenter * fromCenter);
            var scale = rect.height / ReferenceHeight;
            left = rect.xMin + (1.1f + cut + inset) * scale;
            right = rect.xMax - (5.1f + cut + inset) * scale;
        }

        private static void AddStripRow(VertexHelper mesh, float y, float left, float right,
            Color32 leftTint, Color32 rightTint, ref int previous)
        {
            var row = mesh.currentVertCount;
            mesh.AddVert(new Vector2(left, y), leftTint, Vector2.zero);
            mesh.AddVert(new Vector2(right, y), rightTint, Vector2.zero);
            ConnectStripRows(mesh, row, 1, ref previous);
        }

        private static void ConnectStripRows(VertexHelper mesh, int row, int columns, ref int previous)
        {
            if (previous >= 0)
            {
                for (var column = 0; column < columns; column++)
                {
                    mesh.AddTriangle(previous + column, previous + column + 1, row + column + 1);
                    mesh.AddTriangle(previous + column, row + column + 1, row + column);
                }
            }
            previous = row;
        }
    }
}
