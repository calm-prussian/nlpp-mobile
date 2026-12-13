using System;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Production gallery pages with a deferred Title navigation owner.</summary>
    public static class LovePlusGalleryTitleHostSmokeTest
    {
        public static void RunComponentsFromCommandLine()
        {
            LovePlusDataManagementArtPreprocessor.Check();
            LovePlusDataManagementUiSmokeTest.RunFromCommandLine();
            RunFromCommandLine();
            LovePlusEventGalleryUiSmokeTest.RunVisualFromCommandLine();
            LovePlusDreamGalleryUiSmokeTest.RunFromCommandLine();
            LovePlusCapsuleGalleryUiSmokeTest.RunVisualFromCommandLine();
            Debug.Log("LOVEPLUS_TITLE_CONTENT_COMPONENTS_OK data deletion, shared controls and all gallery page families");
        }

        public static void RunFromCommandLine()
        {
            var root = new GameObject("Gallery Title Host Test", typeof(RectTransform), typeof(Canvas));
            try
            {
                ((RectTransform)root.transform).sizeDelta = new Vector2(240, 534);
                var galleryRoot = new GameObject("Gallery Overlay", typeof(RectTransform));
                galleryRoot.transform.SetParent(root.transform, false);
                var rect = (RectTransform)galleryRoot.transform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var ui = galleryRoot.AddComponent<LovePlusEventGalleryUi>();
                var events = LovePlusEventGalleryCatalog.LoadResource();
                var dreams = LovePlusDreamGalleryCatalog.LoadResource();
                var special = LovePlusSpecialGalleryCatalog.LoadResource();
                var capsule = LovePlusCapsuleGalleryCatalog.LoadResource();
                var starts = 0; var exits = 0; var dreamStarts = 0;
                ui.Initialize(events, new LovePlusEventGalleryProgress(events),
                    LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"),
                    _ => starts++, () => { }, () => exits++, allContentAvailable: true);
                ui.InitializeDream(dreams, new LovePlusDreamGalleryProgress(dreams), _ => dreamStarts++);
                ui.InitializeSpecial(special, new LovePlusSpecialGalleryProgress(special), _ => { }, () => { });
                ui.InitializeCapsule(capsule, LovePlusCapsuleGalleryProgress.CreateNativeConstructed(capsule), _ => { }, _ => { });
                Action pending = null;
                var swapping = false;
                ui.TryTitlePageTransition = change =>
                {
                    if (swapping) return false;
                    Need(pending == null, "A second navigation overwrote the pending page.");
                    pending = change;
                    return true;
                };
                void Finish(LovePlusEventGalleryUi.Page expected)
                {
                    Need(pending != null, "Gallery navigation did not reach the Title owner.");
                    var change = pending; pending = null;
                    swapping = true;
                    try { change(); }
                    finally { swapping = false; }
                    Need(ui.CurrentPage == expected, "Unexpected destination " + ui.CurrentPage);
                    var page = rect.GetComponentsInChildren<RectTransform>().Single(node => node.name == "Gallery " + expected);
                    var thumbnailPage = expected == LovePlusEventGalleryUi.Page.DreamGrid || expected == LovePlusEventGalleryUi.Page.SpecialGrid;
                    Need(page.GetComponent<Image>().color.a == (thumbnailPage ? 1 : 0),
                        "Only the thumbnail browser should own a white page backdrop.");
                    if (thumbnailPage)
                        Need(page.GetComponentsInChildren<LovePlusUiNavigationArrow>().Length == 2,
                            "Thumbnail paging did not use the common navigation arrows.");
                    Need(!page.GetComponentsInChildren<Transform>().Any(node =>
                        node.name == "Horizontal White Band" || node.name == "Vertical White Band" ||
                        node.name == "Original Special Veil" || node.name.StartsWith("Pic_bg_00_")),
                        "Gallery created a second Title cross/background.");
                    var header = page.GetComponentInChildren<LovePlusTitleBar>();
                    Need(header != null && ((RectTransform)header.transform).anchorMin.y == 1,
                        "Gallery page lacks the common pinned Title bar.");
                    Need(!ui.CategoryTransitionActive && !ui.EntryListTransitionActive,
                        "Gallery ran a second native page control beside the Title transition.");
                    Need(page.GetComponentsInChildren<LovePlusTexturedButton>(true).Any(button => button.Label.text == "返回"),
                        "Gallery Back did not use the common action control.");
                    if (expected == LovePlusEventGalleryUi.Page.Home || expected == LovePlusEventGalleryUi.Page.Events ||
                        expected == LovePlusEventGalleryUi.Page.Illustrations)
                        Need(page.GetComponentsInChildren<LovePlusOptionMenuItem>().Length >= 2,
                            "Category menu did not use shared option items.");
                    if (expected == LovePlusEventGalleryUi.Page.Girls || expected == LovePlusEventGalleryUi.Page.CapsuleGirls ||
                        expected == LovePlusEventGalleryUi.Page.DreamGirls)
                    {
                        Need(page.GetComponentsInChildren<LovePlusIconMenuItem>().Length == 3 &&
                            page.GetComponentsInChildren<MonoBehaviour>().Count(component => component.GetType().Name == "LovePlusTelephoneMenuFrame") == 3,
                            "Girl choices did not use the common Telephone variant.");
                        var icons = page.GetComponentsInChildren<RawImage>().Where(image => image.name == "Icon").ToArray();
                        Need(icons.Length == 3 && icons.Select(image => image.texture).SequenceEqual(new[] { "m", "r", "n" }
                            .Select(girl => LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Gallery/Gallery_icon_" + girl))),
                            "Girl choices did not restore the original blue Gallery icons.");
                    }
                    if (expected == LovePlusEventGalleryUi.Page.Entries || expected == LovePlusEventGalleryUi.Page.CapsuleEntries)
                    {
                        Need(page.GetComponentInChildren<LovePlusWindowFrame>() != null, "List lacks its shared TelephonePlus frame.");
                        Need(!page.GetComponentsInChildren<Transform>().Any(node => node.name == "Gal_iconPlt"), "List retained native row bitmaps.");
                        Need(page.GetComponentsInChildren<LovePlusOptionMenuItem>().All(item =>
                            item.GetComponentInChildren<LovePlusOptionMenuFrame>() != null), "List rows are not plain option controls.");
                    }
                    Need(ui.TitleMotionTargets.Length > 0 && ui.TitleMotionTargets.All(target =>
                        target.gameObject.activeInHierarchy && target.GetComponent<LovePlusTitleBar>() == null &&
                        target.name != "Gallery Back" && target.name != "Gallery OK"),
                        "Motion targets include hidden chrome or omit the visible page content.");
                }

                ui.ShowHome(); Finish(LovePlusEventGalleryUi.Page.Home);
                ui.ShowEvents();
                Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.Home, "Page changed before the strip-close boundary.");
                Finish(LovePlusEventGalleryUi.Page.Events);
                ui.SelectKind(LovePlusEventGalleryKind.Memory); Finish(LovePlusEventGalleryUi.Page.Girls);
                ui.SelectGirl(0); Finish(LovePlusEventGalleryUi.Page.Entries);
                ui.SelectEntry(0); ui.ConfirmSelection();
                Need(starts == 0 && pending != null, "Memory launched before Title finished retiring its list.");
                Finish(LovePlusEventGalleryUi.Page.Entries);
                Need(starts == 1, "Memory confirmation did not invoke its original player once.");
                ui.Back(); Finish(LovePlusEventGalleryUi.Page.Girls);
                ui.Back(); Finish(LovePlusEventGalleryUi.Page.Events);
                ui.Back(); Finish(LovePlusEventGalleryUi.Page.Home);
                ui.ShowIllustrations(); Finish(LovePlusEventGalleryUi.Page.Illustrations);
                ui.ShowDreamGirls(); Finish(LovePlusEventGalleryUi.Page.DreamGirls);
                ui.SelectDreamGirl(0); Finish(LovePlusEventGalleryUi.Page.DreamGrid);
                ui.ChangeDreamPage(1);
                Need(pending == null && ui.DreamPageIndex == 1, "Dream paging incorrectly requested a Title/page scale transition.");
                ui.ChangeDreamPage(-1);
                ui.SelectDreamCell(0); ui.ConfirmDreamSelection();
                Need(dreamStarts == 1 && pending == null, "Dream confirmation must launch directly without Title scaling.");
                ui.ResumeDreamGrid();
                Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.DreamGrid && pending == null,
                    "Returning from Dream playback must restore the grid directly.");
                ui.Back(); Finish(LovePlusEventGalleryUi.Page.DreamGirls);
                ui.Back(); Finish(LovePlusEventGalleryUi.Page.Illustrations);
                ui.ShowSpecial(); Finish(LovePlusEventGalleryUi.Page.Special);
                ui.SelectSpecialGirl(0); Finish(LovePlusEventGalleryUi.Page.SpecialGrid);
                ui.ChangeSpecialPage(1);
                Need(pending == null && ui.SpecialPageIndex == 1, "Special paging incorrectly requested a Title/page scale transition.");
                ui.ChangeSpecialPage(-1);
                ui.SelectSpecialCell(0);
                Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.SpecialPreview && pending == null,
                    "Opening a Special image must bypass the Title/page scale transition.");
                ui.Back();
                Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.SpecialGrid && pending == null,
                    "Closing a Special image must restore its grid directly.");
                ui.Back(); Finish(LovePlusEventGalleryUi.Page.Special);
                ui.Back(); Finish(LovePlusEventGalleryUi.Page.Illustrations);
                ui.Back(); Finish(LovePlusEventGalleryUi.Page.Home);
                ui.ShowCapsuleGirls(); Finish(LovePlusEventGalleryUi.Page.CapsuleGirls);
                ui.SelectCapsuleGirl(0); Finish(LovePlusEventGalleryUi.Page.CapsuleEntries);
                ui.Back(); Finish(LovePlusEventGalleryUi.Page.CapsuleGirls);
                ui.Back(); Finish(LovePlusEventGalleryUi.Page.Events);
                ui.Back(); Finish(LovePlusEventGalleryUi.Page.Home);
                ui.Back();
                Need(exits == 1 && pending == null, "Home Back must delegate its final transition to the Title host.");
                Debug.Log("LOVEPLUS_GALLERY_TITLE_HOST_OK deferred navigation, transparent pages, common headings, nested Back and original player callbacks");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void Need(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
