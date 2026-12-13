using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Demo.LovePlusRoundedRectGraphic;

namespace LovePlus.Demo
{
    public enum LovePlusClassicMenuStyle
    {
        MultiWindow,
        ShadowButton,
        PlainButton,
        Window
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusClassicMenuFrame : MaskableGraphic
    {
        // Horizontal sections measured in the 232 × 72 source canvas.
        private static readonly (float depth, float left, float right, byte alpha)[] MultiWindowShadow =
        {
            (4, 2, 217, 0), (6, 2, 220, 2), (9, 1, 222, 10), (13, 1, 223, 27),
            (17, 1, 223, 39), (21, 1, 223, 43), (46, 1, 223, 43), (49, 1, 223, 43),
            (52, 1, 223, 43), (54, 1, 223, 42), (56.5f, 2, 222, 34), (58.5f, 2.5f, 222, 25),
            (60.5f, 3, 221, 15), (62.5f, 4, 220, 7), (64.5f, 6, 217, 2), (66, 10, 213, 0)
        };

        // The two caps are asymmetric. Insets follow the half-opacity edges
        // of the 156 × 34 white face, independently of the cast shadow.
        private static readonly (float depth, float left, float right)[] ShadowButtonFace =
        {
            (0, 10.5f, 10.5f), (.5f, 9.3f, 9.4f), (1.5f, 7.15f, 7.45f),
            (3.5f, 4.7f, 5), (5.5f, 3, 3.75f), (8.5f, 1.35f, 1.65f),
            (11.5f, .25f, .7f), (14.5f, 0, .12f), (17, 0, 0),
            (20.5f, .05f, .22f), (23.5f, .37f, .96f), (26.5f, 1.85f, 2.15f),
            (29.5f, 3.73f, 4.09f), (31.5f, 5.68f, 5.85f), (33.5f, 9.15f, 9.48f),
            (34, 10.25f, 10.65f)
        };

        private static readonly (float right, float bottom, byte alpha)[] WindowShadow =
        {
            (0, 0, 51), (.8f, 1.5f, 51), (2, 3, 34), (3.5f, 5, 17), (5, 6, 0)
        };

        private static readonly (float left, float right, float top, byte gray)[] WindowBevel =
        {
            (3, 2.2f, 3, 224), (4, 2.4f, 4, 234), (5, 2.6f, 5, 244),
            (6, 2.8f, 7, 253), (7, 3, 8, 255)
        };

        private const float Feather = .5f;
        private LovePlusClassicMenuStyle style;
        private bool highlighted;

        public LovePlusClassicMenuFrame()
        {
            useLegacyMeshGeneration = false;
        }

        internal static Vector2 ReferenceSize(LovePlusClassicMenuStyle style) => style switch
        {
            LovePlusClassicMenuStyle.MultiWindow => new Vector2(232, 72),
            LovePlusClassicMenuStyle.ShadowButton => new Vector2(160, 38),
            LovePlusClassicMenuStyle.PlainButton => new Vector2(156, 34),
            LovePlusClassicMenuStyle.Window => new Vector2(256, 88),
            _ => throw new System.ArgumentOutOfRangeException(nameof(style))
        };

        // Left, bottom, right and top transparent margins in the reference canvases.
        internal static Vector4 FaceInsets(LovePlusClassicMenuStyle style) => style switch
        {
            LovePlusClassicMenuStyle.MultiWindow => new Vector4(2, 18, 18, 2),
            LovePlusClassicMenuStyle.ShadowButton => new Vector4(0, 4, 4, 0),
            LovePlusClassicMenuStyle.Window => new Vector4(6, 14, 14, 6),
            _ => Vector4.zero
        };

        internal void Initialize(LovePlusClassicMenuStyle value)
        {
            style = value;
            SetVerticesDirty();
        }

        internal void SetHighlighted(bool value)
        {
            value &= style == LovePlusClassicMenuStyle.MultiWindow || style == LovePlusClassicMenuStyle.ShadowButton;
            if (highlighted == value) return;
            highlighted = value;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            var inset = FaceInsets(style);
            var face = Rect.MinMaxRect(rect.xMin + inset.x, rect.yMin + inset.y,
                rect.xMax - inset.z, rect.yMax - inset.w);
            if (face.width <= 0 || face.height <= 0) return;
            var radius = style switch
            {
                LovePlusClassicMenuStyle.MultiWindow => new Vector2(8, 8),
                LovePlusClassicMenuStyle.Window => new Vector2(7, 7),
                _ => new Vector2(10, 14)
            };
            var cyan = Tint(113, 255, 255);

            switch (style)
            {
                case LovePlusClassicMenuStyle.MultiWindow:
                    AddMultiWindowShadow(mesh, face, radius.x);
                    var border = highlighted ? 2.5f : 2;
                    AddOutline(mesh, face, radius, border, highlighted ? cyan : Gray(255, 128));
                    AddChecker(mesh, Inset(face, border, border), RadiusAtInset(radius, border, border));
                    break;
                case LovePlusClassicMenuStyle.ShadowButton:
                    AddShadowButton(mesh, face, highlighted ? cyan : Gray(255));
                    break;
                case LovePlusClassicMenuStyle.PlainButton:
                    AddFace(mesh, face, radius, Gray(255));
                    break;
                case LovePlusClassicMenuStyle.Window:
                    AddShadow(mesh, face, radius, WindowShadow);
                    AddWindow(mesh, face, radius);
                    break;
            }
        }

        private void AddMultiWindowShadow(VertexHelper mesh, Rect face, float radius)
        {
            AddShadowSection(mesh, face, radius, right: false, beside: true);
            AddShadowSection(mesh, face, radius, right: true, beside: true);
            AddShadowSection(mesh, face, radius, right: false, beside: false);
            AddShadowSection(mesh, face, radius, right: true, beside: false);
        }

        private void AddShadowSection(VertexHelper mesh, Rect face, float radius, bool right, bool beside)
        {
            const float faceBottom = 54;
            const int segments = 6;
            var previous = -1;
            foreach (var row in MultiWindowShadow)
            {
                if (beside ? row.depth > faceBottom : row.depth < faceBottom) continue;
                var y = face.yMax - (row.depth - 2) * face.height / 52;
                var end = right ? face.xMax + row.right - 214 : face.xMin + row.left - 2;
                var start = right ? Mathf.Max(face.center.x, end - 15.5f) : Mathf.Min(face.center.x, end + 16);
                var clip = face.center.x;
                if (beside)
                {
                    var distance = Mathf.Min(face.yMax - y, y - face.yMin);
                    var corner = radius - Mathf.Clamp(distance, 0, radius);
                    var cut = radius - Mathf.Sqrt(radius * radius - corner * corner);
                    clip = right ? face.xMax - cut : face.xMin + cut;
                }

                var first = mesh.currentVertCount;
                for (var column = 0; column <= segments; column++)
                {
                    var index = right ? segments - column : column;
                    var x = index == segments ? face.center.x : Mathf.Lerp(end, start, index / (float)(segments - 1));
                    x = right ? Mathf.Max(x, clip) : Mathf.Min(x, clip);
                    var falloff = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(end, start, x));
                    mesh.AddVert(new Vector2(x, y), Gray(0, (byte)Mathf.RoundToInt(row.alpha * falloff)), Vector2.zero);
                }
                if (previous >= 0)
                {
                    for (var column = 0; column < segments; column++)
                    {
                        mesh.AddTriangle(previous + column, previous + column + 1, first + column + 1);
                        mesh.AddTriangle(previous + column, first + column + 1, first + column);
                    }
                }
                previous = first;
            }
        }

        private void AddShadowButton(VertexHelper mesh, Rect face, Color32 surface)
        {
            // Translate the entire shadow down and right so the same contour
            // follows the lower curves without building a rim around the top.
            var shadow = face;
            shadow.position += new Vector2(1.15f, -.95f);
            var core = ButtonContour(shadow, .15f);
            var middle = ButtonContour(shadow, -.35f);
            AddFill(mesh, shadow, core, Gray(0, 34));
            AddRing(mesh, middle, core, Gray(0, 23), Gray(0, 34));
            AddRing(mesh, ButtonContour(shadow, -1), middle, Gray(0, 0), Gray(0, 23));

            var outline = ButtonContour(face, Feather / 2);
            var clear = surface;
            clear.a = 0;
            AddRing(mesh, ButtonContour(face, -Feather / 2), outline, clear, surface);
            if (highlighted)
            {
                var inner = ButtonContour(face, 2.5f);
                AddRing(mesh, outline, inner, surface, surface);
                AddFill(mesh, face, inner, Gray(255));
            }
            else AddFill(mesh, face, outline, surface);
        }

        private static List<Vector2> ButtonContour(Rect face, float inset)
        {
            var points = new List<Vector2>(ShadowButtonFace.Length * 2);
            for (var i = 0; i < ShadowButtonFace.Length; i++)
            {
                var row = ShadowButtonFace[i];
                points.Add(new Vector2(face.xMax - inset - row.right, Height(row.depth)));
            }
            for (var i = ShadowButtonFace.Length - 1; i >= 0; i--)
            {
                var row = ShadowButtonFace[i];
                points.Add(new Vector2(face.xMin + inset + row.left, Height(row.depth)));
            }
            return points;

            float Height(float depth) => Mathf.Lerp(face.yMax - inset, face.yMin + inset, depth / 34);
        }

        private void AddWindow(VertexHelper mesh, Rect face, Vector2 radius)
        {
            AddOutline(mesh, face, radius, 2, Gray(118));
            var interior = Inset(face, 2, 2);
            var previous = Contour(interior, RadiusAtInset(radius, 2, 2));
            var previousTint = Gray(220);
            foreach (var stop in WindowBevel)
            {
                interior = Rect.MinMaxRect(face.xMin + stop.left, face.yMin + 2,
                    face.xMax - stop.right, face.yMax - stop.top);
                var current = Points(interior, RadiusAtInset(radius, stop.left, stop.top),
                    RadiusAtInset(radius, stop.right, stop.top), RadiusAtInset(radius, stop.right, 2),
                    RadiusAtInset(radius, stop.left, 2));
                var tint = Gray(stop.gray);
                AddRing(mesh, previous, current, previousTint, tint);
                previous = current;
                previousTint = tint;
            }
            AddFill(mesh, interior, previous, Gray(255));
        }

        private void AddShadow(VertexHelper mesh, Rect rect, Vector2 radius,
            (float right, float bottom, byte alpha)[] stops)
        {
            var previous = Contour(rect, radius);
            var previousTint = Gray(0, stops[0].alpha);
            for (var i = 1; i < stops.Length; i++)
            {
                var stop = stops[i];
                var outer = Rect.MinMaxRect(rect.xMin, rect.yMin - stop.bottom, rect.xMax + stop.right, rect.yMax);
                var current = Contour(outer, radius);
                var tint = Gray(0, stop.alpha);
                AddRing(mesh, current, previous, tint, previousTint);
                previous = current;
                previousTint = tint;
            }
        }

        private void AddChecker(VertexHelper mesh, Rect rect, Vector2 radius)
        {
            // One cell per source pixel in the 208 × 48 interior. Stretch the grid
            // with the face so a wider control keeps the same bounded mesh size.
            const int columns = 208;
            const int rows = 48;
            var cellWidth = rect.width / columns;
            var cellHeight = rect.height / rows;
            var rx = Mathf.Min(rect.width / 2, radius.x);
            for (var y = 0; y < rows; y++)
            {
                var depth = (y + .5f) * cellHeight;
                var corner = 1 - Mathf.Clamp01(Mathf.Min(depth, rect.height - depth) / radius.y);
                var cut = rx * (1 - Mathf.Sqrt(1 - corner * corner));
                var vertical = (float)y / (rows - 1);
                var alpha = (byte)Mathf.RoundToInt(Mathf.Lerp(46, 54, vertical));
                var light = Gray((byte)Mathf.RoundToInt(Mathf.Lerp(250, 195, vertical)), alpha);
                var dark = Gray(10, alpha);
                for (var x = 0; x < columns; x++)
                {
                    var left = Mathf.Max(rect.xMin + cut, rect.xMin + x * cellWidth);
                    var right = Mathf.Min(rect.xMax - cut, rect.xMin + (x + 1) * cellWidth);
                    if (right <= left) continue;
                    var top = rect.yMax - y * cellHeight;
                    AddQuad(mesh, left, right, top, top - cellHeight, (x + y) % 2 == 0 ? light : dark);
                }
            }
        }

        private static void AddQuad(VertexHelper mesh, float left, float right, float top, float bottom, Color32 tint)
        {
            var start = mesh.currentVertCount;
            mesh.AddVert(new Vector2(left, bottom), tint, Vector2.zero);
            mesh.AddVert(new Vector2(left, top), tint, Vector2.zero);
            mesh.AddVert(new Vector2(right, top), tint, Vector2.zero);
            mesh.AddVert(new Vector2(right, bottom), tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }

        private static void AddFace(VertexHelper mesh, Rect rect, Vector2 radius, Color32 tint)
        {
            AddEdgeFeather(mesh, rect, radius, tint);
            AddFill(mesh, rect, radius, tint);
        }

        private static void AddOutline(VertexHelper mesh, Rect rect, Vector2 radius, float width, Color32 tint)
        {
            AddEdgeFeather(mesh, rect, radius, tint);
            AddRing(mesh, Contour(rect, radius), Contour(Inset(rect, width, width), RadiusAtInset(radius, width, width)),
                tint, tint);
        }

        private static void AddEdgeFeather(VertexHelper mesh, Rect rect, Vector2 radius, Color32 tint)
        {
            var clear = tint;
            clear.a = 0;
            AddRing(mesh, Contour(Inset(rect, -Feather, -Feather), radius + Vector2.one * Feather),
                Contour(rect, radius), clear, tint);
        }

        private static void AddFill(VertexHelper mesh, Rect rect, Vector2 radius, Color32 tint) =>
            AddFill(mesh, rect, Contour(rect, radius), tint);

        private static void AddFill(VertexHelper mesh, Rect rect, List<Vector2> outline, Color32 tint)
        {
            var start = mesh.currentVertCount;
            mesh.AddVert(rect.center, tint, Vector2.zero);
            foreach (var point in outline) mesh.AddVert(point, tint, Vector2.zero);
            for (var i = 0; i < outline.Count; i++)
                mesh.AddTriangle(start, start + i + 1, start + (i + 1) % outline.Count + 1);
        }

        private Color32 Gray(byte gray, byte alpha = 255) => Tint(gray, gray, gray, alpha);

        private Color32 Tint(byte r, byte g, byte b, byte alpha = 255) =>
            new Color32(r, g, b, (byte)Mathf.RoundToInt(alpha * color.a));

        private static List<Vector2> Contour(Rect rect, Vector2 radius) =>
            Points(rect, new Vector2(Mathf.Min(radius.x, rect.width / 2), Mathf.Min(radius.y, rect.height / 2)));

        private static Vector2 RadiusAtInset(Vector2 radius, float x, float y) =>
            Vector2.Max(Vector2.zero, radius - new Vector2(x, y));

        private static Rect Inset(Rect rect, float x, float y) =>
            Rect.MinMaxRect(rect.xMin + x, rect.yMin + y, rect.xMax - x, rect.yMax - y);
    }
}
