using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    // The question uses the safe area. The answers use the full-screen dialogue canvas.
    public sealed class LovePlusQuizQuestionLayout : MonoBehaviour
    {
        private RectTransform frame, safeArea, answers, viewport;
        private Text label;
        private float footer, preferredBottom, firstRowInset;
        private Vector2 lastSafeSize, lastViewportSize;
        private float lastTop;

        internal void Initialize(RectTransform answerRows, float footerHeight, float preferredAnswerBottom, float firstRowOffset)
        {
            frame = (RectTransform)transform;
            safeArea = (RectTransform)frame.parent;
            answers = answerRows;
            viewport = (RectTransform)answers.parent;
            label = frame.GetComponentInChildren<Text>();
            footer = footerHeight;
            preferredBottom = preferredAnswerBottom;
            firstRowInset = firstRowOffset;
            Refresh();
        }

        private void OnEnable() => Canvas.preWillRenderCanvases += Refresh;

        private void OnDisable()
        {
            Canvas.preWillRenderCanvases -= Refresh;
            if (answers != null) answers.localScale = Vector3.one;
        }

        private void Refresh()
        {
            if (answers == null) return;
            var top = viewport.InverseTransformPoint(frame.TransformPoint(0, frame.rect.yMax, 0)).y - viewport.rect.yMin;
            if (safeArea.rect.size == lastSafeSize && viewport.rect.size == lastViewportSize && Mathf.Approximately(top, lastTop))
                return;
            lastSafeSize = safeArea.rect.size;
            lastViewportSize = viewport.rect.size;
            lastTop = top;

            const float gap = 10;
            var rowHeight = answers.rect.height;
            var textRect = label.rectTransform;
            var padding = textRect.offsetMin - textRect.offsetMax;
            var width = Mathf.Min(Mathf.Max(1, safeArea.rect.width - 24), 144,
                Mathf.Max(72, Mathf.Ceil(label.preferredWidth) + padding.x));
            frame.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            var height = Mathf.Max(30, Mathf.Ceil(label.preferredHeight) + padding.y);
            frame.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);

            var ceiling = top - height - gap;
            var scale = Mathf.Clamp01((ceiling - footer) / rowHeight);
            answers.localScale = new Vector3(scale, scale, 1);
            var bottom = Mathf.Clamp(preferredBottom - firstRowInset * scale, footer,
                Mathf.Max(footer, ceiling - rowHeight * scale));
            answers.anchoredPosition = new Vector2(0, bottom + firstRowInset * scale);
        }
    }
}
