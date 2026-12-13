using System;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Compact ItemPopupPlus clock editor; its owner commits the transaction.</summary>
    public sealed class LovePlusLplusClockPopup : MonoBehaviour
    {
        public static LovePlusLplusClockPopup Create(Transform parent, Font font, DateTime clock,
            bool alarm, Action<int, int> shift)
        {
            var rect = new GameObject("Lplus Tool Clock Popup", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 0);
            rect.anchoredPosition = new Vector2(0, 54); rect.sizeDelta = new Vector2(190, 80);
            var popup = rect.gameObject.AddComponent<LovePlusLplusClockPopup>();
            var frame = LovePlusWindowFrame.Create(rect, "Lplus Clock ItemPopupPlus",
                LovePlusWindowStyle.ItemPopupPlus, Vector2.zero, new Vector2(190, 80));
            if (alarm)
                Label("Lplus Clock Period", clock.ToString("tt", System.Globalization.CultureInfo.InvariantCulture),
                    -70, 0, 30, 16);
            else LovePlusLplusHud.Icon(frame.transform, "Lplus Clock Timer Icon", "timer-dialog",
                new Vector2(-70, 0), new Vector2(28, 23));
            var values = new[] { alarm ? (clock.Hour + 11) % 12 + 1 : clock.Hour, clock.Minute, clock.Second };
            var names = new[] { "Hours", "Minutes", "Seconds" };
            for (var i = 0; i < 3; i++)
            {
                var component = i; var x = -32 + i * 46;
                Label("Lplus Clock " + names[i], values[i].ToString("00"), x, 0, 32, 18);
                if (i < 2) Label("Lplus Clock Separator " + i, ":", x + 23, 0, 10, 16);
                Arrow("Lplus Clock Plus " + i, 1, 22);
                Arrow("Lplus Clock Minus " + i, -1, -22);

                void Arrow(string name, int delta, float y)
                {
                    var button = LovePlusUiNavigationArrow.Create(frame.transform, name, new Vector2(x, y),
                        true, () => shift(component, delta));
                    var arrow = (RectTransform)button.transform;
                    arrow.sizeDelta = new Vector2(20, 20);
                    // Right-pointing shared HD artwork rotated to the clock axis.
                    arrow.localEulerAngles = new Vector3(0, 0, delta > 0 ? 90 : -90);
                    foreach (RectTransform child in arrow) child.sizeDelta = new Vector2(20, 20);
                }
            }
            popup.Fit();
            return popup;

            void Label(string name, string value, float x, float y, float width, int size)
            {
                var label = new GameObject(name, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
                label.transform.SetParent(frame.transform, false);
                label.rectTransform.anchoredPosition = new Vector2(x, y);
                label.rectTransform.sizeDelta = new Vector2(width, 28);
                LovePlusFonts.Bind(label, font); label.text = value; label.fontSize = size;
                label.color = LovePlusTitleBar.TitleColor; label.alignment = TextAnchor.MiddleCenter;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.verticalOverflow = VerticalWrapMode.Overflow; label.raycastTarget = false;
            }
        }

        private void OnRectTransformDimensionsChange() => Fit();
        private void Fit()
        {
            var rect = (RectTransform)transform;
            if (!(rect.parent is RectTransform parent) || parent.rect.width <= 0) return;
            var scale = Mathf.Min(1, Mathf.Max(24, parent.rect.width - 16) / 190);
            if (!Mathf.Approximately(rect.localScale.x, scale)) rect.localScale = Vector3.one * scale;
        }
    }
}
