using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Demo.LovePlusIconMenuFrame;
using static LovePlus.Demo.LovePlusRoundedRectGraphic;

namespace LovePlus.Demo
{
    public enum LovePlusWindowStyle
    {
        InventoryPattern, PopupOutline, ItemPanel, TelephoneGlass, TelephoneGray, TelephoneDialog,
        TelephonePlus, PlayData, ItemPopupPlus, MailPopup, InventoryPatternRounded
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusWindowFrame : MaskableGraphic
    {
        private const float DialogDividerTop = 35;
        private const float DialogHeaderHeight = 38;
        private static readonly Vector4 DialogFaceInsets = new Vector4(4.75f, 4.75f, 5.5f, 3.75f);
        private static Texture2D inventoryPattern;
        private LovePlusWindowStyle style;
        private LovePlusWindowFrame patternLayer;
        private LovePlusWindowFrame patternOwner;
        private bool dialogHasTitle;

        public LovePlusWindowFrame()
        {
            useLegacyMeshGeneration = false;
        }

        public static Vector2 ReferenceSize(LovePlusWindowStyle style) => style switch
        {
            LovePlusWindowStyle.InventoryPattern or LovePlusWindowStyle.InventoryPatternRounded => new Vector2(221, 189),
            LovePlusWindowStyle.PopupOutline => new Vector2(176, 136),
            LovePlusWindowStyle.ItemPanel => new Vector2(240, 232),
            LovePlusWindowStyle.TelephoneGlass => new Vector2(232, 216),
            LovePlusWindowStyle.TelephoneGray => new Vector2(214, 232),
            LovePlusWindowStyle.TelephoneDialog => new Vector2(222, 224),
            LovePlusWindowStyle.TelephonePlus => new Vector2(220, 148),
            LovePlusWindowStyle.PlayData => new Vector2(216, 200),
            LovePlusWindowStyle.ItemPopupPlus => new Vector2(232, 181),
            LovePlusWindowStyle.MailPopup => new Vector2(216, 184),
            _ => throw new System.ArgumentOutOfRangeException(nameof(style))
        };

        public static LovePlusWindowFrame Create(Transform parent, string name, LovePlusWindowStyle style,
            Vector2 position, Vector2? size = null)
        {
            var reference = ReferenceSize(style);
            var dimensions = size ?? reference;
            if (!(dimensions.x >= 24 && dimensions.y >= 24) ||
                float.IsInfinity(dimensions.x) || float.IsInfinity(dimensions.y))
                throw new System.ArgumentOutOfRangeException(nameof(size));

            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = dimensions;
            var frame = rect.gameObject.AddComponent<LovePlusWindowFrame>();
            frame.style = style;
            frame.raycastTarget = false;
            if (style is LovePlusWindowStyle.InventoryPattern or LovePlusWindowStyle.InventoryPatternRounded or
                LovePlusWindowStyle.TelephoneDialog)
            {
                var pattern = new GameObject("Inventory Pattern", typeof(RectTransform)).GetComponent<RectTransform>();
                pattern.SetParent(rect, false);
                pattern.anchorMin = Vector2.zero;
                pattern.anchorMax = Vector2.one;
                pattern.offsetMin = pattern.offsetMax = Vector2.zero;
                var graphic = pattern.gameObject.AddComponent<LovePlusWindowFrame>();
                graphic.patternOwner = frame;
                graphic.raycastTarget = false;
                frame.patternLayer = graphic;
                graphic.SetAllDirty();
            }
            frame.SetAllDirty();
            return frame;
        }

        public static (LovePlusWindowFrame frame, ScrollRect scroll) CreateTelephoneDialog(Transform parent, Font font,
            string name, Vector2 position, float contentHeight, string title = null, Vector2? size = null)
        {
            var hasTitle = !string.IsNullOrWhiteSpace(title);
            if (hasTitle && size.HasValue && size.Value.y < DialogHeaderHeight + 6)
                throw new System.ArgumentOutOfRangeException(nameof(size));
            var frame = Create(parent, name, LovePlusWindowStyle.TelephoneDialog, position, size);
            if (hasTitle) frame.CreateDialogTitle(font, title);
            return (frame, frame.CreateVerticalScroll(contentHeight));
        }

        public Text CreateDialogTitle(Font font, string title)
        {
            dialogHasTitle = true;
            SetVerticesDirty();
            patternLayer.SetVerticesDirty();
            var header = new GameObject("Dialog Title", typeof(RectTransform)).GetComponent<RectTransform>();
            header.SetParent(transform, false);
            header.anchorMin = new Vector2(0, 1);
            header.anchorMax = Vector2.one;
            header.offsetMin = new Vector2(8, -DialogDividerTop);
            header.offsetMax = new Vector2(-8, -DialogFaceInsets.w);
            var text = header.gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.text = title;
            text.fontSize = 17;
            text.alignment = TextAnchor.MiddleCenter;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 10;
            text.resizeTextMaxSize = 17;
            text.supportRichText = false;
            text.color = new Color32(34, 34, 34, 255);
            text.raycastTarget = false;
            return text;
        }

        public override Texture mainTexture => patternOwner != null ? InventoryPattern() : s_WhiteTexture;

        public ScrollRect CreateVerticalScroll(float contentHeight)
        {
            // Keep the clipping edges just inside each style's visible face.
            (float top, float bottom, float scrollbarRight) = style switch
            {
                LovePlusWindowStyle.InventoryPattern or LovePlusWindowStyle.InventoryPatternRounded => (5, 6, 6),
                LovePlusWindowStyle.PopupOutline => (8, 8, 6),
                LovePlusWindowStyle.ItemPanel => (11, 11, 9),
                LovePlusWindowStyle.TelephoneGlass => (5, 6, 7),
                LovePlusWindowStyle.TelephoneGray => (5, 10, 9),
                LovePlusWindowStyle.TelephoneDialog => (dialogHasTitle ? DialogHeaderHeight + 1 : 5, 6, 7),
                LovePlusWindowStyle.TelephonePlus or LovePlusWindowStyle.ItemPopupPlus => (4, 5, 4),
                LovePlusWindowStyle.PlayData => (3, 4, 2),
                LovePlusWindowStyle.MailPopup => (12, 12, 6),
                _ => throw new System.ArgumentOutOfRangeException(nameof(style))
            };
            return LovePlusWindowScrollView.Create(rectTransform, contentHeight, top, bottom, scrollbarRight);
        }

        public override Color color
        {
            get => base.color;
            set
            {
                base.color = value;
                if (patternLayer != null) patternLayer.SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (rect.width < 24 || rect.height < 24) return;
            var opacity = color.a;

            if (patternOwner != null)
            {
                if (patternOwner.style == LovePlusWindowStyle.TelephoneDialog)
                {
                    var insets = DialogFaceInsets;
                    if (patternOwner.dialogHasTitle) insets.w = DialogHeaderHeight;
                    if (insets.y + insets.w < rect.height)
                        DrawPattern(mesh, rect, Contour(rect, insets, 10, 10));
                }
                else DrawPattern(mesh, rect, Contour(rect, new Vector4(4.8f, 4.5f, 5, 3),
                    patternOwner.InventoryTopRadius, 8));
                return;
            }

            switch (style)
            {
                case LovePlusWindowStyle.InventoryPattern:
                case LovePlusWindowStyle.InventoryPatternRounded:
                    var inventoryOuter = Contour(rect, new Vector4(.4f, .7f, .8f, 0), InventoryTopRadius, 8);
                    var inventoryInner = Contour(rect, new Vector4(4.8f, 4.5f, 5, 3), InventoryTopRadius, 8);
                    AddBand(mesh, inventoryOuter, inventoryInner, InventoryBorder, opacity, opacity);
                    break;
                case LovePlusWindowStyle.PopupOutline:
                    var popup = Inset(rect, new Vector4(2, 4, 2, 4));
                    AddRing(mesh, Contour(popup, Vector4.zero, 3, 3), Contour(popup, Vector4.one, 3, 3),
                        Gray(186), Gray(186));
                    AddRing(mesh, Contour(popup, Vector4.one, 3, 3), Contour(popup, Vector4.one * 2, 3, 3),
                        Gray(150), Gray(150));
                    AddRing(mesh, Contour(popup, Vector4.one * 2, 3, 3), Contour(popup, Vector4.one * 3, 3, 3),
                        Gray(80), Gray(80));
                    break;
                case LovePlusWindowStyle.ItemPanel:
                    DrawSurface(mesh, Inset(rect, new Vector4(7.3f, 9.7f, 7, 10)), 5.6f, 0, Gray(255), Gray(255));
                    break;
                case LovePlusWindowStyle.TelephoneGlass:
                    DrawSurface(mesh, Inset(rect, new Vector4(3, 2.75f, 3.75f, 2)), 5.5f, 2, Gray(170), Gray(255, 68));
                    break;
                case LovePlusWindowStyle.TelephoneGray:
                    var telephone = Inset(rect, new Vector4(1.3f, 6, 5, .25f));
                    DrawTelephoneShadow(mesh, Contour(telephone, Vector4.zero, 5, 5), opacity);
                    DrawSurface(mesh, telephone, 5, 3, Gray(255), Gray(123));
                    break;
                case LovePlusWindowStyle.TelephoneDialog:
                    var dialogBorder = new Color32(153, 170, 170, Gray(0).a);
                    AddRing(mesh, Contour(rect, new Vector4(.4f, .2f, .9f, .2f), 10, 10),
                        Contour(rect, DialogFaceInsets, 10, 10), dialogBorder, dialogBorder);
                    if (dialogHasTitle && rect.height >= DialogHeaderHeight + 6)
                    {
                        var header = DialogFaceInsets;
                        header.y = rect.height - DialogDividerTop;
                        AddFace(mesh, Contour(rect, header, 10, 0),
                            new Vector2(rect.center.x, rect.yMax - DialogDividerTop / 2), Gray(255, 221));
                        var divider = Inset(rect, new Vector4(DialogFaceInsets.x, rect.height - DialogHeaderHeight,
                            DialogFaceInsets.z, DialogDividerTop));
                        AddFace(mesh, Contour(divider, Vector4.zero, 0, 0), divider.center, Gray(160));
                    }
                    break;
                case LovePlusWindowStyle.TelephonePlus:
                case LovePlusWindowStyle.ItemPopupPlus:
                    DrawSurface(mesh, rect, style == LovePlusWindowStyle.TelephonePlus ? 5 : 8, 3, Gray(170), Gray(255));
                    break;
                case LovePlusWindowStyle.PlayData:
                    DrawSurface(mesh, rect, 5, 0, Gray(255), Gray(255));
                    break;
                case LovePlusWindowStyle.MailPopup:
                    var mail = Inset(rect, new Vector4(5, 10, 5, 11));
                    var feather = MailEdgeFeather();
                    AddFace(mesh, Contour(mail, Vector4.zero, 0, 0), mail.center, Gray(255));
                    DrawMailEdge(mesh, mail.xMin, mail.xMax, mail.yMax, 6, .25f, feather, Gray(123));
                    DrawMailEdge(mesh, mail.xMin, mail.xMax, mail.yMin, 0, -4.5f, -feather,
                        new Color32(162, 213, 213, Gray(255).a));
                    break;
            }

            if (LovePlusWindowMotifs.Supports(style))
            {
                var clip = style switch
                {
                    LovePlusWindowStyle.PlayData => rect,
                    LovePlusWindowStyle.MailPopup => Inset(rect, new Vector4(5, 11, 5, 11)),
                    _ => Inset(rect, Vector4.one * 3)
                };
                LovePlusWindowMotifs.Draw(mesh, style, rect, clip, Gray(255).a);
            }

            Color32 Gray(byte value, byte alpha = 255) =>
                new Color32(value, value, value, (byte)Mathf.RoundToInt(alpha * opacity));

            Color32 InventoryBorder(int index, Vector2 point, float alpha) =>
                rect.yMax - point.y <= 3.01f ? new Color32(164, 164, 171, (byte)Mathf.RoundToInt(255 * alpha))
                    : new Color32(153, 170, 170, (byte)Mathf.RoundToInt(255 * alpha));
        }

        private float InventoryTopRadius => style == LovePlusWindowStyle.InventoryPatternRounded ? 8 : 0;

        private float MailEdgeFeather()
        {
            var root = canvas.rootCanvas;
            var camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            var origin = RectTransformUtility.WorldToScreenPoint(camera, rectTransform.position);
            var above = RectTransformUtility.WorldToScreenPoint(camera, rectTransform.TransformPoint(Vector3.up));
            // A fixed local width can fall between pixel centers in a scaled preview.
            return 1.2f / Mathf.Max(.6f, (above - origin).magnitude);
        }

        private static void DrawMailEdge(VertexHelper mesh, float left, float right, float edge,
            float leftDepth, float rightDepth, float feather, Color32 tint)
        {
            var clear = tint;
            clear.a = 0;
            var first = mesh.currentVertCount;
            mesh.AddVert(new Vector2(left, edge), tint, Vector2.zero);
            mesh.AddVert(new Vector2(right, edge), tint, Vector2.zero);
            mesh.AddVert(new Vector2(left, edge + leftDepth), tint, Vector2.zero);
            mesh.AddVert(new Vector2(right, edge + rightDepth), tint, Vector2.zero);
            mesh.AddVert(new Vector2(left, edge + leftDepth + feather), clear, Vector2.zero);
            mesh.AddVert(new Vector2(right, edge + rightDepth + feather), clear, Vector2.zero);
            mesh.AddTriangle(first, first + 2, first + 1);
            mesh.AddTriangle(first + 2, first + 3, first + 1);
            mesh.AddTriangle(first + 2, first + 4, first + 3);
            mesh.AddTriangle(first + 4, first + 5, first + 3);
        }

        private static void DrawSurface(VertexHelper mesh, Rect rect, float radius, float thickness,
            Color32 border, Color32 fill)
        {
            var outer = Contour(rect, Vector4.zero, radius, radius);
            var clear = border;
            clear.a = 0;
            AddRing(mesh, Contour(rect, Vector4.one * -.35f, radius, radius), outer, clear, border);
            var face = outer;
            if (thickness > 0)
            {
                face = Contour(rect, Vector4.one * thickness, radius, radius);
                AddRing(mesh, outer, face, border, border);
            }
            AddFace(mesh, face, rect.center, fill);
        }

        private static void DrawTelephoneShadow(VertexHelper mesh, List<Vector2> outline, float opacity)
        {
            var middle = new List<Vector2>(outline.Count);
            var end = new List<Vector2>(outline.Count);
            for (var i = 0; i < outline.Count; i++)
            {
                var normal = OutwardNormal(outline, i);
                var spread = new Vector2(Mathf.Max(0, normal.x) * 3, Mathf.Min(0, normal.y) * 5);
                middle.Add(outline[i] + .5f * spread);
                end.Add(outline[i] + spread);
            }
            var soft = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(85 * opacity));
            var core = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(153 * opacity));
            AddRing(mesh, end, middle, Color.clear, soft);
            AddRing(mesh, middle, outline, soft, core);
        }

        private static List<Vector2> Contour(Rect rect, Vector4 insets, float topRadius, float bottomRadius)
        {
            var inset = Inset(rect, insets);
            var maximum = Mathf.Min(inset.width, inset.height) / 2;
            var top = new Vector2(Radius(topRadius, insets.x), Radius(topRadius, insets.w));
            var bottom = new Vector2(Radius(bottomRadius, insets.x), Radius(bottomRadius, insets.y));
            return Points(inset, top, new Vector2(Radius(topRadius, insets.z), top.y),
                new Vector2(Radius(bottomRadius, insets.z), bottom.y), bottom);

            float Radius(float value, float edge) => Mathf.Clamp(value - edge, 0, maximum);
        }

        private static Rect Inset(Rect rect, Vector4 amount) =>
            Rect.MinMaxRect(rect.xMin + amount.x, rect.yMin + amount.y, rect.xMax - amount.z, rect.yMax - amount.w);

        private void DrawPattern(VertexHelper mesh, Rect rect, List<Vector2> outline)
        {
            AddVertex(rect.center);
            foreach (var point in outline) AddVertex(point);
            for (var i = 0; i < outline.Count; i++)
                mesh.AddTriangle(0, i + 1, (i + 1) % outline.Count + 1);

            void AddVertex(Vector2 point) => mesh.AddVert(point, new Color(1, 1, 1, patternOwner.color.a),
                new Vector2((point.x - rect.xMin) / 5, (rect.yMax - point.y + 1) / 5));
        }

        private static Texture2D InventoryPattern()
        {
            if (inventoryPattern != null) return inventoryPattern;
            // Source has a 3 × 3 dot in every 5 × 5 cell with two distinct alpha levels.
            inventoryPattern = new Texture2D(5, 5, TextureFormat.RGBA32, false)
            {
                name = "Inventory Window Pattern",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };
            var pixels = new Color32[25];
            for (var i = 0; i < pixels.Length; i++)
                pixels[i] = i % 5 < 3 && i / 5 < 3 ? new Color32(254, 254, 254, 187) : new Color32(255, 255, 255, 136);
            inventoryPattern.SetPixels32(pixels);
            inventoryPattern.Apply(false, true);
            return inventoryPattern;
        }
    }
}
