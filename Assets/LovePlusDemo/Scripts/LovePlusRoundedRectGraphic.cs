using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// A crisp rounded rectangle rendered as UI geometry. Unlike a stretched
    /// alpha texture, its edge has no bilinear halo and its radius stays in
    /// canvas units at every aspect ratio.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusRoundedRectGraphic : MaskableGraphic
    {
        [SerializeField] private float cornerRadius = 3f;
        [SerializeField] private float borderWidth;
        [SerializeField] private Color borderColor = Color.white;
        private float edgeFeather;

        public void Configure(float newCornerRadius)
        {
            cornerRadius = Mathf.Max(0f, newCornerRadius);
            borderWidth = 0;
            edgeFeather = 0;
            SetVerticesDirty();
        }

        /// <summary>Draws a border ring around a fill without an opaque layer beneath the fill.</summary>
        public void ConfigureBorder(float newCornerRadius, float newBorderWidth, Color newBorderColor,
            float newEdgeFeather = 0)
        {
            Configure(newCornerRadius);
            borderWidth = Mathf.Max(0, newBorderWidth);
            borderColor = newBorderColor;
            edgeFeather = Mathf.Clamp(newEdgeFeather, 0, borderWidth);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            var rect = rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            var radius = Mathf.Min(
                cornerRadius,
                Mathf.Min(rect.width, rect.height) * 0.5f);
            if (borderWidth > 0)
            {
                AddBorderedRectangle(vertexHelper, rect, radius);
                return;
            }
            if (radius <= 0f)
            {
                AddRectangle(vertexHelper, rect);
                return;
            }

            var points = Points(rect, radius);
            vertexHelper.AddVert(rect.center, color, Vector2.zero);
            foreach (var point in points)
            {
                vertexHelper.AddVert(point, color, Vector2.zero);
            }
            for (var index = 0; index < points.Count; index++)
            {
                var next = (index + 1) % points.Count;
                vertexHelper.AddTriangle(0, index + 1, next + 1);
            }
        }

        private static List<Vector2> Points(Rect rect, float radius) => Points(rect, new Vector2(radius, radius));

        internal static List<Vector2> Points(Rect rect, Vector2 radius) =>
            Points(rect, radius, radius, radius, radius);

        internal static List<Vector2> Points(Rect rect, Vector2 topLeft, Vector2 topRight,
            Vector2 bottomRight, Vector2 bottomLeft)
        {
            var points = new List<Vector2>(20);
            AddCorner(points, new Vector2(rect.xMax - topRight.x, rect.yMax - topRight.y), topRight, 90, 0);
            AddCorner(points, new Vector2(rect.xMax - bottomRight.x, rect.yMin + bottomRight.y), bottomRight, 0, -90);
            AddCorner(points, new Vector2(rect.xMin + bottomLeft.x, rect.yMin + bottomLeft.y), bottomLeft, -90, -180);
            AddCorner(points, new Vector2(rect.xMin + topLeft.x, rect.yMax - topLeft.y), topLeft, 180, 90);
            return points;
        }

        private void AddBorderedRectangle(VertexHelper mesh, Rect rect, float radius)
        {
            var width = Mathf.Min(borderWidth, Mathf.Min(rect.width, rect.height) / 2);
            var feather = Mathf.Min(edgeFeather / 2, width / 2, Mathf.Min(rect.width, rect.height) / 2 - width);
            var inner = Inset(width + feather);
            var outside = PointsAtInset(feather);
            var inside = PointsAtInset(width + feather);
            // Each surface is drawn once: transparent fill remains transparent.
            mesh.AddVert(inner.center, color, Vector2.zero);
            foreach (var point in inside) mesh.AddVert(point, color, Vector2.zero);
            for (var i = 0; i < inside.Count; i++) mesh.AddTriangle(0, i + 1, (i + 1) % inside.Count + 1);
            if (feather > 0)
            {
                var innerBorder = PointsAtInset(width - feather);
                AddRing(mesh, outside, innerBorder, borderColor, borderColor);
                AddRing(mesh, innerBorder, inside, borderColor, color);
                var clear = borderColor;
                clear.a = 0;
                AddRing(mesh, PointsAtInset(-feather), outside, clear, borderColor);
            }
            else AddRing(mesh, outside, inside, borderColor, borderColor);

            Rect Inset(float amount) => Rect.MinMaxRect(rect.xMin + amount, rect.yMin + amount,
                rect.xMax - amount, rect.yMax - amount);
            List<Vector2> PointsAtInset(float amount) => Points(Inset(amount), Mathf.Max(0, radius - amount));
        }

        internal static void AddRing(VertexHelper mesh, List<Vector2> outside, List<Vector2> inside,
            Color outerTint, Color innerTint)
        {
            var first = mesh.currentVertCount;
            for (var i = 0; i < outside.Count; i++)
            {
                mesh.AddVert(outside[i], outerTint, Vector2.zero);
                mesh.AddVert(inside[i], innerTint, Vector2.zero);
            }
            for (var i = 0; i < outside.Count; i++)
            {
                var next = (i + 1) % outside.Count;
                mesh.AddTriangle(first + i * 2, first + next * 2, first + i * 2 + 1);
                mesh.AddTriangle(first + next * 2, first + next * 2 + 1, first + i * 2 + 1);
            }
        }

        private static void AddCorner(
            ICollection<Vector2> points,
            Vector2 centre,
            Vector2 radius,
            float startDegrees,
            float endDegrees)
        {
            const int segmentCount = 4;
            for (var segment = 0; segment <= segmentCount; segment++)
            {
                var amount = segment / (float)segmentCount;
                var radians = Mathf.Lerp(startDegrees, endDegrees, amount) *
                    Mathf.Deg2Rad;
                points.Add(centre + new Vector2(
                    Mathf.Cos(radians) * radius.x,
                    Mathf.Sin(radians) * radius.y));
            }
        }

        private void AddRectangle(VertexHelper vertexHelper, Rect rect)
        {
            vertexHelper.AddVert(rect.min, color, Vector2.zero);
            vertexHelper.AddVert(
                new Vector2(rect.xMin, rect.yMax), color, Vector2.zero);
            vertexHelper.AddVert(rect.max, color, Vector2.zero);
            vertexHelper.AddVert(
                new Vector2(rect.xMax, rect.yMin), color, Vector2.zero);
            vertexHelper.AddTriangle(0, 1, 2);
            vertexHelper.AddTriangle(0, 2, 3);
        }
    }
}
