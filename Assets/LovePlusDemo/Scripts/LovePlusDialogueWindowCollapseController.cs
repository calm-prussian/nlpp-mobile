using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Keeps the original TalkWindow show/hide state independent from the
    /// dialogue presenter's per-line content visibility.
    /// </summary>
    public sealed class LovePlusDialogueWindowCollapseController : MonoBehaviour
    {
        private GameObject expandedWindowRoot;
        private GameObject collapsedBarRoot;
        private GameObject speakerLayerRoot;
        private RectTransform statusBar;
        private Button collapseButton;
        private Button restoreButton;
        private bool contentVisible = true;
        private bool collapsed;

        internal GameObject ExpandedWindowRoot => expandedWindowRoot;
        internal GameObject CollapsedBarRoot => collapsedBarRoot;
        internal GameObject SpeakerLayerRoot => speakerLayerRoot;

        internal float ChoiceBottom
        {
            get
            {
                var window = collapsed ? collapsedBarRoot : expandedWindowRoot;
                var footerTop = statusBar != null && statusBar.gameObject.activeInHierarchy
                    ? statusBar.anchoredPosition.y + statusBar.rect.yMax : 0f;
                if (window == null || !window.activeInHierarchy) return footerTop;
                var rect = (RectTransform)window.transform;
                return Mathf.Max(footerTop, rect.anchoredPosition.y + rect.rect.yMax);
            }
        }

        public bool IsCollapsed => collapsed;

        public void Initialize(
            GameObject expandedRoot,
            GameObject collapsedRoot,
            GameObject speakerRoot,
            Button expandedButton,
            Button collapsedButton, RectTransform footer = null)
        {
            statusBar = footer;
            expandedWindowRoot = expandedRoot;
            collapsedBarRoot = collapsedRoot;
            speakerLayerRoot = speakerRoot;
            collapseButton = expandedButton;
            restoreButton = collapsedButton;

            collapseButton.onClick.AddListener(ToggleCollapsed);
            restoreButton.onClick.AddListener(ToggleCollapsed);
            Refresh();
        }

        public void SetContentVisible(bool visible)
        {
            contentVisible = visible;
            Refresh();
        }

        public void SetCollapsed(bool value)
        {
            collapsed = value;
            Refresh();
        }

        private void ToggleCollapsed()
        {
            SetCollapsed(!collapsed);
        }

        private void Refresh()
        {
            expandedWindowRoot?.SetActive(contentVisible && !collapsed);
            collapsedBarRoot?.SetActive(contentVisible && collapsed);
            speakerLayerRoot?.SetActive(contentVisible && !collapsed);
        }
    }
}
