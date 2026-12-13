using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Move L+ rows below the face, consuming only available vertical slack.</summary>
    public sealed class LovePlusLplusMenuLayout : VerticalLayoutGroup
    {
        public const float PreferredDownshift = 48;
        public override void SetLayoutVertical()
        {
            var height = Mathf.Max(0, rectChildren.Count - 1) * spacing;
            foreach (var child in rectChildren) height += LayoutUtility.GetPreferredHeight(child);
            padding.top = Mathf.FloorToInt(Mathf.Clamp(rectTransform.rect.height - height,
                0, PreferredDownshift * 2));
            // Recalculate the preferred size after changing padding, so both
            // short and tall screens use the same clamped layout this frame.
            base.CalculateLayoutInputVertical();
            base.SetLayoutVertical();
        }
    }
}
