using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusArcButtonGraphic : MaskableGraphic, ICanvasRaycastFilter
    {
        internal const float ReferenceWidth = 82;
        internal const float ReferenceHeight = 32;
        private const float Border = 3;

        // Fit the 82×32 reference alpha contour with a sloped edge and a
        // circular fillet tangent to both the slope and the horizontal top.
        private const float Slope = .47f;
        private const float CenterX = 22.8f;
        private static readonly float NormalLength = Mathf.Sqrt(1 + Slope * Slope);
        private static readonly float Radius = (CenterX - Slope * ReferenceHeight) / (NormalLength - Slope);
        private static readonly float CenterY = ReferenceHeight - Radius;
        private static readonly float JoinAngle = Mathf.Atan(Slope);

        private bool arcOnRight;
        private bool inset;
        private bool pressed;

        public LovePlusArcButtonGraphic()
        {
            useLegacyMeshGeneration = false;
        }

        internal void Initialize(bool arcOnRight, bool inset)
        {
            this.arcOnRight = arcOnRight;
            this.inset = inset;
            SetVerticesDirty();
        }

        internal void SetPressed(bool value)
        {
            if (pressed == value) return;
            pressed = value;
            SetVerticesDirty();
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out var point))
                return false;

            var rect = rectTransform.rect;
            if (!rect.Contains(point)) return false;
            var referenceY = (point.y - rect.yMin) * ReferenceHeight / rect.height;
            var radius = inset ? Radius - Border : Radius;
            if (referenceY > CenterY + radius) return false;

            var rise = referenceY - CenterY;
            var referenceX = rise <= radius * Mathf.Sin(JoinAngle)
                ? Slope * referenceY + (inset ? Border * NormalLength : 0)
                : CenterX - Mathf.Sqrt(Mathf.Max(0, radius * radius - rise * rise));
            var distance = arcOnRight ? rect.xMax - point.x : point.x - rect.xMin;
            return distance >= referenceX * rect.width / ReferenceWidth;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (rect.width <= 0 || rect.height <= 0) return;

            var radius = inset ? Radius - Border : Radius;
            var top = CenterY + radius;
            const int segments = 24;
            AddRow(0, inset ? Border * NormalLength : 0);

            // Sample by angle so the final segments approach the top tangent
            // without the visible corner produced by equal-height rows.
            for (var i = 0; i <= segments; i++)
            {
                var angle = Mathf.Lerp(JoinAngle, Mathf.PI / 2, (float)i / segments);
                AddRow(CenterY + radius * Mathf.Sin(angle), CenterX - radius * Mathf.Cos(angle));
                var row = 2 * (i + 1);
                mesh.AddTriangle(row - 2, row, row + 1);
                mesh.AddTriangle(row - 2, row + 1, row - 1);
            }

            void AddRow(float referenceY, float referenceX)
            {
                var y = rect.yMin + referenceY * rect.height / ReferenceHeight;
                var cut = referenceX * rect.width / ReferenceWidth;
                var left = rect.xMin + (arcOnRight ? 0 : cut);
                var right = rect.xMax - (arcOnRight ? cut : 0);
                var tint = pressed
                    ? Color32.Lerp(new Color32(239, 239, 239, 255), new Color32(217, 217, 217, 255), referenceY / top)
                    : (Color32)color;
                mesh.AddVert(new Vector2(left, y), tint, Vector2.zero);
                mesh.AddVert(new Vector2(right, y), tint, Vector2.zero);
            }
        }
    }
}
