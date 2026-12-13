using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusSpecialGalleryUiSmokeTest
    {
        [MenuItem("LovePlus/Verify Special Gallery HD CG and Fullscreen")]
        public static void RunHighDefinitionFromCommandLine()
        {
            var root = new GameObject("HD Gallery Test Canvas", typeof(RectTransform), typeof(Canvas));
            var cameraHost = new GameObject("HD Gallery Test Camera");
            var settingsHost = new GameObject("HD Gallery Settings Host");
            settingsHost.SetActive(false);
            var previousTarget = RenderTexture.active;
            var previousHdUi = LovePlusHighDefinitionUi.Enabled;
            RenderTexture target = null;
            Texture2D capture = null;
            var output = Path.GetFullPath("Builds/Validation/special-gallery-hd");
            Directory.CreateDirectory(output);
            try
            {
                var camera = cameraHost.AddComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.magenta;
                camera.cullingMask = 1 << 30;
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                var events = LovePlusEventGalleryCatalog.LoadResource();
                var special = LovePlusSpecialGalleryCatalog.LoadResource();
                var progress = new LovePlusSpecialGalleryProgress(special);
                var ui = root.AddComponent<LovePlusEventGalleryUi>();
                ui.Initialize(events, new LovePlusEventGalleryProgress(events),
                    LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"),
                    _ => { }, () => { }, () => { }, allContentAvailable: true);
                ui.InitializeSpecial(special, progress, _ => { }, () => { });
                // Use production shared controls without deferring this isolated render fixture.
                ui.TryTitlePageTransition = _ => false;
                var bootstrap = settingsHost.AddComponent<LovePlusDemoBootstrap>();
                var settings = new LovePlusGameSettingsState();
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(LovePlusDemoBootstrap).GetField("gameSettings", fields).SetValue(bootstrap, settings);
                typeof(LovePlusDemoBootstrap).GetField("eventGalleryUi", fields).SetValue(bootstrap, ui);

                foreach (var height in new[] { 1280, 1600 })
                {
                    camera.targetTexture = null;
                    if (target != null) UnityEngine.Object.DestroyImmediate(target);
                    if (capture != null) UnityEngine.Object.DestroyImmediate(capture);
                    target = new RenderTexture(720, height, 24);
                    capture = new Texture2D(720, height, TextureFormat.RGB24, false);
                    camera.targetTexture = target;
                    camera.orthographicSize = height / 6f;
                    ((RectTransform)root.transform).sizeDelta = new Vector2(240, height / 3f);
                    ApplySettings(false);
                    Open("t000_004a");
                    VerifyOriginal();
                    Capture("original");
                    var selected = ui.ViewedCg;
                    ApplySettings(true);
                    Require(ui.ViewedCg == selected && ui.UseHighDefinitionCg, "settings switch preserves the selected CG");
                    VerifyHd();
                    Capture("portrait");
                    var viewer = root.GetComponentInChildren<LovePlusGalleryImageViewport>();
                    viewer.ApplyGesture(Vector2.zero, Vector2.zero, 2);
                    Require(viewer.Zoom == 2, "HD fullscreen still supports zoom");
                    ApplySettings(false);
                    VerifyOriginal();
                    Require(root.GetComponentInChildren<LovePlusGalleryImageViewport>() == viewer && viewer.Zoom == 2,
                        "quality switch preserves the existing viewer and zoom");
                    ui.Hide();
                    ApplySettings(true);
                    Require(!ui.IsVisible, "changing settings does not reopen a hidden gallery");
                    Open("nlpp_pub_r0007");
                    VerifyHd();
                    Capture("qwen-portrait");
                    Open("nlpp_pub_mrn0001");
                    VerifyHd();
                    Capture("landscape");

                    // Force a missing HD name while retaining a valid original path.
                    var entry = ui.ViewedCg;
                    var name = entry.textureName;
                    try
                    {
                        entry.textureName = "__missing_gallery_hd_fixture__";
                        ApplySettings(false);
                        ApplySettings(true);
                        Require(!ui.IsUsingHighDefinitionCg, "missing HD falls back to original");
                        Require(Image().texture == LovePlus.Content.LovePlusResources.Load<Texture2D>(entry.FullResourcePath), "fallback uses the selected original");
                        Require(Image().uvRect == new Rect(0, .25f, 1, .75f), "landscape fallback retains the original crop");
                        Capture("missing-hd-fallback");
                    }
                    finally { entry.textureName = name; }

                    ui.StartSlideshow(-1);
                    VerifyHd();
                    ui.AdvanceSlideshow(16);
                    Require(ui.SlideshowTransitionProgress == 0, "HD slideshow starts a crossfade");
                    Require(root.GetComponentsInChildren<LovePlusGalleryImageViewport>().Length == 2, "HD transition retains both layers");
                    ui.AdvanceSlideshow(.35f);
                    Capture("transition-midpoint");
                    ui.ToggleSlideshowOptions();
                    var activeLayers = root.GetComponentsInChildren<LovePlusGalleryImageViewport>();
                    var slide = ui.SlideIndex;
                    var progressBeforeSwitch = ui.SlideshowTransitionProgress;
                    ApplySettings(false);
                    ApplySettings(true);
                    Require(ui.SlideshowOptionsVisible && ui.SlideIndex == slide &&
                        ui.SlideshowTransitionProgress == progressBeforeSwitch &&
                        root.GetComponentsInChildren<LovePlusGalleryImageViewport>().SequenceEqual(activeLayers),
                        "quality switch preserves paused crossfade, layers, options and slide selection");
                    ui.AdvanceSlideshow(100);
                    Require(Mathf.Abs(ui.SlideshowTransitionProgress - .5f) < .001f, "HD options pause the transition");
                    ui.ToggleSlideshowOptions();
                    ui.AdvanceSlideshow(.35f);
                    Require(root.GetComponentsInChildren<LovePlusGalleryImageViewport>().Length == 1, "HD transition releases the outgoing layer");
                    // Exercise a portrait-to-landscape fade, where the incoming
                    // black margins must also cover the outgoing portrait.
                    var landscape = special.AllEntries.First(value => value.TextureName == "nlpp_pub_mrn0001");
                    typeof(LovePlusEventGalleryUi).GetField("viewedCg", fields).SetValue(ui, landscape);
                    typeof(LovePlusEventGalleryUi).GetMethod("ShowCg", fields).Invoke(ui, new object[] { true });
                    var incomingLayer = (GameObject)typeof(LovePlusEventGalleryUi).GetField("activeCgLayer", fields).GetValue(ui);
                    var mattes = incomingLayer.GetComponentsInChildren<UnityEngine.UI.Image>()
                        .Where(image => image.name == "CG Letterbox").ToArray();
                    Require(mattes.Length == 2 && mattes.All(image => image.color == Color.black), "HD landscape black margins participate in the fade");
                    ui.AdvanceSlideshow(.35f);
                    Capture("landscape-transition-midpoint");
                    ui.AdvanceSlideshow(.35f);
                    VerifyHd();
                    ApplySettings(false);
                    VerifyOriginal();
                    ApplySettings(true);
                    VerifyHd();
                    Capture("slideshow");
                    var back = root.GetComponentsInChildren<Transform>().Single(node => node.name == "Gallery Back").GetComponentInChildren<Button>();
                    back.onClick.Invoke();
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Special, "fullscreen Back returns to the special gallery");
                    Require(!ui.IsUsingHighDefinitionCg && root.GetComponentInChildren<LovePlusGalleryImageViewport>() == null,
                        "leaving fullscreen releases the CG layers");
                }
                Require(progress.CaptureSnapshot().unlocked.Length == 0, "HD debug preview does not unlock entries");
                Debug.Log("LOVEPLUS_SPECIAL_GALLERY_HD_OK: full-width framing, common header/actions, full UV, fallback, zoom, slideshow; " + output);

                void ApplySettings(bool enabled)
                {
                    settings.UseHighDefinitionCg = enabled;
                    typeof(LovePlusDemoBootstrap).GetMethod("ApplyGameSettings", fields).Invoke(bootstrap, null);
                    Require(ui.UseHighDefinitionCg == enabled, "game settings reach the special gallery");
                }

                void Open(string name)
                {
                    var entry = special.AllEntries.First(value => value.TextureName == name);
                    ui.SelectSpecialGirl(entry.Girl);
                    ui.ChangeSpecialPage(entry.Page);
                    ui.SelectSpecialCell(entry.Slot);
                    Require(ui.ViewedCg == entry, "requested CG opened: " + name);
                }

                RawImage Image() => root.GetComponentsInChildren<RawImage>().Single(image => image.name == "CG Image");

                void VerifyOriginal()
                {
                    Require(!ui.IsUsingHighDefinitionCg, "HD off uses original");
                    Require(Image().texture == LovePlus.Content.LovePlusResources.Load<Texture2D>(ui.ViewedCg.FullResourcePath), "original resource selected");
                    Require(root.GetComponentsInChildren<Transform>().Any(node => node.name == "Gallery Header"), "original menu header retained");
                    var viewport = (RectTransform)root.GetComponentsInChildren<Transform>().Single(node => node.name == "CG Viewport");
                    Require(viewport.rect.height < ((RectTransform)root.transform).rect.height, "original viewport retains its insets");
                }

                void VerifyHd()
                {
                    Require(ui.IsUsingHighDefinitionCg, "HD on uses a redraw");
                    var image = Image();
                    Require(image.texture == LovePlus.Content.LovePlusResources.Load<Texture2D>("LovePlusDemo/HighDefinition/EventSprites/" + ui.ViewedCg.TextureName), "matching HD resource selected");
                    Require(image.uvRect == new Rect(0, 0, 1, 1), "HD texture uses all pixels without the original padding crop");
                    var viewport = (RectTransform)root.GetComponentsInChildren<Transform>().Single(node => node.name == "CG Viewport");
                    Require(viewport.rect.size == ((RectTransform)root.transform).rect.size && viewport.anchoredPosition == Vector2.zero, "HD viewport spans the full screen");
                    var header = root.GetComponentInChildren<LovePlusTitleBar>();
                    Require(header != null && header.transform.GetSiblingIndex() > viewport.GetSiblingIndex(),
                        "HD retains the common title bar above the image viewport");
                    Require(root.GetComponentsInChildren<LovePlusTexturedButton>().Any(button => button.Label.text == "返回"),
                        "HD retains the common Back button");
                    Require(root.GetComponentsInChildren<UnityEngine.UI.Image>().Where(image => image.name == "CG Letterbox").All(image => image.color == Color.black), "HD has no white mattes");
                    var dimensions = image.rectTransform.rect.size;
                    Require(Mathf.Abs(dimensions.x / dimensions.y - (float)image.texture.width / image.texture.height) < .001f, "HD keeps its aspect ratio");
                    var viewer = image.GetComponentInParent<LovePlusGalleryImageViewport>();
                    if (viewer.Zoom == 1)
                    {
                        Require(Mathf.Abs(dimensions.x - viewport.rect.width) < .01f,
                            "CG opens at screen width, including both portrait edges");
                        viewer.ApplyGesture(Vector2.zero, new Vector2(1000, 0), 1);
                        Require(Mathf.Abs(viewer.PanOffset.x) < .001f,
                            "Default width fit must not allow horizontal panning into cropped content");
                        viewer.ResetView();
                    }
                }

                void Capture(string name)
                {
                    foreach (var node in root.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases();
                    camera.Render();
                    RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    capture.Apply();
                    File.WriteAllBytes(Path.Combine(output, name + "-720x" + target.height + ".png"), capture.EncodeToPNG());
                }
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previousHdUi);
                RenderTexture.active = previousTarget;
                UnityEngine.Object.DestroyImmediate(settingsHost);
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(cameraHost);
                if (target != null) UnityEngine.Object.DestroyImmediate(target);
                if (capture != null) UnityEngine.Object.DestroyImmediate(capture);
            }
        }

        public static void BuildAndroidFromCommandLine()
        {
            LovePlusDreamGalleryUiSmokeTest.RunFromCommandLine();
            RunFromCommandLine();
            LovePlusDemoBuilder.BuildAndroidDevelopmentExistingAssetsFromCommandLine();
        }

        [MenuItem("LovePlus/Verify Special Gallery UI and Renders")]
        public static void RunFromCommandLine()
        {
            LovePlus.Scenario.Editor.EventSpriteSmokeTest.RunFromCommandLine();
            LovePlusEventGalleryUiSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.SpecialGalleryProgressSmokeTest.RunFromCommandLine();
            LovePlusSpecialGalleryObservationSmokeTest.RunFromCommandLine();
            var root = new GameObject("Gallery Test Canvas", typeof(RectTransform), typeof(Canvas));
            var cameraHost = new GameObject("Gallery Test Camera");
            var previousTarget = RenderTexture.active;
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            RenderTexture target = null;
            Texture2D capture = null;
            var output = Path.GetFullPath("Builds/Validation/special-gallery");
            Directory.CreateDirectory(output);
            try
            {
                LovePlusHighDefinitionUi.SetEnabled(false);
                var camera = cameraHost.AddComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.magenta;
                camera.cullingMask = 1 << 30;
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                var catalog = LovePlusSpecialGalleryCatalog.LoadResource();
                var state = new LovePlusSpecialGalleryProgress(catalog);
                var ui = root.AddComponent<LovePlusEventGalleryUi>();
                var events = LovePlusEventGalleryCatalog.LoadResource();
                uint? played = null;
                ui.Initialize(events, new LovePlusEventGalleryProgress(events), LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"),
                    _ => { }, () => { }, () => { }, allContentAvailable: true);
                ui.InitializeSpecial(catalog, state, id => played = id, () => { });
                foreach (var height in new[] { 960, 1600 })
                {
                    camera.targetTexture = null;
                    if (target != null) UnityEngine.Object.DestroyImmediate(target);
                    if (capture != null) UnityEngine.Object.DestroyImmediate(capture);
                    target = new RenderTexture(720, height, 24);
                    capture = new Texture2D(720, height, TextureFormat.RGB24, false);
                    camera.targetTexture = target;
                    camera.orthographicSize = height / 6f;
                    ((RectTransform)root.transform).sizeDelta = new Vector2(240, height / 3f);
                    ui.ShowSpecial();
                    Require(root.GetComponentsInChildren<Text>().Count(label => label.text == "幻灯片") == 4, "all four slideshow labels corrected");
                    Require(root.GetComponentsInChildren<LovePlusGalleryActionIcon>().Length == 7, "all preview/slideshow icons use crisp geometry");
                    Render("menu");
                    for (var girl = 0; girl < 3; girl++)
                    {
                        ui.SelectSpecialGirl(girl);
                        Require(ui.SpecialPageCount == 22, "native classification has 22 pages");
                        for (var page = 0; page < 22; page++)
                        {
                            var entries = catalog.Entries(girl).Where(entry => entry.Page == page).ToArray();
                            Require(root.GetComponentsInChildren<Transform>().Count(node => node.name.StartsWith("Special Cell ")) == entries.Length, "native sparse page cells preserved");
                            foreach (var entry in entries)
                            {
                                var crop = LovePlus.Content.LovePlusResources.Load<Texture2D>(entry.ResourcePath.Replace("/Gallery/", "/Gallery/Thumbnails/"));
                                var cell = root.GetComponentsInChildren<Transform>().Single(node => node.name == "Special Cell " + entry.Slot);
                                var thumbnail = cell.GetComponentsInChildren<RawImage>().Single(image => image.name == "Dream Thumbnail");
                                Require(crop != null && crop.width == 256 && thumbnail.texture == crop, "every CG grid cell uses its full-resolution crop");
                                ui.SelectSpecialCell(entry.Slot);
                                Require(ui.ViewedCg == entry && ui.CurrentPage == LovePlusEventGalleryUi.Page.SpecialPreview, "CG preview opens original entry");
                                var viewer = root.GetComponentInChildren<LovePlusGalleryImageViewport>();
                                Require(viewer != null && viewer.Zoom == 1, "new CG resets fit");
                                viewer.ApplyGesture(Vector2.zero, Vector2.zero, 2);
                                Require(Mathf.Abs(viewer.Zoom - 2) < .001f, "pinch zoom doubles scale");
                                viewer.ApplyGesture(Vector2.zero, new Vector2(10000, 10000), 10);
                                Require(viewer.Zoom == 4 && viewer.PanOffset.magnitude < 2000, "zoom and pan bounded");
                                viewer.ApplyGesture(Vector2.zero, Vector2.zero, .01f);
                                Require(viewer.Zoom == 1 && viewer.PanOffset == Vector2.zero, "zoom out recenters fit");
                                if (page == 0 && entry == entries.First()) Render("preview-girl" + girl);
                                ui.Back();
                                Require(ui.SpecialPageIndex == page, "preview Back preserves page");
                            }
                            if (page == 0 || page == 21) Render("grid-girl" + girl + "-page" + page);
                            ui.ChangeSpecialPage(1);
                        }
                        Require(ui.SpecialPageIndex == 0, "forward wrap");
                        ui.ChangeSpecialPage(-1);
                        Require(ui.SpecialPageIndex == 21, "backward wrap");
                        ui.Back();
                    }
                    ui.StartSlideshow(-1);
                    Require(played.HasValue && ui.ViewedCg != null, "all heroines slideshow starts music and CG");
                    Render("slideshow");
                    ui.ToggleSlideshowOptions();
                    var first = ui.ViewedCg;
                    ui.AdvanceSlideshow(100);
                    Require(ui.ViewedCg == first, "options pause automatic advance");
                    var oldMusic = played;
                    ui.ChangeSlideshowMusic(1);
                    Require(played != oldMusic, "music selection reaches playback sink");
                    ui.ChangeSlideshowSpeed(1);
                    var optionRoot = root.GetComponentsInChildren<Transform>().Single(node => node.name == "Slideshow Options");
                    Require(optionRoot.GetComponentsInChildren<Transform>().Count(node => node.name == "Value Border") == 2, "both selectors have grey borders");
                    Require(optionRoot.GetComponentsInChildren<LovePlusGalleryArrowGraphic>().Length == 4, "selectors share the crisp navigation arrows");
                    Render("options");
                    var longestTitle = Enumerable.Range(0, catalog.BgmTracks.Count).OrderByDescending(index => catalog.BgmTracks[index].Title.Length).First();
                    var currentTrack = Enumerable.Range(0, catalog.BgmTracks.Count).First(index => catalog.BgmTracks[index].SoundId == played);
                    ui.ChangeSlideshowMusic(longestTitle - currentTrack);
                    Render("options-long-title");
                    var close = root.GetComponentsInChildren<Transform>().Single(node => node.name == "Slideshow Close").GetComponentInChildren<Button>();
                    close.onClick.Invoke();
                    Require(!ui.SlideshowOptionsVisible, "Close dismisses options and keeps slideshow active");
                    ui.AdvanceSlideshow(16);
                    Require(ui.ViewedCg != first, "slideshow automatically advances");
                    Require(ui.SlideshowTransitionProgress == 0 && root.GetComponentsInChildren<LovePlusGalleryImageViewport>().Length == 2,
                        "cut begins with the outgoing image fully visible and the incoming image transparent");
                    Require(optionRoot == root.GetComponentsInChildren<Transform>(true).Single(node => node.name == "Slideshow Options"),
                        "transition does not rebuild controls or restart music");
                    ui.AdvanceSlideshow(.35f);
                    Require(Mathf.Abs(ui.SlideshowTransitionProgress - .5f) < .001f, "halfway crossfade blends both CGs");
                    Render("transition-midpoint");
                    ui.ToggleSlideshowOptions();
                    ui.AdvanceSlideshow(100);
                    Require(Mathf.Abs(ui.SlideshowTransitionProgress - .5f) < .001f, "options pause the crossfade too");
                    ui.ChangeSlideshowSpeed(1);
                    ui.ToggleSlideshowOptions();
                    ui.AdvanceSlideshow(.35f);
                    Require(ui.SlideshowTransitionProgress == 1 && root.GetComponentsInChildren<LovePlusGalleryImageViewport>().Length == 1,
                        "completed fade removes the outgoing image");
                    Render("transition-complete");
                    ui.AdvanceSlideshow(16);
                    ui.Back();
                    Require(played == null && ui.CurrentPage == LovePlusEventGalleryUi.Page.Special, "Back stops music");
                    Require(root.GetComponentsInChildren<LovePlusGalleryImageViewport>().Length == 0 && ui.SlideshowTransitionProgress == 1,
                        "Back during a transition discards both image layers");
                    Require(state.CaptureSnapshot().unlocked.Length == 0, "debug browse never grants permanent unlocks");
                    ui.Initialize(events, new LovePlusEventGalleryProgress(events), LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"), _ => { }, () => { }, () => { }, false);
                    ui.SelectSpecialGirl(0);
                    ui.SelectSpecialCell(0);
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.SpecialGrid, "locked thumbnail cannot open");
                    Render("locked");
                    var unlocked = catalog.Entries(0).First();
                    state.ObserveEntryIndex(0, unlocked.Index);
                    ui.StartSlideshow(0);
                    Require(!state.IsNew(unlocked), "slideshow clears NEW after image load");
                    ui.Back();
                    state = new LovePlusSpecialGalleryProgress(catalog);
                    ui.InitializeSpecial(catalog, state, id => played = id, () => { });
                    ui.StartSlideshow(-1);
                    Require(ui.ViewedCg == null && played == null, "empty slideshow does not play music or crash");
                    ui.Back();
                    ui.Initialize(events, new LovePlusEventGalleryProgress(events), LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"), _ => { }, () => { }, () => { }, allContentAvailable: true);
                }
                Debug.Log("LOVEPLUS_SPECIAL_GALLERY_UI_OK: " + output);

                void Render(string name)
                {
                    foreach (var node in root.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases();
                    foreach (var image in root.GetComponentsInChildren<RawImage>()) Require(image.texture != null, "all rendered textures present");
                    camera.Render();
                    RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    capture.Apply();
                    Require(capture.GetPixel(360, target.height - 1).g > .7f, "header fills screen top without black band");
                    File.WriteAllBytes(Path.Combine(output, name + "-720x" + target.height + ".png"), capture.EncodeToPNG());
                }
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previousHd);
                RenderTexture.active = previousTarget;
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(cameraHost);
                if (target != null) UnityEngine.Object.DestroyImmediate(target);
                if (capture != null) UnityEngine.Object.DestroyImmediate(capture);
            }
        }
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Special gallery UI smoke failed: " + message);
        }
    }
}
