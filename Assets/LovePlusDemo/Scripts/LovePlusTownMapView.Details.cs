using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusTownMapView
    {
        private void CreatePlaceFooter(RectTransform card, float width, int? level, int progress, int[] attributes, bool specialMood)
        {
            var footer = Rect("Original Place Status", card, new Vector2(0, 44), new Vector2(width - 20, 76));
            footer.anchorMin = footer.anchorMax = new Vector2(.5f, 0);
            var tabWidth = (width - 22) * .55f;
            var tab = Rect("Original Place Level Tab", footer,
                new Vector2(-(width - 22) / 2 + tabWidth / 2, -13), new Vector2(tabWidth, 21));
            // One mesh owns the whole outline and its bar divider, so the
            // tab's vertical edge meets the bar's round cap without a gap.
            var contour = Rect("Joined Place Level Contour", footer, new Vector2(0, -19.5f), new Vector2(width - 22, 34));
            contour.SetAsFirstSibling();
            var contourArt = contour.gameObject.AddComponent<LovePlusTownMapStatusGraphic>();
            contourArt.Configure(7); contourArt.raycastTarget = false;
            var caption = Label(tab, "Place Level", "地点Lv.", new Vector2(-tabWidth / 2 + 29, -1), new Vector2(50, 18), 10);
            caption.color = Color.black; caption.alignment = TextAnchor.MiddleLeft;
            if (level == 0)
                LovePlusTownMapStatusUi.Graphic(tab, "Original Level Zero", 6,
                    new Vector2(-tabWidth / 2 + 65, -1), new Vector2(12, 12));
            else
                Label(tab, "Place Level Number", level?.ToString() ?? "—", new Vector2(-tabWidth / 2 + 65, -1), new Vector2(18, 16), 12).color = Color.black;
            if (level.HasValue)
            {
                var bar = Rect("Level Progress Frame", footer, new Vector2(0, -30), new Vector2(width - 22, 13));
                var track = Rect("Level Track", bar, Vector2.zero, new Vector2(width - 30, 5));
                track.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color32(135, 135, 135, 255);
                var amount = Rect("Level Progress", track, Vector2.zero, Vector2.zero);
                amount.anchorMin = Vector2.zero; amount.anchorMax = new Vector2(Mathf.Clamp01(progress / 100f), 1);
                amount.offsetMin = amount.offsetMax = Vector2.zero;
                amount.gameObject.AddComponent<UnityEngine.UI.Image>().color = new Color32(251, 192, 23, 255);
            }
            if (specialMood)
            {
                var badge = Rect("Special Mood", footer, new Vector2(tabWidth / 2 + 2, -13),
                    new Vector2(width - 30 - tabWidth, 13));
                var pill = badge.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                pill.ConfigureBorder(6.5f, 0, Color.clear);
                pill.color = new Color32(237, 168, 190, 255);
                pill.raycastTarget = false;
                Label(badge, "Mood Label", "非常有氛围", Vector2.zero, badge.sizeDelta, 9).color = Color.white;
            }
            if (attributes == null) return;
            for (var index = 0; index < 2; index++)
            {
                var attribute = attributes[index];
                if (attribute < 0 || attribute >= 4 || attributes[index + 2] == 0) continue;
                var x = width / 2 - 60 + index * 36;
                LovePlusTownMapStatusUi.CreateForPlayerAbility(footer, font, new Vector2(x, 0), attribute, attributes[index + 2]);
            }
        }
    }
}
