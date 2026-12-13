using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Procedural handheld-style ability card: a rounded horizontal body with
    /// a raised title tab at the upper left and a short slanted transition into
    /// the gauge area. Drawing the silhouette as UI geometry avoids the alpha
    /// fringe and deformation produced by stretching the converted 3DS sheet.
    /// </summary>
    public sealed class LovePlusAbilityCardGraphic : MaskableGraphic
    {
        [SerializeField] private float titleTabWidth = 77f;
        [SerializeField] private float slantAngleDegrees = 65f;
        [SerializeField] private float topDrop = 11.5f;
        [SerializeField] private float leftBulge = 9f;
        [SerializeField] private float rightBulge = 7f;

        public void Configure(
            float newTitleTabWidth,
            float newSlantAngleDegrees,
            float newTopDrop,
            float newLeftBulge,
            float newRightBulge)
        {
            titleTabWidth = Mathf.Max(1f, newTitleTabWidth);
            slantAngleDegrees = Mathf.Clamp(newSlantAngleDegrees, 60f, 89f);
            topDrop = Mathf.Max(0f, newTopDrop);
            leftBulge = Mathf.Max(0f, newLeftBulge);
            rightBulge = Mathf.Max(0f, newRightBulge);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vertexHelper)
        {
            vertexHelper.Clear();
            var rect = GetPixelAdjustedRect();
            if (rect.width <= 0f || rect.height <= 0f)
            {
                return;
            }

            var actualTopDrop = Mathf.Min(topDrop, rect.height * 0.45f);
            var mainTop = rect.yMax - actualTopDrop;
            var slantRun = actualTopDrop <= 0f
                ? 0f
                : actualTopDrop / Mathf.Tan(
                    slantAngleDegrees * Mathf.Deg2Rad);
            var clampedLeftBulge = Mathf.Min(
                leftBulge,
                Mathf.Min(rect.width * 0.2f, rect.height * 0.5f));
            var clampedRightBulge = Mathf.Min(
                rightBulge,
                Mathf.Min(rect.width * 0.2f, rect.height * 0.5f));
            var tabEnd = Mathf.Min(
                rect.xMax - clampedRightBulge - slantRun,
                rect.xMin + titleTabWidth);
            var slantEnd = Mathf.Min(
                rect.xMax - clampedRightBulge,
                tabEnd + slantRun);
            var points = new List<Vector2>(36)
            {
                new Vector2(rect.xMin + clampedLeftBulge, rect.yMax)
            };
            points.Add(new Vector2(tabEnd, rect.yMax));
            points.Add(new Vector2(slantEnd, mainTop));
            points.Add(new Vector2(rect.xMax - clampedRightBulge, mainTop));

            var rightHeight = Mathf.Max(0f, mainTop - rect.yMin);
            AddEllipseArc(
                points,
                new Vector2(
                    rect.xMax - clampedRightBulge,
                    rect.yMin + rightHeight * 0.5f),
                clampedRightBulge,
                rightHeight * 0.5f,
                90f,
                -90f);
            points.Add(new Vector2(
                rect.xMin + clampedLeftBulge,
                rect.yMin));
            AddEllipseArc(
                points,
                new Vector2(
                    rect.xMin + clampedLeftBulge,
                    rect.center.y),
                clampedLeftBulge,
                rect.height * 0.5f,
                -90f,
                -270f);

            var centre = Vector2.zero;
            foreach (var point in points)
            {
                centre += point;
            }
            centre /= points.Count;

            vertexHelper.AddVert(centre, color, Vector2.zero);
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

        private static void AddEllipseArc(
            ICollection<Vector2> points,
            Vector2 centre,
            float horizontalRadius,
            float verticalRadius,
            float startDegrees,
            float endDegrees)
        {
            const int segmentCount = 8;
            for (var segment = 0; segment <= segmentCount; segment++)
            {
                var amount = segment / (float)segmentCount;
                var radians = Mathf.Lerp(startDegrees, endDegrees, amount) *
                    Mathf.Deg2Rad;
                points.Add(centre + new Vector2(
                    Mathf.Cos(radians) * horizontalRadius,
                    Mathf.Sin(radians) * verticalRadius));
            }
        }
    }
}
