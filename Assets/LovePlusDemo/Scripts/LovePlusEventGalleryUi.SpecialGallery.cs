using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Demo.LovePlusGalleryMenuStyle;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusEventGalleryUi
    {
        private LovePlusSpecialGalleryCatalog specialCatalog;
        private LovePlusSpecialGalleryProgress specialProgress;
        private Action<uint?> specialMusic;
        private Action saveSpecial;
        private LovePlusSpecialGalleryEntry[] specialEntries = Array.Empty<LovePlusSpecialGalleryEntry>();
        private LovePlusSpecialGalleryEntry[] slides = Array.Empty<LovePlusSpecialGalleryEntry>();
        private Texture2D cgTexture;
        private Texture2D outgoingCgTexture;
        private RectTransform cgViewport;
        private GameObject cgHeader;
        private GameObject activeCgLayer;
        private GameObject outgoingCgLayer;
        private CanvasGroup cgTransition;
        private float transitionElapsed;
        private const float TransitionDuration = .7f;
        private LovePlusSpecialGalleryEntry viewedCg;
        private LovePlusSpecialGalleryEntry displayedCg;
        private LovePlusSpecialGalleryEntry outgoingCg;
        private RectTransform optionsPanel;
        private Text musicLabel;
        private Text speedLabel;
        private int musicIndex;
        private int speedIndex = 1;
        private int slideIndex;
        private float slideElapsed;
        public int SpecialGirl { get; private set; }
        public int SpecialPageIndex { get; private set; }
        public int SpecialPageCount => specialEntries.Length == 0 ? 0 : specialEntries.Max(entry => entry.Page) + 1;
        public LovePlusSpecialGalleryEntry ViewedCg => viewedCg;
        public int SlideIndex => slideIndex;
        public bool SlideshowOptionsVisible => optionsPanel != null && optionsPanel.gameObject.activeSelf;
        public float SlideshowTransitionProgress => cgTransition == null ? 1 : cgTransition.alpha;
        public bool UseHighDefinitionCg { get; private set; }
        public bool IsUsingHighDefinitionCg { get; private set; }

        public void SetUseHighDefinitionCg(bool enabled)
        {
            if (UseHighDefinitionCg == enabled) return;
            UseHighDefinitionCg = enabled;
            if (IsVisible && (CurrentPage == Page.SpecialPreview || CurrentPage == Page.Slideshow))
                RefreshCgQuality();
        }

        public void InitializeSpecial(LovePlusSpecialGalleryCatalog data, LovePlusSpecialGalleryProgress state,
            Action<uint?> music, Action save)
        {
            specialCatalog = data;
            specialProgress = state;
            specialMusic = music;
            saveSpecial = save;
        }

        public void ShowSpecial() => Show(Page.Special);

        public void SelectSpecialGirl(int girl)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            SpecialGirl = girl;
            specialEntries = specialCatalog.Entries(girl).ToArray();
            SpecialPageIndex = 0;
            Show(Page.SpecialGrid);
        }

        public void ChangeSpecialPage(int delta)
        {
            if (CurrentPage != Page.SpecialGrid || SpecialPageCount == 0) return;
            SpecialPageIndex = (SpecialPageIndex + delta % SpecialPageCount + SpecialPageCount) % SpecialPageCount;
            Render();
        }

        private bool IsSpecialVisible(LovePlusSpecialGalleryEntry entry) => AllContentAvailable || specialProgress.IsUnlocked(entry);

        public void SelectSpecialCell(int slot)
        {
            if (CurrentPage != Page.SpecialGrid) return;
            var entry = specialEntries.FirstOrDefault(value => value.Page == SpecialPageIndex && value.Slot == slot);
            if (entry == null || !IsSpecialVisible(entry)) return;
            viewedCg = entry;
            Show(Page.SpecialPreview, immediate: true);
        }

        public void StartSlideshow(int girl)
        {
            if (girl < -1 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            if (TryTitlePageTransition?.Invoke(() => StartSlideshow(girl)) == true) return;
            SpecialGirl = girl;
            slides = specialCatalog.AllEntries.Where(entry => !entry.Hidden && (girl < 0 || entry.Girl == girl) && IsSpecialVisible(entry)).ToArray();
            slideIndex = 0;
            slideElapsed = 0;
            viewedCg = slides.FirstOrDefault();
            Show(Page.Slideshow);
            if (slides.Length > 0) PlaySpecialMusic();
        }

        public void AdvanceSlideshow(float seconds)
        {
            if (CurrentPage != Page.Slideshow || SlideshowOptionsVisible || slides.Length < 2) return;
            seconds = Mathf.Max(0, seconds);
            if (cgTransition != null)
            {
                transitionElapsed += seconds;
                cgTransition.alpha = Mathf.SmoothStep(0, 1, transitionElapsed / TransitionDuration);
                if (transitionElapsed >= TransitionDuration) FinishCgTransition();
            }
            slideElapsed += seconds;
            var duration = specialCatalog.SlideSpeeds[speedIndex].Seconds;
            if (slideElapsed < duration) return;
            var steps = Mathf.FloorToInt(slideElapsed / duration);
            slideElapsed %= duration;
            slideIndex = (slideIndex + steps) % slides.Length;
            viewedCg = slides[slideIndex];
            ShowCg(crossfade: true);
        }

        private void Update()
        {
            AdvanceGalleryHeader(Time.unscaledDeltaTime);
            AdvanceEntryListTitle(Time.unscaledDeltaTime);
            AdvanceEntryListTransition(Time.unscaledDeltaTime);
            AdvanceGirlExit(Time.unscaledDeltaTime);
            AdvanceCategoryMenu(Time.unscaledDeltaTime);
            AdvanceSlideshow(Time.unscaledDeltaTime);
        }

        private void OnDisable()
        {
            RetireHeaderMotion();
            RetireCategoryMotion();
            RetireGirlExit();
            RetireEntryListTransition();
            pageGeneration++;
            if (!capsuleBusy) capsuleSelection?.Cancel();
            if (CurrentPage == Page.Slideshow) specialMusic?.Invoke(null);
            ReleaseCg();
            ReleaseBonusTextures();
        }

        private void ReleaseCg()
        {
            FinishCgTransition();
            if (activeCgLayer != null) Remove(activeCgLayer);
            activeCgLayer = null;
            displayedCg = null;
            cgViewport = null;
            cgHeader = null;
            if (cgTexture != null) Resources.UnloadAsset(cgTexture);
            cgTexture = null;
            IsUsingHighDefinitionCg = false;
        }

        private void FinishCgTransition()
        {
            if (cgTransition != null) cgTransition.alpha = 1;
            cgTransition = null;
            transitionElapsed = 0;
            if (outgoingCgLayer != null) Remove(outgoingCgLayer);
            outgoingCgLayer = null;
            outgoingCg = null;
            // Adjacent expression variants can share the same loaded texture.
            if (outgoingCgTexture != null && outgoingCgTexture != cgTexture) Resources.UnloadAsset(outgoingCgTexture);
            outgoingCgTexture = null;
        }

        private void ShowCg(bool crossfade)
        {
            if (viewedCg == null || cgViewport == null) return;
            FinishCgTransition();
            var next = ResolveCgTexture(viewedCg, out var highDefinition);
            IsUsingHighDefinitionCg = highDefinition;
            outgoingCgLayer = activeCgLayer;
            outgoingCgTexture = cgTexture;
            outgoingCg = displayedCg;
            cgTexture = next;
            displayedCg = viewedCg;
            var layer = Rect("CG Layer", cgViewport, Vector2.zero, Vector2.zero);
            layer.anchorMin = Vector2.zero;
            layer.anchorMax = Vector2.one;
            activeCgLayer = layer.gameObject;
            // Only matte the letterbox regions. A white quad behind the CG
            // would also fade in and wash out the image at the midpoint.
            layer.gameObject.AddComponent<Image>().color = Color.clear;
            ConfigureCgLayer(layer, viewedCg, next, highDefinition, preserveView: false);
            if (crossfade && outgoingCgLayer != null)
            {
                cgTransition = layer.gameObject.AddComponent<CanvasGroup>();
                cgTransition.alpha = 0;
            }
            else FinishCgTransition();
            if (specialProgress.MarkRead(viewedCg)) saveSpecial?.Invoke();
        }

        private Texture2D ResolveCgTexture(LovePlusSpecialGalleryEntry entry, out bool highDefinition)
        {
            var texture = UseHighDefinitionCg
                ? LovePlus.Content.LovePlusResources.Load<Texture2D>("LovePlusDemo/HighDefinition/EventSprites/" + entry.TextureName)
                : null;
            highDefinition = texture != null;
            texture ??= LovePlus.Content.LovePlusResources.Load<Texture2D>(entry.FullResourcePath);
            return texture != null ? texture : throw new InvalidOperationException("Missing CG image: " + entry.FullResourcePath);
        }

        private void RefreshCgQuality()
        {
            if (activeCgLayer == null || displayedCg == null) return;
            // Resolve both layers before replacing or unloading either one:
            // expression variants can share a texture during a crossfade.
            var active = ResolveCgTexture(displayedCg, out var activeHd);
            var outgoingHd = false;
            var outgoing = outgoingCgLayer != null && outgoingCg != null
                ? ResolveCgTexture(outgoingCg, out outgoingHd) : null;
            var oldActive = cgTexture;
            var oldOutgoing = outgoingCgTexture;
            ConfigureCgViewport();
            ConfigureCgLayer((RectTransform)activeCgLayer.transform, displayedCg, active, activeHd, preserveView: true);
            if (outgoing != null)
                ConfigureCgLayer((RectTransform)outgoingCgLayer.transform, outgoingCg, outgoing, outgoingHd, preserveView: true);
            cgTexture = active;
            outgoingCgTexture = outgoing;
            IsUsingHighDefinitionCg = activeHd;
            if (oldActive != null && oldActive != active && oldActive != outgoing) Resources.UnloadAsset(oldActive);
            if (oldOutgoing != null && oldOutgoing != oldActive && oldOutgoing != active && oldOutgoing != outgoing)
                Resources.UnloadAsset(oldOutgoing);
        }

        private void ConfigureCgLayer(RectTransform layer, LovePlusSpecialGalleryEntry entry,
            Texture2D texture, bool highDefinition, bool preserveView)
        {
            for (var i = layer.childCount - 1; i >= 0; i--)
                if (layer.GetChild(i).name == "CG Letterbox") Remove(layer.GetChild(i).gameObject);
            var displaySize = highDefinition
                ? new Vector2(texture.width, texture.height)
                : new Vector2(entry.DisplayWidth, entry.DisplayHeight);
            AddCgLetterbox(layer, displaySize, highDefinition);
            var viewer = layer.GetComponent<LovePlusGalleryImageViewport>() ??
                layer.gameObject.AddComponent<LovePlusGalleryImageViewport>();
            viewer.AllowZoom = CurrentPage == Page.SpecialPreview;
            var width = (float)entry.DisplayWidth / entry.SourceWidth;
            var height = (float)entry.DisplayHeight / entry.SourceHeight;
            var uv = highDefinition ? new UnityEngine.Rect(0, 0, 1, 1) : new UnityEngine.Rect(0, 1 - height, width, height);
            viewer.Configure(texture, uv, displaySize, preserveView: preserveView, fitWidth: true);
        }

        private void AddCgLetterbox(RectTransform layer, Vector2 displaySize, bool highDefinition)
        {
            // Zoomable previews use the stationary white viewport underneath.
            if (CurrentPage != Page.Slideshow) return;
            var size = layer.rect.size;
            var fitted = displaySize * (size.x / displaySize.x);
            var horizontalGap = Mathf.Max(0, (size.x - fitted.x) / 2);
            var verticalGap = Mathf.Max(0, (size.y - fitted.y) / 2);
            if (horizontalGap > .01f)
            {
                Matte(new Vector2(-(size.x + fitted.x) / 4, 0), new Vector2(horizontalGap, size.y));
                Matte(new Vector2((size.x + fitted.x) / 4, 0), new Vector2(horizontalGap, size.y));
            }
            if (verticalGap > .01f)
            {
                Matte(new Vector2(0, -(size.y + fitted.y) / 4), new Vector2(size.x, verticalGap));
                Matte(new Vector2(0, (size.y + fitted.y) / 4), new Vector2(size.x, verticalGap));
            }

            void Matte(Vector2 position, Vector2 dimensions)
            {
                var image = Rect("CG Letterbox", layer, position, dimensions).gameObject.AddComponent<Image>();
                image.color = highDefinition ? Color.black : Color.white;
                image.raycastTarget = false;
            }
        }

        private void RenderSpecialMenu()
        {
            for (var girl = 0; girl < 3; girl++)
            {
                var selectedGirl = girl;
                var row = Rect("Special Heroine " + girl, pageRoot, new Vector2(0, 66 - girl * 55), new Vector2(220, 52));
                Texture(row, "Face", new[] { "Gal_M_face01", "Gal_R_face01", "Gal_N_face01" }[girl], new Vector2(-72, 0), new Vector2(64, 64));
                SpecialMenuAction(row, false, new Vector2(-5, 0), () => SelectSpecialGirl(selectedGirl));
                SpecialMenuAction(row, true, new Vector2(62, 0), () => StartSlideshow(selectedGirl));
            }
            var all = Rect("Special All", pageRoot, new Vector2(0, -101), new Vector2(220, 42));
            style.Label(all, "All Label", "所有", new Vector2(-72, 0), new Vector2(60, 30), 16);
            SpecialMenuAction(all, true, new Vector2(28, 0), () => StartSlideshow(-1));
        }

        private void SpecialMenuAction(Transform parent, bool slideshow, Vector2 position, Action action)
        {
            var root = Rect(slideshow ? "Slideshow" : "Preview", parent, position, new Vector2(54, 48));
            var icon = Rect("Icon", root, new Vector2(0, 6), new Vector2(32, 32)).gameObject.AddComponent<LovePlusGalleryActionIcon>();
            icon.Slideshow = slideshow;
            icon.raycastTarget = false;
            if (slideshow) style.Label(root, "Label", "幻灯片", new Vector2(0, -15), new Vector2(54, 18), 11);
            else style.Label(root, "Label", "预览", new Vector2(0, -15), new Vector2(54, 18), 11);
            Hit(root, root.sizeDelta, action);
        }

        private void RenderSpecialGrid()
        {
            BuildHeader();
            GalleryFooter(pageRoot, false, Back);
            var grid = Rect("Special Grid", pageRoot, Vector2.zero, new Vector2(240, 208));
            foreach (var entry in specialEntries.Where(value => value.Page == SpecialPageIndex))
            {
                var slot = entry.Slot;
                var frame = Thumbnail(grid, "Special Cell " + slot, new Vector2(-62 + slot % 3 * 62, 66 - slot / 3 * 58),
                    IsSpecialVisible(entry) ? entry.ResourcePath : entry.BlindResourcePath, out var selection);
                selection.SetActive(false);
                if (specialProgress.IsNew(entry))
                {
                    var marker = Texture(frame, "New", "Flist_New", new Vector2(13, -18), new Vector2(32, 24));
                    marker.gameObject.AddComponent<LovePlusPulse>();
                }
                Hit(frame, new Vector2(54, 54), () => SelectSpecialCell(slot));
            }
            GalleryPageArrow(grid, false, () => ChangeSpecialPage(-1));
            GalleryPageArrow(grid, true, () => ChangeSpecialPage(1));
            PageCounter(grid, SpecialPageIndex + 1, SpecialPageCount);
        }

        private void RenderCg()
        {
            BuildHeader();
            cgHeader = pageRoot.Find("Gallery Header").gameObject;
            cgViewport = Rect("CG Viewport", pageRoot, Vector2.zero, Vector2.zero);
            cgViewport.anchorMin = Vector2.zero;
            cgViewport.anchorMax = Vector2.one;
            cgViewport.gameObject.AddComponent<RectMask2D>();
            cgViewport.gameObject.AddComponent<Image>();
            ConfigureCgViewport();
            ShowCg(crossfade: false);
            cgHeader.transform.SetAsLastSibling();
            GalleryFooter(pageRoot, false, Back);
            if (CurrentPage == Page.Slideshow)
            {
                style.OptionsFooter(pageRoot, ToggleSlideshowOptions);
                BuildSlideshowOptions();
            }
        }

        private void ConfigureCgViewport()
        {
            // Quality changes replace pixels, preserving the full-width view
            // and the common title bar above the image.
            cgHeader?.SetActive(true);
            cgViewport.anchoredPosition = UseHighDefinitionCg ? Vector2.zero : new Vector2(0, 6);
            cgViewport.sizeDelta = UseHighDefinitionCg ? Vector2.zero : new Vector2(0, -86);
            cgViewport.GetComponent<Image>().color = UseHighDefinitionCg ? Color.black : Color.white;
        }

        public void ToggleSlideshowOptions()
        {
            if (CurrentPage != Page.Slideshow || optionsPanel == null ||
                TryTitlePageTransition?.Invoke(ToggleSlideshowOptions) == true) return;
            optionsPanel.gameObject.SetActive(!optionsPanel.gameObject.activeSelf);
            slideElapsed = 0;
        }

        public void ChangeSlideshowMusic(int delta)
        {
            musicIndex = (musicIndex + delta % specialCatalog.BgmTracks.Count + specialCatalog.BgmTracks.Count) % specialCatalog.BgmTracks.Count;
            if (musicLabel != null) musicLabel.text = specialCatalog.BgmTracks[musicIndex].Title;
            if (CurrentPage == Page.Slideshow && slides.Length > 0) PlaySpecialMusic();
        }

        public void ChangeSlideshowSpeed(int delta)
        {
            speedIndex = (speedIndex + delta % specialCatalog.SlideSpeeds.Count + specialCatalog.SlideSpeeds.Count) % specialCatalog.SlideSpeeds.Count;
            slideElapsed = 0;
            if (speedLabel != null) speedLabel.text = specialCatalog.SlideSpeeds[speedIndex].Title;
        }

        private void PlaySpecialMusic() => specialMusic?.Invoke(specialCatalog.BgmTracks[musicIndex].SoundId);

        private void BuildSlideshowOptions()
        {
            optionsPanel = Rect("Slideshow Options", pageRoot, Vector2.zero, new Vector2(224, 194));
            ListPanel(optionsPanel, Vector2.zero, optionsPanel.sizeDelta);
            style.Label(optionsPanel, "BGM Heading", "BGM", new Vector2(0, 69), new Vector2(180, 20), 13);
            musicLabel = OptionRow(optionsPanel, "Music", 43, specialCatalog.BgmTracks[musicIndex].Title, ChangeSlideshowMusic);
            style.Label(optionsPanel, "Speed Heading", "播放速度", new Vector2(0, 5), new Vector2(180, 20), 13);
            speedLabel = OptionRow(optionsPanel, "Speed", -21, specialCatalog.SlideSpeeds[speedIndex].Title, ChangeSlideshowSpeed);
            var close = Rect("Slideshow Close", optionsPanel, new Vector2(0, -67), new Vector2(76, 28));
            ListPanel(close, Vector2.zero, close.sizeDelta);
            style.Label(close, "Close Label", "关闭", Vector2.zero, close.sizeDelta, 12);
            Hit(close, close.sizeDelta, ToggleSlideshowOptions);
            optionsPanel.gameObject.SetActive(false);
        }

        private Text OptionRow(Transform parent, string name, float y, string value, Action<int> change)
        {
            var row = Rect(name, parent, new Vector2(0, y), new Vector2(208, 32));
            var border = Rect("Value Border", row, Vector2.zero, new Vector2(138, 26));
            border.gameObject.AddComponent<Image>().color = new Color32(191, 194, 194, 255);
            var surface = Rect("Value Surface", border, Vector2.zero, new Vector2(-2.4f, -2.4f));
            surface.anchorMin = Vector2.zero;
            surface.anchorMax = Vector2.one;
            surface.gameObject.AddComponent<Image>().color = Color.white;
            var label = style.Label(row, "Value", value, Vector2.zero, new Vector2(130, 24), 11);
            label.resizeTextForBestFit = true;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.resizeTextMinSize = 8;
            label.resizeTextMaxSize = 11;
            var left = PageArrow(row, false, () => change(-1));
            ((RectTransform)left.transform.parent).anchoredPosition = new Vector2(-87, 0);
            var right = PageArrow(row, true, () => change(1));
            ((RectTransform)right.transform.parent).anchoredPosition = new Vector2(87, 0);
            return label;
        }
    }
}
