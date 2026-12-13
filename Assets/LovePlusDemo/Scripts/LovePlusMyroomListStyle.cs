using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Shared presentation for mail composition and the room inventory. No game state is owned here.</summary>
    internal static class LovePlusMyroomListStyle
    {
        internal static readonly Color Ink = new Color(.25f, .26f, .27f);

        internal static RectTransform Panel(Transform parent, string name)
        {
            var frame = Rect(name, parent, new Vector2(0, 4), new Vector2(224, 224));
            frame.gameObject.AddComponent<LovePlusMailComposePanelGraphic>().raycastTarget = false;
            return frame;
        }

        internal static void Tabs(Transform parent, Font font, string stackName, string tabPrefix,
            string previousName, string nextName, IReadOnlyList<int> categories, int selected,
            IReadOnlyList<string> labels, IReadOnlyList<Color32> colors, Action<int> select, bool fiveLayerStack = false,
            Action arrowActivated = null)
        {
            const float baseline = 4 + 224 / 2f - LovePlusMailComposePanelGraphic.HeaderHeight + LovePlusMailComposePanelGraphic.DividerThickness / 2;
            var viewport = Rect(stackName, parent, new Vector2(0, baseline + 13.5f), new Vector2(144, 27));
            viewport.gameObject.AddComponent<RectMask2D>();
            var order = categories.ToList();
            var current = order.IndexOf(selected);
            // Back tabs first; the selected tab owns the front face and its hit area.
            int Offset(int category)
            {
                var offset = (order.IndexOf(category) - current + categories.Count) % categories.Count;
                return offset > categories.Count / 2 ? offset - categories.Count : offset;
            }
            foreach (var category in categories.OrderBy(c => fiveLayerStack ? -Math.Abs(Offset(c)) : c == selected ? 1 : 0))
            {
                var offset = Offset(category);
                if (fiveLayerStack && Math.Abs(offset) > 2) continue;
                var x = fiveLayerStack ? offset == 0 ? 0 : Math.Sign(offset) * (Math.Abs(offset) == 1 ? 30 : 47)
                    : offset == 0 ? 0 : offset == 1 ? 38 : offset == -1 ? -38 : 0;
                var active = category == selected;
                var width = fiveLayerStack ? active ? 58 : Math.Abs(offset) == 1 ? 50 : 46 : active ? 66 : 58;
                var tab = Rect(tabPrefix + category, viewport, new Vector2(x, active ? -4 : -5.5f), new Vector2(width, active ? 27 : 24));
                Rounded(tab, "Border", Vector2.zero, tab.sizeDelta, 6, LovePlusMailComposePanelGraphic.FrameColor);
                Rounded(tab, "White Edge", new Vector2(0, -1), tab.sizeDelta - new Vector2(2.4f, 2.4f), 5, Color.white);
                Rounded(tab, "Color", new Vector2(0, -2), tab.sizeDelta - new Vector2(6, 6), 4, colors[category]);
                Label(tab, font, "Category Label", labels[category], new Vector2(0, -1), new Vector2(fiveLayerStack ? width - 6 : 56, 22), fiveLayerStack ? 11 : 12, Ink);
                Hit(tab, tab.sizeDelta, () => select(category));
            }
            Arrow(false, -90, previousName);
            Arrow(true, 90, nextName);

            void Arrow(bool right, float x, string name)
            {
                var button = Rect(name, parent, new Vector2(x, 96), new Vector2(28, 28));
                var graphic = button.gameObject.AddComponent<LovePlusGalleryArrowGraphic>();
                graphic.Configure(right); graphic.raycastTarget = false;
                Hit(button, new Vector2(32, 34), () =>
                {
                    arrowActivated?.Invoke();
                    select(categories[(current + (right ? 1 : categories.Count - 1)) % categories.Count]);
                });
            }
        }

        internal static RectTransform Option(Transform parent, string name, Vector2 position,
            bool selected = false, float radius = 7, Vector2? dimensions = null)
        {
            var size = dimensions ?? new Vector2(200, 30);
            var row = Rect(name, parent, position, size);
            Rounded(row, "Shadow", new Vector2(0, -1.4f), size, radius, new Color(0, 0, 0, .22f));
            Rounded(row, "Border", Vector2.zero, size, radius, selected ? new Color(.40f, .89f, .91f) : new Color(.64f, .65f, .65f));
            var inset = selected ? 2f : .8f;
            Rounded(row, "Pic_M_Btn02_Off", Vector2.zero, size - Vector2.one * inset * 2, radius - inset, Color.white);
            var image = Rect("Pattern", row, new Vector2(0, 1), new Vector2(Mathf.Min(136, size.x - 10), Mathf.Min(25, size.y - 4))).gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            image.texture = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Myroom/main_icon_plus_RGBA4_NEW");
            image.raycastTarget = false;
            return row;
        }

        internal static Button TextButton(Transform parent, Font font, string name, string value,
            Vector2 position, Vector2 size, Action action, int fontSize = 11)
        {
            var row = Option(parent, value, position, dimensions: size);
            var text = Label(row, font, "Label", value, Vector2.zero, size - new Vector2(10, 4), fontSize, Ink);
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 8; text.resizeTextMaxSize = fontSize;
            var button = Hit(row, size, action, name);
            button.targetGraphic = row.Find("Pic_M_Btn02_Off").GetComponent<Graphic>();
            var colors = button.colors;
            colors.highlightedColor = new Color(.94f, 1f, 1f);
            colors.pressedColor = new Color(.75f, .95f, .95f);
            colors.disabledColor = new Color(.7f, .7f, .7f, .65f);
            colors.fadeDuration = 0;
            button.colors = colors;
            return button;
        }

        internal static Text Label(Transform parent, Font font, string name, string value,
            Vector2 position, Vector2 size, int fontSize, Color color)
        {
            var text = Rect(name, parent, position, size).gameObject.AddComponent<Text>();
            text.text = value;
            LovePlusFonts.Bind(text, font);
            text.fontSize = fontSize; text.fontStyle = FontStyle.Bold; text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.white; outline.effectDistance = new Vector2(.65f, -.65f);
            return text;
        }

        internal sealed class ActionPoints
        {
            private readonly Text[] labels;
            private readonly Vector2 position;

            internal ActionPoints(Transform parent, Font font, Vector2 position, int fontSize = 14)
            {
                this.position = position;
                var names = new[] { "AP Label", "AP Projected", "AP Arrow", "AP Current", "AP Maximum" };
                var ink = new Color(0.25f, 0.26f, 0.27f);
                var blue = new Color32(63, 141, 208, 255);
                labels = new Text[names.Length];
                for (var i = 0; i < labels.Length; i++)
                    labels[i] = Label(parent, font, names[i], "", position, new Vector2(80, 20),
                        fontSize, i == 1 || i == 3 ? (Color)blue : ink);
            }

            internal void Show(int? projected, int? current, int? maximum)
            {
                var values = new[] { "行动点数  ", Number(projected), " ◀ ", Number(current), "/" + Number(maximum) };
                var width = 0f;
                for (var i = 0; i < labels.Length; i++)
                {
                    var label = labels[i];
                    label.text = values[i];
                    label.rectTransform.sizeDelta = new Vector2(Mathf.Ceil(label.preferredWidth) + 1, 20);
                    width += label.rectTransform.sizeDelta.x;
                }
                var x = position.x - width / 2;
                foreach (var label in labels)
                {
                    var labelWidth = label.rectTransform.sizeDelta.x;
                    label.rectTransform.anchoredPosition = new Vector2(x + labelWidth / 2, position.y);
                    x += labelWidth;
                }
            }

            private static string Number(int? value) => value?.ToString() ?? "—";
        }

        internal static void Rounded(Transform parent, string name, Vector2 position, Vector2 size, float radius, Color color)
        {
            var rect = Rect(name, parent, position, size);
            rect.gameObject.AddComponent<CanvasRenderer>();
            var image = rect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            image.Configure(radius); image.color = color; image.raycastTarget = false;
        }

        private static Button Hit(RectTransform parent, Vector2 size, Action action, string name = "Touch")
        {
            var rect = Rect(name, parent, Vector2.zero, size);
            var image = rect.gameObject.AddComponent<Image>(); image.color = new Color(1, 1, 1, .001f);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            button.onClick.AddListener(() => action?.Invoke());
            return button;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var result = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            result.SetParent(parent, false); result.anchoredPosition = position; result.sizeDelta = size;
            return result;
        }
    }
}
