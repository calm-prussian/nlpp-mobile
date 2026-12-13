using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    // Reconstruct the small ClockInfo badges with UI geometry and dynamic glyphs.
    // Their outlines and lettering therefore follow the Canvas pixel density.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusHudBadgeGraphic : MaskableGraphic
    {
        private static readonly string[] SeasonNames = { "SPRING", "SUMMER", "AUTUMN", "WINTER" };
        private static readonly string[] SeasonGlyphs = { "春", "夏", "秋", "冬" };
        private static readonly Color32[] SeasonColors =
        {
            new Color32(186, 219, 153, 255), new Color32(154, 212, 229, 255),
            new Color32(245, 204, 105, 255), new Color32(191, 191, 224, 255)
        };
        private static readonly Color32 Frame = new Color32(166, 177, 180, 255);
        private readonly Text[] seasonLetters = new Text[9];
        private Text seasonGlyph;
        private Text modeLabel;
        private Image nativeModeIcon;
        private Image nativeMonthGlyph;
        private Image nativeMonthUnit;
        private bool friend;
        private bool skip;
        private int season = -1;
        private int month;

        public int SeasonIndex => season;

        public void InitializeSeason(Font font)
        {
            raycastTarget = false;
            var orbit = new GameObject("Season Rotating Lettering", typeof(RectTransform));
            orbit.transform.SetParent(transform, false);
            ((RectTransform)orbit.transform).sizeDelta = new Vector2(60f, 60f);
            orbit.AddComponent<LovePlusRectTransformRotator>().Initialize(-16f);
            for (var index = 0; index < seasonLetters.Length; index++)
            {
                var angle = 225f + index * 13f;
                var radians = angle * Mathf.Deg2Rad;
                var label = AddLabel(orbit.transform, "Season Letter " + index, font, 6,
                    new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)) * 20.5f,
                    new Vector2(7f, 9f), Color.white);
                label.rectTransform.localEulerAngles = new Vector3(0f, 0f, angle + 90f);
                seasonLetters[index] = label;
            }
            seasonGlyph = AddLabel(transform, "Season Text", font, 24,
                new Vector2(0f, 1f), new Vector2(30f, 32f), new Color32(136, 145, 145, 255));
            SetSeason(1);
        }

        public void SetSeason(uint value)
        {
            var index = (int)Mathf.Min(value, 3);
            if (season == index && month == 0) return;
            month = 0;
            if (nativeMonthGlyph != null) nativeMonthGlyph.gameObject.SetActive(false);
            if (nativeMonthUnit != null) nativeMonthUnit.gameObject.SetActive(false);
            seasonGlyph.gameObject.SetActive(true);
            season = index;
            seasonGlyph.text = SeasonGlyphs[index];
            for (var letter = 0; letter < seasonLetters.Length; letter++)
                seasonLetters[letter].text = letter < SeasonNames[index].Length ? SeasonNames[index][letter].ToString() : "";
            SetVerticesDirty();
        }

        public void SetMonth(int value)
        {
            if (value < 1 || value > 12) throw new System.ArgumentOutOfRangeException(nameof(value));
            if (month == value) return;
            month = value;
            season = LovePlus.Scenario.LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(value);
            seasonGlyph.text = value + "月";
            var sprite = LovePlus.Content.LovePlusResources.Load<Sprite>("LovePlusDemo/UI/ScenarioHud/ClockInfo/main_left_tex_month" + value);
            var unit = LovePlus.Content.LovePlusResources.Load<Sprite>("LovePlusDemo/UI/ScenarioHud/ClockInfo/main_left_marutuki_mounth");
            if (sprite != null && unit != null)
            {
                if (nativeMonthGlyph == null)
                {
                    var host = new GameObject("Original Month Glyph", typeof(RectTransform), typeof(LovePlusHighDefinitionUiImage));
                    host.transform.SetParent(transform, false);
                    nativeMonthGlyph = host.GetComponent<Image>();
                    nativeMonthGlyph.preserveAspect = true;
                    nativeMonthGlyph.raycastTarget = false;
                }
                if (nativeMonthUnit == null)
                {
                    var host = new GameObject("Original Month Unit", typeof(RectTransform), typeof(LovePlusHighDefinitionUiImage));
                    host.transform.SetParent(transform, false);
                    nativeMonthUnit = host.GetComponent<Image>();
                    nativeMonthUnit.preserveAspect = true;
                    nativeMonthUnit.raycastTarget = false;
                }
                // Shrink the previous 19.8px number by 2.5 logical pixels and
                // center both original panes together inside the white disc.
                // HD atlas dimensions never participate in this geometry.
                var scale = 17.3f / sprite.rect.height;
                var numberSize = sprite.rect.size * scale;
                var unitSize = unit.rect.size * scale;
                var unitGap = value < 10 ? 2.4f : 1.5f;
                var unitOffset = new Vector2((sprite.rect.width + unit.rect.width) * .5f + unitGap,
                    -6f / .9f) * scale;
                var min = Vector2.Min(-numberSize * .5f, unitOffset - unitSize * .5f);
                var max = Vector2.Max(numberSize * .5f, unitOffset + unitSize * .5f);
                var center = (min + max) * .5f;
                nativeMonthGlyph.rectTransform.anchoredPosition = -center;
                nativeMonthGlyph.rectTransform.sizeDelta = numberSize;
                nativeMonthGlyph.sprite = sprite;
                nativeMonthUnit.rectTransform.anchoredPosition = unitOffset - center;
                nativeMonthUnit.rectTransform.sizeDelta = unitSize;
                nativeMonthUnit.sprite = unit;
                nativeMonthGlyph.gameObject.SetActive(true);
                nativeMonthUnit.gameObject.SetActive(true);
                seasonGlyph.gameObject.SetActive(false);
            }
            else
            {
                if (nativeMonthGlyph != null) nativeMonthGlyph.gameObject.SetActive(false);
                if (nativeMonthUnit != null) nativeMonthUnit.gameObject.SetActive(false);
                seasonGlyph.gameObject.SetActive(true);
            }
            var name = System.Globalization.CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(value).ToUpperInvariant();
            for (var letter = 0; letter < seasonLetters.Length; letter++)
                seasonLetters[letter].text = letter < name.Length ? name[letter].ToString() : "";
            SetVerticesDirty();
        }

        public void InitializeFriend(Font font)
        {
            friend = true;
            raycastTarget = false;
            modeLabel = AddLabel(transform, "Friend Badge Lettering", font, 8,
                new Vector2(0f, -11.5f), new Vector2(30f, 10f), Color.white);
            modeLabel.text = "FRIEND";
            SetModeLabel("FRIEND");
        }

        public void SetModeLabel(string value)
        {
            skip = value == "SKIP";
            if (modeLabel != null) modeLabel.text = value;
            var identity = value switch
            {
                "RT" or "REAL" => "real",
                "FRIEND" => "friend",
                "SKIP" => "skip",
                "MEMORY" => "memory",
                _ => null
            };
            var sprite = identity == null ? null : LovePlus.Content.LovePlusResources.Load<Sprite>(
                "LovePlusDemo/UI/ModeBadges/main_left_" + identity);
            if (sprite != null && nativeModeIcon == null)
            {
                // Approved artwork has its own transparent canvas. Do not pass
                // it through the previous RT atlas's crop/UV replacement map.
                var host = new GameObject("Mode Badge Artwork", typeof(RectTransform), typeof(Image));
                host.transform.SetParent(transform, false);
                nativeModeIcon = host.GetComponent<Image>();
                nativeModeIcon.rectTransform.sizeDelta = new Vector2(26, 33);
                nativeModeIcon.preserveAspect = true;
                nativeModeIcon.raycastTarget = false;
            }
            if (nativeModeIcon != null)
            {
                nativeModeIcon.sprite = sprite;
                nativeModeIcon.gameObject.SetActive(sprite != null);
            }
            if (modeLabel != null) modeLabel.gameObject.SetActive(sprite == null);
            SetVerticesDirty();
        }

        private static Text AddLabel(Transform parent, string name, Font font, int size,
            Vector2 position, Vector2 dimensions, Color tint)
        {
            var host = new GameObject(name, typeof(RectTransform));
            host.transform.SetParent(parent, false);
            var label = host.AddComponent<Text>();
            label.rectTransform.anchoredPosition = position;
            label.rectTransform.sizeDelta = dimensions;
            LovePlusFonts.Bind(label, font);
            label.fontSize = size;
            label.fontStyle = FontStyle.Bold;
            label.color = tint;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            return label;
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (nativeModeIcon != null && nativeModeIcon.gameObject.activeSelf) return;
            if (friend)
            {
                // Coordinates are authored in a 30 x 37 pane, matching the old icon.
                Disc(mesh, new Vector2(-9f, 13f), 3f, Frame);
                Disc(mesh, new Vector2(9f, 13f), 3f, Frame);
                Disc(mesh, new Vector2(0f, 4f), 13f, Color.white);
                Arc(mesh, new Vector2(0f, 4f), 13f, 10.5f, 0f, 360f, Frame);
                var center = new Vector2(0f, 4f);
                if (skip)
                {
                    //ClockInfo/main_left_skip: the mode has one amber return
                    //arrow, rather than the Friend badge's three colour sectors.
                    var amber = new Color32(239, 192, 94, 255);
                    Arc(mesh, center, 9f, 6f, 80f, 340f, amber);
                    var first = mesh.currentVertCount;
                    mesh.AddVert(Position(new Vector2(10f, 4f)), amber, Vector2.zero);
                    mesh.AddVert(Position(new Vector2(4f, 3f)), amber, Vector2.zero);
                    mesh.AddVert(Position(new Vector2(8f, -2f)), amber, Vector2.zero);
                    mesh.AddTriangle(first, first + 1, first + 2);
                }
                else
                {
                    Arc(mesh, center, 8.5f, 4f, 35f, 150f, new Color32(247, 201, 95, 255));
                    Arc(mesh, center, 8.5f, 4f, 155f, 270f, new Color32(239, 192, 94, 255));
                    Arc(mesh, center, 8.5f, 4f, 275f, 390f, new Color32(116, 199, 208, 255));
                }
                Quad(mesh, new Vector2(-1f, 3f), new Vector2(1f, 14f), Frame);
                Disc(mesh, center, 1.8f, Frame);
                Quad(mesh, new Vector2(-15f, -16.5f), new Vector2(15f, -7f), Frame);
            }
            else
            {
                Disc(mesh, Vector2.zero, 30f, Color.white);
                Arc(mesh, Vector2.zero, 26f, 15f, 0f, 360f, SeasonColors[Mathf.Max(0, season)]);
            }
        }

        private Vector2 Position(Vector2 point)
        {
            var rect = GetPixelAdjustedRect();
            var reference = friend ? new Vector2(30f, 37f) : new Vector2(60f, 60f);
            return rect.center + Vector2.Scale(point, new Vector2(rect.width / reference.x, rect.height / reference.y));
        }

        private void Quad(VertexHelper mesh, Vector2 min, Vector2 max, Color tint)
        {
            var start = mesh.currentVertCount;
            mesh.AddVert(Position(min), tint, Vector2.zero);
            mesh.AddVert(Position(new Vector2(min.x, max.y)), tint, Vector2.zero);
            mesh.AddVert(Position(max), tint, Vector2.zero);
            mesh.AddVert(Position(new Vector2(max.x, min.y)), tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }

        private void Disc(VertexHelper mesh, Vector2 center, float radius, Color tint)
        {
            Arc(mesh, center, radius, 0f, 0f, 360f, tint);
        }

        private void Arc(VertexHelper mesh, Vector2 center, float outer, float inner,
            float from, float to, Color tint)
        {
            // At most 3 degrees per segment keeps circles smooth on tall phones.
            var segments = Mathf.CeilToInt((to - from) / 3f);
            var start = mesh.currentVertCount;
            for (var index = 0; index <= segments; index++)
            {
                var radians = Mathf.Lerp(from, to, index / (float)segments) * Mathf.Deg2Rad;
                var direction = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians));
                mesh.AddVert(Position(center + direction * outer), tint, Vector2.zero);
                mesh.AddVert(Position(center + direction * inner), tint, Vector2.zero);
                if (index == 0) continue;
                var current = start + index * 2;
                mesh.AddTriangle(current - 2, current, current - 1);
                mesh.AddTriangle(current, current + 1, current - 1);
            }
        }
    }
}
