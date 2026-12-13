using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Top-anchored numbered buttons for dialogue choices.</summary>
    public static class LovePlusDialogueChoiceButton
    {
        public static Button Create(Transform parent, Font font, string name, int index, string label,
            Vector2 position, Vector2 size, LovePlusChoiceStyle style = LovePlusChoiceStyle.Compact)
        {
            var button = LovePlusChoiceButton.Create(parent, font, name, label, position,
                number: index + 1, style: style, size: size, fontSize: LabelSize(size.y));
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
            rect.pivot = new Vector2(.5f, 1);
            rect.anchoredPosition = position;
            // Existing scenario labels may contain markup supplied by the dialogue pipeline.
            button.Label.supportRichText = true;
            return button;
        }

        internal static LovePlusChoiceStyle StyleForLabel(Font font, string label, Vector2 compactSize)
        {
            if (string.IsNullOrEmpty(label)) return LovePlusChoiceStyle.Compact;
            if (label.IndexOf('\n') >= 0 || label.IndexOf('\r') >= 0) return LovePlusChoiceStyle.Spacious;
            var insets = LovePlusChoiceButton.LabelHorizontalInsets(compactSize.y, LovePlusChoiceStyle.Compact, true);
            var textSize = LabelSize(compactSize.y);
            var settings = new TextGenerationSettings
            {
                font = LovePlusFonts.Current(LovePlusFontRole.Story) ?? font,
                fontSize = textSize,
                fontStyle = FontStyle.Normal,
                lineSpacing = 1f,
                scaleFactor = 1f,
                richText = true,
                horizontalOverflow = HorizontalWrapMode.Wrap,
                verticalOverflow = VerticalWrapMode.Overflow,
                generationExtents = new Vector2(compactSize.x - insets.x - insets.y, compactSize.y),
                color = Color.white
            };
            using var generator = new TextGenerator();
            return generator.Populate(label, settings) && generator.lineCount > 1
                ? LovePlusChoiceStyle.Spacious : LovePlusChoiceStyle.Compact;
        }

        private static int LabelSize(float height) => Mathf.RoundToInt(Mathf.Clamp(height * .38f, 10, 13)) - 2;
    }
}
