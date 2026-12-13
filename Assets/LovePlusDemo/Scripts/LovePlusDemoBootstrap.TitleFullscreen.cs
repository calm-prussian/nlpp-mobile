using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusTitleBackgroundExtension titleBackgroundExtension;
        private const float TitleWhiteStripThicknessScale = 1.15f;

        private void InitializeTitleFullscreenExtension()
        {
            SetTitleWhiteStripThickness(titleRoot.transform);
            if (titlePresentationPack?.backgrounds == null || titleBackgroundViewportRoot == null) return;
            var root = CreateRectObject("Merged Title background extension", titleBackgroundViewportRoot);
            Stretch((RectTransform)root.transform);
            root.transform.SetAsFirstSibling();
            titleBackgroundExtension = root.AddComponent<LovePlusTitleBackgroundExtension>();
            titleBackgroundExtension.Initialize(titleBackgroundViewportRoot, titlePresentation,
                titlePresentationPack.state_a?.native_height ?? 320f);
            foreach (var asset in titlePresentationPack.backgrounds)
                if (titleBackgroundRoots.TryGetValue(asset.variant, out var original))
                    titleBackgroundExtension.RegisterTheme(asset, original);
            // Retire the old fixed five-row BG07 backing. Every selected theme
            // now supplies its own colour/texture sources and actual tile count.
            foreach (Transform child in titleBackgroundViewportRoot)
                if (child.name.StartsWith("Fullscreen Original Gray Grid ", System.StringComparison.Ordinal))
                    child.gameObject.SetActive(false);
            titleBackgroundExtension.RefreshNow();
        }

        private static void SetTitleWhiteStripThickness(Transform root)
        {
            // Both native components are rotated -90 degrees. Their authored
            // pane sizes change during BCLAN, so widen the component across
            // the strip only; leave its length and animated child unchanged.
            var upright = root.Find("Native Title horizontal-line");
            if (upright != null)
            {
                var scale = upright.localScale;
                scale.y = TitleWhiteStripThicknessScale;
                upright.localScale = scale;
            }
            var band = root.Find("Native Title vertical-line");
            if (band != null)
            {
                var scale = band.localScale;
                scale.x = TitleWhiteStripThicknessScale;
                band.localScale = scale;
            }
            // The visible Logo ink sits 3.625 units above its authored origin.
            // Centre that ink in the enlarged band without stretching the Logo
            // or changing the highlight marks' original movement.
            var logo = root.Find("Title Intro/Title Logo Layer/Native Title logo") as RectTransform;
            if (logo != null)
            {
                var position = logo.anchoredPosition;
                position.y = TitleBandYOffset - 3.625f;
                logo.anchoredPosition = position;
            }
        }
    }
}
