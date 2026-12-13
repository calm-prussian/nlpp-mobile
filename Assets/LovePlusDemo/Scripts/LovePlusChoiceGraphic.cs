using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Disjoint white/accent rings and a translucent center, with scale-independent curved edges.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusChoiceGraphic : MaskableGraphic
    {
        private LovePlusChoiceStyle style;
        private bool highlighted, numberVisible = true;
        public LovePlusChoiceGraphic() { useLegacyMeshGeneration = false; }
        public void Initialize(LovePlusChoiceStyle value) { style = value; SetVerticesDirty(); }
        public void SetHighlighted(bool value) { highlighted = value; SetVerticesDirty(); }
        public void SetNumberVisible(bool value) { numberVisible = value; SetVerticesDirty(); }
        internal static float BadgeDiameter(float height, LovePlusChoiceStyle style) =>
            height * (style == LovePlusChoiceStyle.Compact ? .94f : .24f);
        internal static float BadgeRightOffset(float height, LovePlusChoiceStyle style) =>
            height * (style == LovePlusChoiceStyle.Compact ? .49f : .27f);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (rect.width < 1 || rect.height < 1) return;
            var compact = style == LovePlusChoiceStyle.Compact;
            var scale = rect.height / (compact ? 34 : 56);
            var white = new Color32(250, 253, 252, 255);
            var accent = highlighted ? new Color32(119, 255, 255, 255) : new Color32(157, 213, 210, 255);
            var fill = new Color32(2, 6, 6, 225);
            var outer = Contour(rect, 0);
            var shadowRect = new Rect(rect.x + 1.4f * scale, rect.y - 2.1f * scale, rect.width, rect.height);
            var shadow = Contour(shadowRect, 0);
            var shadowClear = new Color32(0, 0, 0, 0);
            // Keep the center hollow; soft outer and contact bands sit beneath the white silhouette.
            Ring(mesh, Contour(shadowRect, -3 * scale), Contour(shadowRect, -1 * scale),
                shadowClear, new Color32(0, 0, 0, 30));
            Ring(mesh, Contour(shadowRect, -1 * scale), shadow,
                new Color32(0, 0, 0, 30), new Color32(0, 0, 0, 85));
            Ring(mesh, shadow, Contour(shadowRect, 1.2f * scale),
                new Color32(0, 0, 0, 85), new Color32(0, 0, 0, 85));
            var feather = Mathf.Min(.35f, rect.height * .01f);
            Ring(mesh, Contour(rect, -feather), outer, new Color32(white.r, white.g, white.b, 0), white);
            var whiteWidth = (compact ? 1.8f : 1.4f) * scale;
            var accentWidth = (compact ? 2.5f : 3.6f) * scale;
            var innerWhiteWidth = (compact ? 1.1f : 2.2f) * scale;
            var accentStart = Contour(rect, whiteWidth);
            var accentEnd = Contour(rect, whiteWidth + accentWidth);
            var faceInset = whiteWidth + accentWidth + innerWhiteWidth;
            var face = Contour(rect, faceInset);
            if (!compact)
            {
                // The inner white is an inset stroke of the blue contour, with slightly wider sides.
                // Translate each side inward without reversing the original outward bow.
                for (var i = 0; i < face.Count; i++)
                    face[i] += new Vector2(i <= 32 ? -1.4f * scale : 1.4f * scale, 0);
            }
            Ring(mesh, outer, accentStart, white, white);
            Ring(mesh, accentStart, accentEnd, accent, accent);
            Ring(mesh, accentEnd, face, white, white);
            Face(mesh, face, rect.center, fill);

            if (!numberVisible) return;
            var diameter = Mathf.Min(BadgeDiameter(rect.height, style), rect.width * .5f);
            var center = new Vector2(rect.xMax - BadgeRightOffset(rect.height, style), rect.center.y);
            if (!compact)
            {
                var halfHeight = rect.height * .15f;
                var anchor = new Vector2(rect.xMax - whiteWidth - accentWidth - innerWhiteWidth * .4f, rect.center.y);
                var tab = new List<Vector2> {
                    new Vector2(anchor.x, center.y + halfHeight),
                    new Vector2(anchor.x, center.y - halfHeight) };
                for (var i = 0; i <= 32; i++)
                {
                    var angle = (-90 - i * 180f / 32) * Mathf.Deg2Rad;
                    tab.Add(center + halfHeight * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)));
                }
                // A rounded left cap wraps the colored disk; short horizontal shoulders merge into the white stroke.
                Face(mesh, tab, center, white);
                var disk = Circle(center, diameter / 2);
                Ring(mesh, Circle(center, diameter / 2 + feather), disk, white, accent);
                Face(mesh, disk, center, accent);
                return;
            }
            var outerCircle = Circle(center, diameter / 2);
            var innerCircle = Circle(center, diameter / 2 - 2.4f * scale);
            Ring(mesh, Circle(center, diameter / 2 + feather), outerCircle, new Color32(white.r, white.g, white.b, 0), white);
            Ring(mesh, outerCircle, innerCircle, white, white);
            Face(mesh, innerCircle, center, accent);
        }

        private List<Vector2> Contour(Rect rect, float inset)
        {
            var half = Mathf.Max(.01f, rect.height / 2 - inset);
            var points = new List<Vector2>(66);
            for (var side = 0; side < 2; side++)
            for (var i = 0; i <= 32; i++)
            {
                if (style == LovePlusChoiceStyle.Spacious)
                {
                    var y = half * (side == 0 ? 1 - i / 16f : -1 + i / 16f);
                    var radius = Mathf.Max(half, SpaciousRadius(rect) - inset);
                    var cut = radius - Mathf.Sqrt(Mathf.Max(0, radius * radius - y * y));
                    var x = side == 0 ? rect.xMax - inset - cut : rect.xMin + inset + cut;
                    points.Add(new Vector2(x, rect.center.y + y));
                }
                else
                {
                    // Compact retains its full round badge end, but the left arc is much shallower.
                    var cap = Mathf.Min(rect.height * (side == 0 ? .5f : .27f), rect.width * .22f);
                    var horizontal = Mathf.Max(.01f, cap - inset);
                    var angle = (90 - i * 180f / 32 - side * 180) * Mathf.Deg2Rad;
                    var centerX = side == 0 ? rect.xMax - cap : rect.xMin + cap;
                    points.Add(new Vector2(centerX + horizontal * Mathf.Cos(angle), rect.center.y + half * Mathf.Sin(angle)));
                }
            }
            return points;
        }

        private static float SpaciousRadius(Rect rect)
        {
            var half = rect.height / 2;
            var depth = Mathf.Max(.01f, Mathf.Min(rect.height * .14f, rect.width * .16f));
            return (half * half + depth * depth) / (2 * depth);
        }

        private static List<Vector2> Circle(Vector2 center, float radius)
        {
            var points = new List<Vector2>(64);
            for (var i = 0; i < 64; i++)
            {
                var angle = -i * Mathf.PI * 2 / 64;
                points.Add(center + Mathf.Max(.01f, radius) * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)));
            }
            return points;
        }

        private void Ring(VertexHelper mesh, List<Vector2> outside, List<Vector2> inside, Color32 a, Color32 b)
        {
            a.a = (byte)Mathf.RoundToInt(a.a * color.a);
            b.a = (byte)Mathf.RoundToInt(b.a * color.a);
            LovePlusRoundedRectGraphic.AddRing(mesh, outside, inside, a, b);
        }

        private void Face(VertexHelper mesh, List<Vector2> contour, Vector2 center, Color32 tint)
        {
            tint.a = (byte)Mathf.RoundToInt(tint.a * color.a);
            LovePlusIconMenuFrame.AddFace(mesh, contour, center, tint);
        }
    }
}
