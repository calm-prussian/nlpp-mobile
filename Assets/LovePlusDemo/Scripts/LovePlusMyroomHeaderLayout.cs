using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Shared portrait-header geometry in the existing 240px logical canvas.</summary>
    internal static class LovePlusMyroomHeaderLayout
    {
        internal const float Height = 22f;
        internal static readonly Vector2 MailIconSize = new Vector2(34, 27.2f);

        internal static void StyleCaption(Text label)
        {
            label.alignment = TextAnchor.MiddleCenter;
            label.alignByGeometry = true;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
        }

        internal static Vector2 IconSize(string icon)
        {
            switch (icon)
            {
                case "scdule": case "tel": return new Vector2(32, 32);
                case "mail": return MailIconSize;
                case "option": return new Vector2(36, 36);
                // Enlarge both axes so the folded map retains its source ratio.
                case "map": return new Vector2(44, 44);
                default: return new Vector2(40, 40);
            }
        }

        internal static void PlaceIcon(RectTransform rect, Vector2 size, string icon = null)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(icon == "game" ? 0 : 2, icon == "web" ? 0 : -2);
            rect.sizeDelta = size;
        }
    }
}
