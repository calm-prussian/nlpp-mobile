using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    [DisallowMultipleComponent]
    public sealed class LovePlusDialogueTextScroller : MonoBehaviour
    {
        private const string ClosingPunctuation = "、。，．！？：；…‥）］｝】〕〉》」』〗〙〛’”％";
        private static readonly char[] ClosingPunctuationCharacters = ClosingPunctuation.ToCharArray();
        [SerializeField] private RectTransform viewport;
        [SerializeField] private Text lineText;
        [SerializeField] private float topPadding;
        private RectMask2D clip;
        private Font lastFont;
        private string lastText = string.Empty;
        private string sourceText = string.Empty;
        private readonly TextGenerator wrapGenerator = new TextGenerator();
        private float lastViewportHeight = -1f;
        private float lastViewportWidth = -1f;
        private float lastPixelsPerUnit = -1f;
        private float lastLineSpacing = -1f;
        private int lastFontSize = -1;
        private float threeLineHeight;

        public float ScrollOffset => lineText != null
            ? Mathf.Max(0f, lineText.rectTransform.anchoredPosition.y + topPadding)
            : 0f;

        public float TopPadding => topPadding;

        public void Initialize(Text text, float paddingTop = 0f)
        {
            viewport = transform as RectTransform;
            clip = GetComponent<RectMask2D>();
            lineText = text;
            sourceText = text == null ? string.Empty : text.text;
            topPadding = Mathf.Max(0f, paddingTop);
            if (viewport == null || lineText == null)
            {
                return;
            }

            var textRect = lineText.rectTransform;
            textRect.anchorMin = new Vector2(0f, 1f);
            textRect.anchorMax = new Vector2(1f, 1f);
            textRect.pivot = new Vector2(0.5f, 1f);
            textRect.anchoredPosition = Vector2.zero;
            textRect.sizeDelta = new Vector2(
                0f,
                Mathf.Max(0f, viewport.rect.height - topPadding));
            lineText.horizontalOverflow = HorizontalWrapMode.Wrap;
            lineText.verticalOverflow = VerticalWrapMode.Overflow;
            Refresh();
        }

        public void SetText(string value)
        {
            if (lineText != null)
            {
                sourceText = value ?? string.Empty;
                lineText.text = WrapClosingPunctuation(sourceText);
                Refresh();
            }
        }

        private string WrapClosingPunctuation(string text)
        {
            var width = viewport?.rect.width ?? 0f;
            if (width <= 0f || text.IndexOfAny(ClosingPunctuationCharacters) < 0 ||
                (lineText.supportRichText && text.IndexOf('<') >= 0))
                return text;

            var settings = lineText.GetGenerationSettings(new Vector2(width, 0f));
            settings.verticalOverflow = VerticalWrapMode.Overflow;
            for (var row = 1; ; row++)
            {
                wrapGenerator.Populate(text, settings);
                var lines = wrapGenerator.lines;
                while (row < lines.Count)
                {
                    var start = lines[row].startCharIdx;
                    if (start > 0 && start < text.Length && ClosingPunctuation.IndexOf(text[start]) >= 0 &&
                        text[start - 1] != '\n' && text[start - 1] != '\r')
                        break;
                    row++;
                }
                if (row >= lines.Count) return text;

                var boundary = lines[row].startCharIdx;
                var previousRow = lines[row - 1].startCharIdx;
                var graphemes = StringInfo.ParseCombiningCharacters(text.Substring(previousRow, boundary - previousRow));
                var lastWordGlyph = graphemes.Length - 1;
                while (lastWordGlyph > 0 && ClosingPunctuation.IndexOf(text[previousRow + graphemes[lastWordGlyph]]) >= 0)
                    lastWordGlyph--;
                // Leave at least one glyph on the preceding row, even in a
                // viewport too narrow to fit a glyph and a closing mark.
                if (lastWordGlyph > 0)
                    text = text.Insert(previousRow + graphemes[lastWordGlyph], "\n");
            }
        }

        public void Refresh()
        {
            if (viewport == null || lineText == null)
            {
                return;
            }

            var viewportHeight = viewport.rect.height;
            // A fixed 48-unit area admits four rows of the default 11-unit
            // Chill font. Measure the selected font instead of assuming that
            // every font uses the old Noto line advance.
            if (FontMetricsChanged())
            {
                if (lineText.text == lastText) lineText.text = WrapClosingPunctuation(sourceText);
                var settings = lineText.GetGenerationSettings(new Vector2(viewport.rect.width, 0));
                threeLineHeight = lineText.cachedTextGeneratorForLayout.GetPreferredHeight("国\n国\n国", settings)
                    / lineText.pixelsPerUnit;
            }
            var availableHeight = Mathf.Min(Mathf.Max(0f, viewportHeight - topPadding), threeLineHeight);
            if (clip != null)
            {
                // The inset is outside the scrolling surface. Without this
                // clip, the retired first row remains visible in the padding.
                var padding = clip.padding;
                padding.y = Mathf.Max(0f, viewportHeight - topPadding - availableHeight);
                padding.w = topPadding;
                clip.padding = padding;
            }
            var contentHeight = Mathf.Max(availableHeight, lineText.preferredHeight);
            var textRect = lineText.rectTransform;
            textRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, contentHeight);
            textRect.anchoredPosition = new Vector2(
                textRect.anchoredPosition.x,
                -topPadding + Mathf.Max(0f, contentHeight - availableHeight));
            lastFont = lineText.font;
            lastText = lineText.text;
            lastViewportHeight = viewportHeight;
            lastViewportWidth = viewport.rect.width;
            lastFontSize = lineText.fontSize;
            lastLineSpacing = lineText.lineSpacing;
            lastPixelsPerUnit = lineText.pixelsPerUnit;
        }

        private bool FontMetricsChanged() => lastFont != lineText.font || lastFontSize != lineText.fontSize ||
            !Mathf.Approximately(lastLineSpacing, lineText.lineSpacing) ||
            !Mathf.Approximately(lastPixelsPerUnit, lineText.pixelsPerUnit) ||
            !Mathf.Approximately(lastViewportWidth, viewport.rect.width);

        private void LateUpdate()
        {
            if (viewport == null || lineText == null)
            {
                return;
            }

            if (lastText != lineText.text)
            {
                sourceText = lineText.text;
                lineText.text = WrapClosingPunctuation(sourceText);
            }
            if (FontMetricsChanged() || lastText != lineText.text ||
                !Mathf.Approximately(lastViewportHeight, viewport.rect.height))
            {
                Refresh();
            }
        }
    }
}
