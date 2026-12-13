using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Keeps the SD, status card and menu between the header and icon grid.</summary>
    [ExecuteAlways]
    public sealed class LovePlusHomeMenuLayout : MonoBehaviour
    {
        internal const float IconGridFooterPadding = 3f;

        private RectTransform menu;
        private RectTransform sdArea;
        private RectTransform grid;
        private bool skipMode;

        public void Initialize(RectTransform value, RectTransform activityArea, RectTransform iconGrid)
        {
            menu = value;
            sdArea = activityArea;
            grid = iconGrid;
            OnRectTransformDimensionsChange();
        }

        public void SetSkipMode(bool value)
        {
            skipMode = value;
            OnRectTransformDimensionsChange();
        }

        private void OnRectTransformDimensionsChange()
        {
            if (menu == null) return;
            var height = ((RectTransform)transform).rect.height;
            // Main menus share the same compact spacing and size as Friend mode.
            // Only the bottom icon grid contracts on short portrait screens.
            var gridScale = Mathf.Lerp(.65f, 1, Mathf.InverseLerp(426, 500, height));
            grid.localScale = Vector3.one * gridScale;
            var gridTop = grid.anchoredPosition.y + grid.rect.height * gridScale - height * .5f;
            menu.localScale = Vector3.one;
            // Skip uses the same centered menu rows as the existing Friend
            // room. Keep RTM's SD/status space and bottom-relative layout.
            menu.anchoredPosition = new Vector2(0, skipMode
                ? LovePlusDemoBootstrap.MyroomMainBarTopY - LovePlusDemoBootstrap.LoverHomeMainBarTopY
                : gridTop + 100);
            var top = height * .5f - 44;
            var bottom = menu.anchoredPosition.y + 156;
            var lowestEdge = menu.anchoredPosition.y + LovePlusDemoBootstrap.LoverHomeMainBarTopY
                - 2 * LovePlusDemoBootstrap.MyroomMainBarSpacing - LovePlusIconMenuItem.ReferenceHeight * .5f;
            foreach (var animator in menu.GetComponentsInChildren<LovePlusMyroomButtonAnimator>(true))
                animator.ExitDistance = Mathf.Max(200, top - lowestEdge + 2);
            sdArea.anchorMin = sdArea.anchorMax = new Vector2(.5f, .5f);
            sdArea.pivot = new Vector2(.5f, .5f);
            sdArea.anchoredPosition = new Vector2(0, (top + bottom) * .5f);
            sdArea.sizeDelta = new Vector2(((RectTransform)transform).rect.width, Mathf.Max(1, top - bottom));
        }
    }
}
