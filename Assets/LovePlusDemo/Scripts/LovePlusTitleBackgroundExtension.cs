using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.UiAnimation;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Extends the original backdrop behind the merged phone Title composition.
    /// Only the plain colour panels and repeatable mesh are extended. Original
    /// animated ornaments keep their authored hierarchy, scale and BCLAN clock.
    /// </summary>
    public sealed class LovePlusTitleBackgroundExtension : MonoBehaviour
    {
        private sealed class SourcePane
        {
            public RectTransform Rect;
            public Image Image;
            public LovePlusUiPaneData Data;
            public Sprite OverrideSprite;
            public Rect RelativeBounds = new Rect(0, 0, 1, 1);
            public Sprite Sprite => OverrideSprite != null ? OverrideSprite : Image?.sprite;
        }

        private sealed class Theme
        {
            public SourcePane Upper;
            public SourcePane Lower;
            public SourcePane UpperMesh;
            public SourcePane LowerMesh;
            public RectTransform BottomIllustration;
            public Vector3 OriginalIllustrationPosition;
        }

        private readonly Dictionary<int, Theme> themes = new Dictionary<int, Theme>();
        private readonly List<Image> tiles = new List<Image>();
        private readonly List<Sprite> derivedSprites = new List<Sprite>();
        private readonly Vector3[] corners = new Vector3[4];
        private LovePlusTitlePresentationController title;
        private RectTransform viewport;
        private LovePlusVertexColorImage upperFill;
        private LovePlusVertexColorImage lowerFill;
        private LovePlusVertexColorImage bottomFill;
        private float referenceHeight;

        public int ActiveVariant { get; private set; } = -1;
        public int ActiveTileCount { get; private set; }
        public string MeshTextureName { get; private set; }
        public Rect ViewportBounds { get; private set; }
        public float BackdropArea { get; private set; }

        public void Initialize(RectTransform targetViewport, LovePlusTitlePresentationController controller,
            float nativeHeight)
        {
            viewport = targetViewport ?? throw new ArgumentNullException(nameof(targetViewport));
            title = controller ?? throw new ArgumentNullException(nameof(controller));
            referenceHeight = nativeHeight;
            upperFill = CreateFill("Title upper backdrop extension");
            lowerFill = CreateFill("Title lower gradient extension");
            bottomFill = CreateFill("Title lower edge extension");
        }

        public void RegisterTheme(LovePlusTitleBackgroundAsset asset, GameObject originalRoot)
        {
            if (asset?.layout?.panes == null || originalRoot == null) return;
            var sourceRects = originalRoot.GetComponentsInChildren<RectTransform>(true)
                .ToDictionary(rect => rect.name, StringComparer.Ordinal);
            SourcePane Find(string name)
            {
                var data = asset.layout.panes.FirstOrDefault(pane => pane.name == name);
                return data != null && sourceRects.TryGetValue(name, out var rect)
                    ? new SourcePane { Rect = rect, Image = rect.GetComponent<Image>(), Data = data }
                    : null;
            }
            var theme = new Theme
            {
                Upper = Find("C_com_bg_07_00_2"),
                Lower = Find("C_com_bg_07_00_3"),
                UpperMesh = Find("C_com_bg_07_01_2"),
                LowerMesh = Find("C_com_bg_07_01_3")
            };
            if (asset.variant == 0)
            {
                // BG00 has a single 256x512 two-colour surface, not the split
                // C_com_bg_07 panes. Keep the original centre unchanged; extend
                // only its uniform outer colours and five-pixel mesh period.
                var paper = Find("Pic_bg_00_00_R");
                var mesh = Find("Pic_bg_00_01_R");
                if (paper?.Sprite != null && mesh?.Sprite != null)
                {
                    theme.Upper = Slice(paper, new Rect(0, 259f / 512f, 1, 253f / 512f), new Rect(0, 511, 1, 1));
                    theme.Lower = Slice(paper, new Rect(0, 0, 1, 259f / 512f), new Rect(0, 0, 1, 1));
                    // The outer250 rows have a uniform native RGB and exactly
                    // fifty grid periods. Exclude the centre transition rows.
                    theme.UpperMesh = Slice(mesh, new Rect(0, 262f / 512f, 250f / 256f, 250f / 512f), new Rect(0, 262, 250, 250));
                    theme.LowerMesh = Slice(mesh, new Rect(0, 0, 250f / 256f, 250f / 512f), new Rect(0, 0, 250, 250));
                }
            }
            else
            {
                ClipPaperToMesh(theme.Lower, theme.LowerMesh);
                theme.UpperMesh = PeriodicMesh(theme.UpperMesh, true);
                theme.LowerMesh = PeriodicMesh(theme.LowerMesh, false);
            }
            if (theme.Upper == null || theme.Lower == null) return;
            // The original Christmas ground is one static illustration. Keep
            // its native bottom-edge offset as the phone's lower edge moves;
            // no extra tree/ground/character instances are introduced.
            var illustration = Find("Pic_bg_11_02_R");
            if (illustration != null && !(asset.animation?.sections?.pai1?.entries ??
                    Array.Empty<LovePlusBclanEntry>()).Any(entry => entry.name == illustration.Data.name))
            {
                theme.BottomIllustration = illustration.Rect;
                theme.OriginalIllustrationPosition = illustration.Rect.localPosition;
            }
            themes[asset.variant] = theme;
        }

        private void ClipPaperToMesh(SourcePane paper, SourcePane mesh)
        {
            if (paper == null || mesh == null) return;
            var parent = (RectTransform)paper.Rect.parent;
            var full = BoundsIn(paper.Rect, parent);
            var grid = BoundsIn(mesh.Rect, parent);
            var clipped = Rect.MinMaxRect(Mathf.Max(full.xMin, grid.xMin), Mathf.Max(full.yMin, grid.yMin),
                Mathf.Min(full.xMax, grid.xMax), Mathf.Min(full.yMax, grid.yMax));
            if (clipped.width <= 0 || clipped.height <= 0 ||
                (clipped.size - full.size).sqrMagnitude < .0001f) return;
            // Retail lower paper reaches y=-256, but its mesh ends at -255.
            // Outside the original screen this extra opaque row would cover
            // the extension's vertical gaps. Clip it without rescaling the
            // native gradient, or changing the registered pane coordinates.
            var mask = new GameObject("Title paper outer-edge clip", typeof(RectTransform), typeof(RectMask2D));
            var rect = (RectTransform)mask.transform;
            rect.SetParent(parent, false);
            rect.SetSiblingIndex(paper.Rect.GetSiblingIndex());
            rect.anchorMin = rect.anchorMax = parent.pivot;
            rect.pivot = new Vector2(.5f, 1);
            rect.anchoredPosition = new Vector2(clipped.center.x, clipped.yMax);
            rect.sizeDelta = clipped.size;
            var position = paper.Rect.anchoredPosition;
            paper.Rect.SetParent(rect, false);
            paper.Rect.anchorMin = paper.Rect.anchorMax = rect.pivot;
            paper.Rect.anchoredPosition = position - rect.anchoredPosition;
        }

        private SourcePane PeriodicMesh(SourcePane source, bool upwards)
        {
            if (source?.Sprite == null) return source;
            var rect = source.Sprite.rect;
            const int period = 5;
            var width = Mathf.Floor(rect.width / period) * period;
            var height = Mathf.Floor(rect.height / period) * period;
            if (width <= 0 || height <= 0) return source;
            // 256 is a padded native canvas, not a repeat period. Retain the
            // original outer edge's phase and repeat fifty complete cells.
            // The authored native pane still draws the complete 256px image.
            var y = upwards ? rect.height - height : 0;
            return Slice(source, new Rect(0, y / rect.height, width / rect.width, height / rect.height),
                new Rect(0, y, width, height));
        }

        private SourcePane Slice(SourcePane original, Rect relativeBounds, Rect pixels)
        {
            var source = original.Sprite;
            pixels.position += source.rect.position;
            var sprite = Sprite.Create(source.texture, pixels, new Vector2(.5f, .5f), source.pixelsPerUnit,
                0, SpriteMeshType.FullRect);
            sprite.name = source.name + " Title extension";
            derivedSprites.Add(sprite);
            return new SourcePane { Rect = original.Rect, Image = original.Image, Data = original.Data,
                OverrideSprite = sprite, RelativeBounds = relativeBounds };
        }

        private void OnDestroy()
        {
            foreach (var sprite in derivedSprites)
                if (sprite != null)
                {
                    if (Application.isPlaying) Destroy(sprite);
                    else DestroyImmediate(sprite);
                }
            derivedSprites.Clear();
        }

        private void LateUpdate() => RefreshNow();
        private void OnRectTransformDimensionsChange() => RefreshNow();

        public void RefreshNow()
        {
            if (viewport == null || title == null || upperFill == null ||
                !themes.TryGetValue(title.BackgroundVariant, out var theme)) return;
            ActiveVariant = title.BackgroundVariant;
            ViewportBounds = viewport.rect;
            var bounds = ViewportBounds;
            if (bounds.width <= 0 || bounds.height <= 0) return;
            foreach (var candidate in themes.Values)
            {
                if (candidate.BottomIllustration == null) continue;
                var offset = ReferenceEquals(candidate, theme) ? bounds.yMin + referenceHeight / 2 : 0;
                candidate.BottomIllustration.localPosition = candidate.OriginalIllustrationPosition +
                    candidate.BottomIllustration.parent.InverseTransformVector(
                        viewport.TransformVector(new Vector3(0, offset, 0)));
            }
            var lowerBounds = SourceBounds(theme.Lower);
            var divide = Mathf.Clamp(lowerBounds.yMax, bounds.yMin, bounds.yMax);
            var gradientBottom = Mathf.Clamp(lowerBounds.yMin, bounds.yMin, divide);
            BackdropArea = 0;
            upperFill.sprite = theme.Upper.OverrideSprite;
            lowerFill.sprite = bottomFill.sprite = theme.Lower.OverrideSprite;
            SetFill(upperFill, new Rect(bounds.xMin, divide, bounds.width, bounds.yMax - divide),
                Sample(theme.Upper.Data, 1), Sample(theme.Upper.Data, 0));
            SetFill(lowerFill, new Rect(bounds.xMin, gradientBottom, bounds.width, divide - gradientBottom),
                Sample(theme.Lower.Data, Mathf.InverseLerp(lowerBounds.yMin, lowerBounds.yMax, divide)),
                Sample(theme.Lower.Data, Mathf.InverseLerp(lowerBounds.yMin, lowerBounds.yMax, gradientBottom)));
            SetFill(bottomFill, new Rect(bounds.xMin, bounds.yMin, bounds.width, gradientBottom - bounds.yMin),
                Sample(theme.Lower.Data, 0), Sample(theme.Lower.Data, 0));

            ActiveTileCount = 0;
            MeshTextureName = theme.UpperMesh?.Image?.sprite?.name;
            if (theme.UpperMesh?.Sprite != null)
                ExtendMesh(theme.UpperMesh, true);
            if (theme.LowerMesh?.Sprite != null)
                ExtendMesh(theme.LowerMesh, false);
            for (var index = ActiveTileCount; index < tiles.Count; index++)
                tiles[index].gameObject.SetActive(false);
        }

        private static Color Sample(LovePlusUiPaneData data, float y)
        {
            var top = new Color32((byte)data.color_r, (byte)data.color_g, (byte)data.color_b,
                (byte)data.color_a);
            var bottom = new Color32((byte)data.color_bl_r, (byte)data.color_bl_g,
                (byte)data.color_bl_b, (byte)data.color_bl_a);
            var result = Color.Lerp(bottom, top, y);
            result.a *= data.alpha / 255f;
            return result;
        }

        private Rect LocalBounds(RectTransform source)
            => BoundsIn(source, viewport);

        private Rect BoundsIn(RectTransform source, RectTransform relativeTo)
        {
            source.GetWorldCorners(corners);
            var minimum = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var maximum = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var corner in corners)
            {
                var point = (Vector2)relativeTo.InverseTransformPoint(corner);
                minimum = Vector2.Min(minimum, point);
                maximum = Vector2.Max(maximum, point);
            }
            return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
        }

        private Rect SourceBounds(SourcePane source)
        {
            var full = LocalBounds(source.Rect);
            var relative = source.RelativeBounds;
            return new Rect(full.xMin + relative.x * full.width, full.yMin + relative.y * full.height,
                relative.width * full.width, relative.height * full.height);
        }

        private LovePlusVertexColorImage CreateFill(string name)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            child.transform.SetParent(transform, false);
            var image = child.AddComponent<LovePlusVertexColorImage>();
            image.raycastTarget = false;
            return image;
        }

        private void SetFill(LovePlusVertexColorImage fill, Rect bounds, Color top, Color bottom)
        {
            fill.gameObject.SetActive(bounds.height > .0001f);
            Place(fill.rectTransform, bounds);
            fill.color = Color.white;
            fill.SetVertexColors(top, top, bottom, bottom);
            BackdropArea += bounds.width * bounds.height;
        }

        private void ExtendMesh(SourcePane source, bool upwards)
        {
            var original = SourceBounds(source);
            if (original.width <= .001f || original.height <= .001f) return;
            var firstColumn = Mathf.FloorToInt((ViewportBounds.xMin - original.xMin) / original.width);
            var lastColumn = Mathf.CeilToInt((ViewportBounds.xMax - original.xMin) / original.width) - 1;
            var rows = Mathf.Max(1, Mathf.CeilToInt(upwards
                ? (ViewportBounds.yMax - original.yMin) / original.height
                : (original.yMax - ViewportBounds.yMin) / original.height));
            for (var row = 0; row < rows; row++)
            for (var column = firstColumn; column <= lastColumn; column++)
            {
                var area = new Rect(original.xMin + column * original.width,
                    original.yMin + (upwards ? row : -row) * original.height,
                    original.width, original.height);
                if (!area.Overlaps(ViewportBounds)) continue;
                Image tile;
                if (ActiveTileCount == tiles.Count)
                {
                    var child = new GameObject("Title repeatable mesh extension " + tiles.Count,
                        typeof(RectTransform), typeof(CanvasRenderer));
                    child.transform.SetParent(transform, false);
                    tile = child.AddComponent<LovePlusHighDefinitionUiImage>();
                    tile.raycastTarget = false;
                    tiles.Add(tile);
                }
                else tile = tiles[ActiveTileCount];
                ActiveTileCount++;
                tile.sprite = source.Sprite;
                tile.color = Sample(source.Data, 1);
                tile.gameObject.SetActive(true);
                Place(tile.rectTransform, area);
            }
        }

        private static void Place(RectTransform rect, Rect bounds)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = bounds.center;
            rect.sizeDelta = bounds.size;
        }
    }
}
