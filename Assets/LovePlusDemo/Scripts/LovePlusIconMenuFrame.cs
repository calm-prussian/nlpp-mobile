using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Demo.LovePlusRoundedRectGraphic;

namespace LovePlus.Demo
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class LovePlusIconMenuFrame : MaskableGraphic
    {
        internal const float IconX = 35.6f;
        internal const float IconDepth = 26.2f;
        private const float RingRadius = 24.8f;
        private const float RingInnerRadius = 20.8f;
        internal const float ReferenceScale = LovePlusIconMenuItem.ReferenceHeight / 60f;
        internal const float LabelStart = (IconX + RingRadius) * ReferenceScale;
        internal const float LabelEndInset = 18f * ReferenceScale;
        private const int CircleSegments = 56;
        internal const int CapSubdivisions = 4;
        internal const int SpanSubdivisions = 16;

        // Slimmed, smooth continuous splines tuned against Fig 2:
        // - Top-left gray corner (~4.9u) and bottom-right cyan corner (~4.8u) match Fig 2's sleek thickness.
        // - Top gray slopes smoothly to visually end around ~85.5% width, leaving only a whisper-thin hairline to the end.
        // - Left gray arc tapers tangentially to visually end around y=39, leaving only a whisper-thin hairline to bottom-left.
        // - Right cyan arc emerges smoothly from a whisper-thin top-right hairline without any mid-curve notch.
        private static readonly Vector2[] OuterLeft =
        {
            new Vector2(13.2f, 4.1f), new Vector2(9.0f, 6.8f), new Vector2(5.6f, 11.8f), new Vector2(3.6f, 18.0f),
            new Vector2(3.1f, 24.6f), new Vector2(4.3f, 30.8f), new Vector2(6.7f, 35.8f),
            new Vector2(8.6f, 39.2f), new Vector2(10.1f, 41.8f), new Vector2(12.2f, 44.45f)
        };
        private static readonly Vector2[] OuterRight =
        {
            new Vector2(17.5f, 8.82f), new Vector2(15.1f, 11.8f), new Vector2(12.6f, 16.0f), new Vector2(10.3f, 21.4f),
            new Vector2(8.5f, 27.2f), new Vector2(7.9f, 33.6f), new Vector2(8.8f, 39.6f),
            new Vector2(10.4f, 44.2f), new Vector2(12.6f, 47.4f), new Vector2(15.4f, 49.1f)
        };
        private static readonly Vector2[] InnerLeft =
        {
            new Vector2(12.2f, 9.0f), new Vector2(10.2f, 11.2f), new Vector2(8.2f, 15.2f), new Vector2(6.9f, 20.8f),
            new Vector2(6.4f, 26.8f), new Vector2(7.0f, 33.2f), new Vector2(8.8f, 39.0f),
            new Vector2(10.0f, 41.4f), new Vector2(11.1f, 43.0f), new Vector2(12.4f, 44.3f)
        };
        private static readonly Vector2[] InnerRight =
        {
            new Vector2(17.5f, 9.0f), new Vector2(15.4f, 11.8f), new Vector2(13.4f, 16.0f), new Vector2(12.1f, 21.4f),
            new Vector2(11.7f, 26.8f), new Vector2(12.4f, 33.2f), new Vector2(14.1f, 39.0f),
            new Vector2(15.5f, 41.6f), new Vector2(16.8f, 43.2f), new Vector2(18.2f, 44.3f)
        };

        // Five decorative '+' watermarks measured from main_icon_plus_RGBA4_NEW in 224 × 60 space.
        private readonly struct PlusMark
        {
            public readonly float X;
            public readonly float Depth;
            public readonly float Size;
            public readonly float Thickness;
            public readonly Color32 Color;

            public PlusMark(float x, float depth, float size, float thickness, Color32 color)
            {
                X = x;
                Depth = depth;
                Size = size;
                Thickness = thickness;
                Color = color;
            }
        }

        private static readonly PlusMark[] PlusMarks =
        {
            new PlusMark(76.7f, 26.8f, 14.5f, 3.1f, new Color32(218, 220, 222, 92)),
            new PlusMark(103.0f, 37.8f, 10.6f, 2.4f, new Color32(138, 198, 224, 126)),
            new PlusMark(124.5f, 25.5f, 10.4f, 2.4f, new Color32(224, 230, 234, 38)),
            new PlusMark(137.5f, 17.6f, 7.8f, 1.9f, new Color32(222, 228, 230, 34)),
            new PlusMark(146.2f, 34.8f, 12.0f, 2.6f, new Color32(212, 232, 242, 42)),
        };

        private bool pressed;

        public LovePlusIconMenuFrame()
        {
            useLegacyMeshGeneration = false;
        }

        internal void SetPressed(bool value)
        {
            if (pressed == value) return;
            pressed = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var bounds = rectTransform.rect;
            if (bounds.width <= 0 || bounds.height <= 0) return;
            // Work in the original 60-unit geometry, then scale every fixed
            // detail uniformly so the smaller item keeps a circular badge.
            var scale = bounds.height / 60f;
            var rect = new Rect(bounds.x / scale, bounds.y / scale, bounds.width / scale, 60);

            var outer = CapContour(rect, OuterLeft, OuterRight);
            var inner = CapContour(rect, InnerLeft, InnerRight);
            // Smoothly ease the top gray edge so it visually finishes around ~85.5% of the straight span
            // and glides gently into a whisper-thin hairline toward the right tip without any kink.
            var topSpanStart = 2 * CapPointCount + SpanSubdivisions - 1;
            var topLeftY = rect.yMax - OuterLeft[0].y;
            var topRightY = rect.yMax - OuterRight[0].y;
            var whiteTopY = rect.yMax - InnerRight[0].y;
            var topEndY = whiteTopY + .25f;
            for (var i = topSpanStart; i < outer.Count; i++)
            {
                var t = (float)(i - topSpanStart + 1) / SpanSubdivisions;
                // Linear slope over t in [0..0.855] reaching topEndY, then smooth whisper-thin glide to topRightY.
                float y;
                if (t <= .855f)
                {
                    var u = t / .855f;
                    // Subtle ease-out near the end prevents any sharp corner at t=0.855.
                    var eased = u + .06f * u * (1f - u);
                    y = Mathf.Lerp(topLeftY, topEndY, Mathf.Clamp01(eased));
                }
                else
                {
                    var u = (t - .855f) / .145f;
                    y = Mathf.Lerp(topEndY, topRightY, u * u * (3f - 2f * u));
                }
                outer[i] = new Vector2(outer[i].x, y);
            }

            // Mirror smoothly on the bottom cyan edge: whisper-thin under left medallion, then smooth slope to bottom-right.
            var botSpanStart = CapPointCount;
            var botRightY = rect.yMax - OuterRight[OuterRight.Length - 1].y;
            var botLeftY = rect.yMax - OuterLeft[OuterLeft.Length - 1].y;
            var whiteBotY = rect.yMax - InnerLeft[InnerLeft.Length - 1].y;
            var botStartY = whiteBotY - .25f;
            for (var i = 0; i < SpanSubdivisions - 1; i++)
            {
                var idx = botSpanStart + i;
                var t = (float)(i + 1) / SpanSubdivisions; // 0 = right end, 1 = left end
                float y;
                if (t <= .78f)
                {
                    var u = t / .78f;
                    var eased = u + .06f * u * (1f - u);
                    y = Mathf.Lerp(botRightY, botStartY, Mathf.Clamp01(eased));
                }
                else
                {
                    var u = (t - .78f) / .22f;
                    y = Mathf.Lerp(botStartY, botLeftY, u * u * (3f - 2f * u));
                }
                outer[idx] = new Vector2(outer[idx].x, y);
            }

            var shadowMiddle = new List<Vector2>(outer.Count);
            var shadowEnd = new List<Vector2>(outer.Count);
            var shadowAlpha = new float[outer.Count];
            for (var i = 0; i < outer.Count; i++)
            {
                var normal = OutwardNormal(outer, i);
                var depth = rect.yMax - outer[i].y;
                var right = Mathf.Max(0, normal.x) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(9f, 22, depth));
                var left = Mathf.Min(0, normal.x) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(28, 43, depth));
                var bottom = Mathf.Max(0, -normal.y);
                var spread = new Vector2(4.2f * right + 1.8f * left, -4.6f * bottom);
                shadowMiddle.Add(outer[i] + .45f * spread);
                shadowEnd.Add(outer[i] + spread);
                var leftFalloff = Mathf.Lerp(.68f, 1, Mathf.InverseLerp(10, 42, outer[i].x - rect.xMin));
                shadowAlpha[i] = Mathf.Lerp(90, 112, bottom) * Mathf.InverseLerp(7, 45, depth) * leftFalloff;
            }
            AddBand(mesh, shadowEnd, shadowMiddle, ShadowColor, 0, .34f);
            AddBand(mesh, shadowMiddle, outer, ShadowColor, .34f, 1);

            // Smooth opaque RGB blend between soft top-left gray and bottom-right mint-cyan with zero seam or carrier bleed.
            var frameGray = new Color32(154, 156, 156, 255);
            var frameTeal = new Color32(148, 216, 216, 255);
            AddBand(mesh, outer, inner, BevelColor, 1, 1);

            var feather = new List<Vector2>(outer.Count);
            for (var i = 0; i < outer.Count; i++)
                feather.Add(outer[i] + OutwardNormal(outer, i) * .45f);
            AddBand(mesh, feather, outer, BevelColor, 0, 1);

            AddFace(mesh, inner, rect.center, Color.white);
            AddInnerTransition(mesh, inner, rect);
            AddPlusPattern(mesh, rect);

            var center = new Vector2(rect.xMin + IconX, rect.yMax - IconDepth);
            AddStandardMedallion(mesh, center, pressed);
            var vertex = new UIVertex();
            for (var i = 0; i < mesh.currentVertCount; i++)
            {
                mesh.PopulateUIVertex(ref vertex, i);
                vertex.position *= scale;
                mesh.SetUIVertex(vertex, i);
            }

            Color32 ShadowColor(int index, Vector2 p, float opacity) =>
                new Color32(16, 22, 22, (byte)Mathf.RoundToInt(shadowAlpha[index] * opacity));

            Color32 BevelColor(int index, Vector2 p, float opacity)
            {
                var depth = rect.yMax - p.y;
                var x = Mathf.InverseLerp(rect.xMin, rect.xMax, p.x);
                var capCount = CapPointCount;
                var leftStart = capCount + SpanSubdivisions - 1;
                float tealMix;
                if (index < capCount)
                    tealMix = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(13.5f, 21.5f, depth));
                else if (index < leftStart)
                    tealMix = BottomFade(x);
                else
                    tealMix = 0f;
                var tint = Color32.Lerp(frameGray, frameTeal, tealMix);
                // Gently lighten the ultra-thin hairline tails so they dissolve softly into the white edge.
                if (IsTopSpan(index))
                {
                    var tail = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.78f, .92f, x));
                    tint = Color32.Lerp(tint, new Color32(210, 212, 212, 255), tail * .65f);
                }
                else if (index >= leftStart && index < leftStart + capCount)
                {
                    var tail = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(35.5f, 41.5f, depth));
                    tint = Color32.Lerp(tint, new Color32(210, 212, 212, 255), tail * .65f);
                }
                tint.a = (byte)Mathf.RoundToInt(255f * opacity);
                return tint;
            }
        }

        private static int CapPointCount => (OuterLeft.Length - 1) * CapSubdivisions + 1;

        private static bool IsBottomSpan(int index) =>
            index >= CapPointCount && index < CapPointCount + SpanSubdivisions - 1;

        private static bool IsTopSpan(int index) => index >= 2 * CapPointCount + SpanSubdivisions - 1;

        private static float BottomFade(float x) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.16f, .27f, x));

        private static void AddInnerTransition(VertexHelper mesh, List<Vector2> face, Rect rect)
        {
            var outer = new List<Vector2>(face.Count);
            var core = new List<Vector2>(face.Count);
            var inner = new List<Vector2>(face.Count);
            for (var i = 0; i < face.Count; i++)
            {
                var normal = OutwardNormal(face, i);
                outer.Add(face[i] + normal * .75f);
                core.Add(face[i] + normal * .25f);
                inner.Add(face[i] - normal * .3f);
            }
            AddBand(mesh, outer, core, Tint, 0, 1);
            AddBand(mesh, core, inner, Tint, 1, 0);

            Color32 Tint(int index, Vector2 p, float opacity)
            {
                var depth = rect.yMax - p.y;
                var right = index < CapPointCount;
                var x = Mathf.InverseLerp(rect.xMin, rect.xMax, p.x);
                if (IsTopSpan(index))
                {
                    var fade = Mathf.Lerp(1f, .25f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.75f, .90f, x)));
                    return new Color32(188, 190, 190, (byte)Mathf.RoundToInt(84f * fade * opacity));
                }
                if (right)
                {
                    var strength = Mathf.Lerp(26f, 60f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(14f, 24f, depth)));
                    return new Color32(114, 144, 144, (byte)Mathf.RoundToInt(strength * opacity));
                }
                if (IsBottomSpan(index))
                {
                    var strength = Mathf.Lerp(24f, 52f, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.24f, .92f, x))) * BottomFade(x);
                    return new Color32(114, 144, 144, (byte)Mathf.RoundToInt(strength * opacity));
                }
                var leftStrength = 52f * Mathf.InverseLerp(9, 12, depth) * Mathf.InverseLerp(41f, 33f, depth);
                return new Color32(142, 146, 146, (byte)Mathf.RoundToInt(leftStrength * opacity));
            }
        }

        private static void AddPlusPattern(VertexHelper mesh, Rect rect)
        {
            var minX = rect.xMin + IconX + RingRadius + 2.5f;
            var maxX = rect.xMax - 19f;
            if (maxX <= minX + 10f) return;
            var shift = (rect.width - 224f) * .35f;
            for (var i = 0; i < PlusMarks.Length; i++)
            {
                var mark = PlusMarks[i];
                var cx = rect.xMin + mark.X + shift;
                var half = mark.Size * .5f;
                if (cx - half < minX || cx + half > maxX) continue;
                var cy = rect.yMax - mark.Depth;
                AddPlus(mesh, cx, cy, half, mark.Thickness * .5f, mark.Color);
            }
        }

        private static void AddPlus(VertexHelper mesh, float cx, float cy, float halfLength, float halfWidth, Color32 tint)
        {
            // Three non-overlapping quads keep translucent alpha uniform across the intersection.
            AddQuad(mesh, cx - halfLength, cy - halfWidth, cx + halfLength, cy + halfWidth, tint);
            AddQuad(mesh, cx - halfWidth, cy + halfWidth, cx + halfWidth, cy + halfLength, tint);
            AddQuad(mesh, cx - halfWidth, cy - halfLength, cx + halfWidth, cy - halfWidth, tint);
        }

        private static void AddQuad(VertexHelper mesh, float x0, float y0, float x1, float y1, Color32 tint)
        {
            var start = mesh.currentVertCount;
            mesh.AddVert(new Vector2(x0, y0), tint, Vector2.zero);
            mesh.AddVert(new Vector2(x0, y1), tint, Vector2.zero);
            mesh.AddVert(new Vector2(x1, y1), tint, Vector2.zero);
            mesh.AddVert(new Vector2(x1, y0), tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }

        private static void AddStandardMedallion(VertexHelper mesh, Vector2 center, bool pressed)
        {
            var ring = pressed ? new Color32(114, 255, 255, 255) : new Color32(198, 198, 198, 255);
            var clear = ring;
            clear.a = 0;
            var outer = Circle(center, RingRadius);
            var inner = Circle(center, RingInnerRadius);
            var white = Circle(center, RingInnerRadius - .75f);
            AddSoftMedallionShadow(mesh, center, outer, RingRadius, new Vector2(7.0f, -4.6f));
            AddRing(mesh, Circle(center, RingRadius + .85f), outer, clear, ring);
            AddRing(mesh, outer, inner, ring, ring);
            AddRing(mesh, inner, white, ring, Color.white);
            AddFace(mesh, white, center, Color.white);
        }

        private static void AddSoftMedallionShadow(VertexHelper mesh, Vector2 center, List<Vector2> ring,
            float radius, Vector2 offset)
        {
            var far = new List<Vector2>(ring.Count);
            var mid = new List<Vector2>(ring.Count);
            var near = new List<Vector2>(ring.Count);
            var coverage = new float[ring.Count];
            var offsetLength = offset.magnitude;
            for (var i = 0; i < ring.Count; i++)
            {
                var normal = (ring[i] - center) / radius;
                var along = Vector2.Dot(normal, offset);
                var reach = Mathf.Max(0, along + Mathf.Sqrt(radius * radius - offset.sqrMagnitude + along * along) - radius);
                coverage[i] = reach / offsetLength;
                far.Add(ring[i] + normal * reach);
                mid.Add(ring[i] + normal * (.58f * reach));
                near.Add(ring[i] + normal * (.24f * reach));
            }
            AddBand(mesh, far, mid, ShadowColor, 0, 18);
            AddBand(mesh, mid, near, ShadowColor, 18, 48);
            AddBand(mesh, near, ring, ShadowColor, 48, 76);

            Color32 ShadowColor(int index, Vector2 point, float alpha) =>
                new Color32(18, 22, 24, (byte)Mathf.RoundToInt(alpha * coverage[index]));
        }

        internal static void AddMedallion(VertexHelper mesh, Vector2 center, float radius, Vector2 shadowOffset, bool pressed)
        {
            var ring = pressed ? new Color32(114, 255, 255, 255) : new Color32(187, 187, 187, 255);
            var clear = ring;
            clear.a = 0;
            var outer = Circle(center, radius);
            var inner = Circle(center, radius * (21f / 24));
            var white = Circle(center, radius * (20.35f / 24));
            AddMedallionShadow(mesh, center, outer, radius, shadowOffset);
            AddRing(mesh, Circle(center, radius + .6f), outer, clear, ring);
            AddRing(mesh, outer, inner, ring, ring);
            AddRing(mesh, inner, white, ring, Color.white);
            AddFace(mesh, white, center, Color.white);
        }

        internal static void AddMedallionShadow(VertexHelper mesh, Vector2 center, List<Vector2> ring,
            float radius, Vector2 offset)
        {
            var projected = new List<Vector2>(ring.Count);
            var feather = new List<Vector2>(ring.Count);
            var coverage = new float[ring.Count];
            var offsetLength = offset.magnitude;
            for (var i = 0; i < ring.Count; i++)
            {
                var normal = (ring[i] - center) / radius;
                // The shifted disk meets the ring at its two intersections.
                // The shadow tapers in both width and opacity at those points.
                var along = Vector2.Dot(normal, offset);
                var reach = Mathf.Max(0, along + Mathf.Sqrt(radius * radius - offset.sqrMagnitude + along * along) - radius);
                coverage[i] = reach / offsetLength;
                projected.Add(ring[i] + normal * reach);
                feather.Add(ring[i] + normal * (.42f * reach));
            }
            AddBand(mesh, projected, feather, ShadowColor, 0, 58);
            AddBand(mesh, feather, ring, ShadowColor, 58, 107);

            Color32 ShadowColor(int index, Vector2 point, float alpha) =>
                new Color32(6, 6, 6, (byte)Mathf.RoundToInt(alpha * coverage[index]));
        }

        internal static List<Vector2> CapContour(Rect rect, Vector2[] left, Vector2[] right)
        {
            var points = new List<Vector2>((left.Length + right.Length - 2) * CapSubdivisions + 2 * SpanSubdivisions);
            AddCap(right, fromRight: true);
            AddSpan(points[points.Count - 1], Position(left[left.Length - 1], fromRight: false));
            AddCap(left, fromRight: false);
            AddSpan(points[points.Count - 1], points[0]);
            return points;

            void AddSpan(Vector2 from, Vector2 to)
            {
                for (var i = 1; i < SpanSubdivisions; i++)
                    points.Add(Vector2.Lerp(from, to, (float)i / SpanSubdivisions));
            }

            Vector2 Position(Vector2 p, bool fromRight) =>
                new Vector2(fromRight ? rect.xMax - p.x : rect.xMin + p.x, rect.yMax - p.y);

            void AddCap(Vector2[] cap, bool fromRight)
            {
                for (var i = 0; i < cap.Length - 1; i++)
                {
                    var a = At(i - 1);
                    var b = At(i);
                    var c = At(i + 1);
                    var d = At(i + 2);
                    for (var step = 0; step < CapSubdivisions; step++)
                    {
                        var t = (float)step / CapSubdivisions;
                        points.Add(b + .5f * t * (c - a +
                            t * (2 * a - 5 * b + 4 * c - d + t * (3 * b - 3 * c + d - a))));
                    }
                }
                points.Add(At(cap.Length - 1));

                Vector2 At(int index)
                {
                    index = Mathf.Clamp(index, 0, cap.Length - 1);
                    return Position(cap[fromRight ? index : cap.Length - 1 - index], fromRight);
                }
            }
        }

        internal static Vector2 OutwardNormal(List<Vector2> contour, int index)
        {
            var tangent = contour[(index + 1) % contour.Count] -
                contour[(index + contour.Count - 1) % contour.Count];
            return Vector2.Perpendicular(tangent).normalized;
        }

        internal static List<Vector2> Circle(Vector2 center, float radius)
        {
            var points = new List<Vector2>(CircleSegments);
            for (var i = 0; i < CircleSegments; i++)
            {
                var angle = -2 * Mathf.PI * i / CircleSegments;
                points.Add(center + radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)));
            }
            return points;
        }

        internal static void AddBand(VertexHelper mesh, List<Vector2> outer, List<Vector2> inner,
            System.Func<int, Vector2, float, Color32> tint, float outerOpacity, float innerOpacity,
            System.Func<int, Vector2, float, Color32> innerTint = null)
        {
            innerTint ??= tint;
            var start = mesh.currentVertCount;
            for (var i = 0; i < outer.Count; i++)
            {
                mesh.AddVert(outer[i], tint(i, outer[i], outerOpacity), Vector2.zero);
                mesh.AddVert(inner[i], innerTint(i, inner[i], innerOpacity), Vector2.zero);
            }
            for (var i = 0; i < outer.Count; i++)
            {
                var next = (i + 1) % outer.Count;
                mesh.AddTriangle(start + i * 2, start + next * 2, start + i * 2 + 1);
                mesh.AddTriangle(start + next * 2, start + next * 2 + 1, start + i * 2 + 1);
            }
        }

        internal static void AddFace(VertexHelper mesh, List<Vector2> contour, Vector2 center, Color32 tint)
        {
            var start = mesh.currentVertCount;
            mesh.AddVert(center, tint, Vector2.zero);
            foreach (var point in contour) mesh.AddVert(point, tint, Vector2.zero);
            for (var i = 0; i < contour.Count; i++)
                mesh.AddTriangle(start, start + i + 1, start + (i + 1) % contour.Count + 1);
        }
    }
}
