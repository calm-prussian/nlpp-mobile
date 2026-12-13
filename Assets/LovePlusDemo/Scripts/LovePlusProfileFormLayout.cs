using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Fits the stationery to the safe area and gives taller phones taller input rows.</summary>
    public sealed class LovePlusProfileFormLayout : MonoBehaviour
    {
        private RectTransform paper;
        private RectTransform[] groups;
        private RectTransform[] rows;
        private Vector2 lastSize = new Vector2(-1, -1);

        public void Initialize(RectTransform page, RectTransform[] blocks, RectTransform[] items)
        {
            paper = page;
            groups = blocks;
            rows = items;
            Refresh();
        }

        private void OnEnable() => lastSize = new Vector2(-1, -1);
        private void LateUpdate() => Refresh();

        public void Refresh()
        {
            if (paper == null) return;
            var parent = (RectTransform)transform.parent;
            var size = parent.rect.size;
            if (size == lastSize || size.x <= 0 || size.y <= 0) return;
            lastSize = size;
            var rect = (RectTransform)transform;
            // Reserve the unscaled screen footer before fitting the paper, including on short displays.
            const float footerSpace = 36;
            var availableHeight = Mathf.Max(1, size.y - footerSpace);
            var scale = Mathf.Min(size.x / 240f, availableHeight / 344f);
            rect.localScale = new Vector3(scale, scale, 1);
            rect.anchoredPosition = new Vector2(0, footerSpace * .5f);
            rect.sizeDelta = new Vector2(240, availableHeight / scale);
            var pageHeight = rect.sizeDelta.y - 20;
            paper.sizeDelta = new Vector2(224, pageHeight);
            paper.anchoredPosition = new Vector2(0, -10);

            const float gap = 4;
            var rowHeight = Mathf.Min(43, (pageHeight - 72 - 36 - 5 * gap) / 8);
            var top = 72f;
            var row = 0;
            for (var block = 0; block < groups.Length; block++)
            {
                var count = block < 2 ? 2 : 1;
                var group = groups[block];
                group.anchoredPosition = new Vector2(0, -top);
                group.sizeDelta = new Vector2(194, rowHeight * count);
                for (var index = 0; index < count; index++)
                {
                    var item = rows[row++];
                    item.anchoredPosition = new Vector2(0, -rowHeight * (index + .5f));
                    item.sizeDelta = new Vector2(194, rowHeight);
                }
                top += rowHeight * count + gap;
            }
        }
    }
}
