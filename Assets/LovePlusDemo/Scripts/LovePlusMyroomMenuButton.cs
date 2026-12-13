using System;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Shared patterned room menu surface and live text used by My Data and Web.</summary>
    internal static class LovePlusMyroomMenuButton
    {
        internal static Button Create(Transform parent, Font font, string name, string label,
            Vector2 position, Action onClick, int fontSize = 17, bool centerGlyphs = false)
        {
            var root = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)root.transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(218, 44);
            var image = root.AddComponent<LovePlusHighDefinitionUiImage>();
            image.sprite = LovePlusResources.Load<Sprite>("LovePlusDemo/UI/Todo/Quest_Btn01_base");
            image.color = Color.white;
            image.preserveAspect = false;

            var labelRoot = new GameObject("Label", typeof(RectTransform));
            var labelRect = (RectTransform)labelRoot.transform;
            labelRect.SetParent(rect, false);
            // The original white face is centered 3.5px above the shadow-inclusive image center.
            labelRect.anchoredPosition = new Vector2(0, centerGlyphs ? 3.5f : 2.5f);
            labelRect.sizeDelta = new Vector2(194, 42);
            var text = labelRoot.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.text = label;
            text.fontSize = fontSize;
            text.alignByGeometry = centerGlyphs;
            text.fontStyle = FontStyle.Normal;
            text.color = new Color(.25f, .26f, .27f, 1);
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;

            var button = root.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.ColorTint;
            button.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(.86f, 1, 1, 1),
                pressedColor = new Color(.70f, .96f, .97f, 1),
                selectedColor = Color.white,
                disabledColor = new Color(.7f, .7f, .7f, 1),
                colorMultiplier = 1,
                fadeDuration = .08f
            };
            button.onClick.AddListener(() => onClick?.Invoke());
            return button;
        }
    }
}
