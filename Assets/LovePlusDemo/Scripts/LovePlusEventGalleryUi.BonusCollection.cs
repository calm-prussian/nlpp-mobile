using System;
using System.Collections.Generic;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Demo.LovePlusGalleryMenuStyle;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusEventGalleryUi
    {
        private LovePlusBonusCollectionCatalog bonusCatalog;
        private LovePlusBonusCollectionProgress bonusProgress;
        private Action saveBonus;
        private LovePlusBonusCollectionEntry viewedBonus;
        private LovePlusFriendMailTextCatalog bonusTextCatalog;
        private readonly List<Texture2D> bonusLoadedTextures = new List<Texture2D>();

        public int BonusPageIndex { get; private set; }
        public int BonusPageCount => bonusCatalog == null ? 0 : LovePlusBonusCollectionCatalog.PageCount;
        public LovePlusBonusCollectionEntry ViewedBonus => viewedBonus;

        public void InitializeBonus(
            LovePlusBonusCollectionCatalog data,
            LovePlusBonusCollectionProgress state,
            Action save)
        {
            bonusCatalog = data;
            bonusProgress = state;
            saveBonus = save;
        }

        public void ShowBonusGrid()
        {
            BonusPageIndex = Mathf.Clamp(BonusPageIndex, 0, Mathf.Max(0, BonusPageCount - 1));
            Show(Page.BonusGrid);
        }

        public void ChangeBonusPage(int delta)
        {
            if (CurrentPage != Page.BonusGrid || BonusPageCount == 0) return;
            BonusPageIndex = (BonusPageIndex + delta % BonusPageCount + BonusPageCount) % BonusPageCount;
            Render();
        }

        private bool IsBonusVisible(LovePlusBonusCollectionEntry entry) =>
            entry != null && (AllContentAvailable || (bonusProgress != null && bonusProgress.IsUnlocked(entry)));

        public void SelectBonusCell(int slot)
        {
            if (CurrentPage != Page.BonusGrid || bonusCatalog == null || slot < 0 || slot >= LovePlusBonusCollectionCatalog.ItemsPerPage)
                return;
            var index = BonusPageIndex * LovePlusBonusCollectionCatalog.ItemsPerPage + slot;
            if (index < 0 || index >= LovePlusBonusCollectionCatalog.TotalCount)
                return;
            var entry = bonusCatalog.EntryAt(index);
            if (!IsBonusVisible(entry))
                return;
            viewedBonus = entry;
            if (bonusProgress != null && bonusProgress.MarkRead(entry))
                saveBonus?.Invoke();
            Show(Page.BonusPreview, immediate: true);
        }

        private void ReleaseBonusTextures()
        {
            for (var i = 0; i < bonusLoadedTextures.Count; i++)
            {
                var tex = bonusLoadedTextures[i];
                if (tex == null) continue;
                LovePlusHighDefinitionUi.UnregisterExternalSource(tex);
                DestroyBonusTexture(tex);
            }
            bonusLoadedTextures.Clear();
        }

        private static void DestroyBonusTexture(Texture2D tex)
        {
            if (tex == null) return;
            if (Application.isPlaying) Destroy(tex);
            else DestroyImmediate(tex);
        }

        private Texture2D TryLoadBonusArtworkTexture(string artworkPath)
        {
            if (string.IsNullOrWhiteSpace(artworkPath))
                return null;
            try
            {
                var root = LovePlusResources.RomRoot ?? LovePlusExternalContentRoot.DefaultPath;
                var bytes = LovePlusInventoryPanelUi.ReadPicture(root, artworkPath);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!tex.LoadImage(bytes, true))
                {
                    DestroyBonusTexture(tex);
                    return null;
                }
                tex.name = "LovePlusDemo/UI/BonusCollection/" + artworkPath;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                LovePlusHighDefinitionUi.RegisterExternalSource(tex, tex.name);
                bonusLoadedTextures.Add(tex);
                return tex;
            }
            catch
            {
                return null;
            }
        }

        private (string Name, string Description) ResolveBonusEntryText(LovePlusBonusCollectionEntry entry)
        {
            var fallbackName = $"{entry.CategoryLabel} #{entry.Index + 1:D3}";
            var fallbackDesc = $"编号 #{entry.Index + 1:D3} · {entry.CategoryLabel}";
            try
            {
                bonusTextCatalog ??= LovePlusFriendMailTextCatalog.LoadFromResources();
                if (bonusTextCatalog != null)
                {
                    var name = bonusTextCatalog.Resolve((ushort)entry.NameTable, entry.NameEntry);
                    var desc = bonusTextCatalog.Resolve((ushort)entry.DescriptionTable, entry.DescriptionEntry);
                    if (!string.IsNullOrWhiteSpace(name)) fallbackName = name.Trim();
                    if (!string.IsNullOrWhiteSpace(desc)) fallbackDesc = desc.Trim();
                }
            }
            catch
            {
                // Keep clean numeric/category labels when TRB resources are unmounted in headless Editor tests.
            }
            return (fallbackName, fallbackDesc);
        }

        private void RenderBonusGrid()
        {
            BuildHeader();
            GalleryFooter(pageRoot, false, Back);
            var grid = Rect("Bonus Grid", pageRoot, Vector2.zero, new Vector2(240, 208));

            if (bonusCatalog != null)
            {
                var unlockedTotal = AllContentAvailable
                    ? LovePlusBonusCollectionCatalog.TotalCount
                    : (bonusProgress?.UnlockedCount ?? 0);
                var summary = style.Label(
                    grid,
                    "Bonus Summary",
                    $"收集进度 {unlockedTotal} / {LovePlusBonusCollectionCatalog.TotalCount}",
                    new Vector2(0, 102),
                    new Vector2(200, 16),
                    10);
                summary.color = new Color32(102, 112, 116, 255);

                for (var slot = 0; slot < LovePlusBonusCollectionCatalog.ItemsPerPage; slot++)
                {
                    var index = BonusPageIndex * LovePlusBonusCollectionCatalog.ItemsPerPage + slot;
                    if (index >= LovePlusBonusCollectionCatalog.TotalCount)
                        break;

                    var entry = bonusCatalog.EntryAt(index);
                    var unlocked = IsBonusVisible(entry);
                    var pos = new Vector2(-62 + slot % 3 * 62, 66 - slot / 3 * 58);
                    var blindPath = entry.GetBlindResourcePath(slot);
                    RectTransform frame;
                    GameObject selection;
                    if (LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Gallery/Thumbnails/" + blindPath.Substring(ResourceRoot.Length)) != null ||
                        LovePlusResources.Load<Texture2D>(blindPath) != null)
                    {
                        frame = Thumbnail(grid, "Bonus Cell " + slot, pos, blindPath, out selection);
                    }
                    else
                    {
                        frame = Rect("Bonus Cell " + slot, grid, pos, new Vector2(56, 56));
                        var fallbackBg = frame.gameObject.AddComponent<Image>();
                        fallbackBg.color = new Color32(226, 232, 236, 255);
                        var raw = Rect("Dream Thumbnail", frame, Vector2.zero, new Vector2(50, 50)).gameObject.AddComponent<RawImage>();
                        raw.color = new Color32(204, 214, 220, 255);
                        raw.raycastTarget = false;
                        selection = Rect("Selection", frame, Vector2.zero, new Vector2(56, 56)).gameObject;
                    }
                    selection.SetActive(false);

                    if (unlocked)
                    {
                        var artworkTex = TryLoadBonusArtworkTexture(entry.ArtworkPath);
                        if (artworkTex != null)
                        {
                            var thumbImage = (frame.Find("Dream Thumbnail") ?? frame.Find("Thumbnail"))?.GetComponent<RawImage>();
                            if (thumbImage != null)
                            {
                                thumbImage.texture = artworkTex;
                                thumbImage.color = Color.white;
                            }
                        }
                        else
                        {
                            var badge = style.Label(frame, "Number", $"#{entry.Index + 1:D3}", Vector2.zero, new Vector2(48, 20), 10);
                            badge.color = new Color32(70, 92, 104, 255);
                        }
                    }

                    if (bonusProgress != null && bonusProgress.IsNew(entry))
                    {
                        var marker = Texture(frame, "New", "Flist_New", new Vector2(13, -18), new Vector2(32, 24));
                        marker.gameObject.AddComponent<LovePlusPulse>();
                    }

                    var capturedSlot = slot;
                    Hit(frame, new Vector2(54, 54), () => SelectBonusCell(capturedSlot));
                }
            }

            GalleryPageArrow(grid, false, () => ChangeBonusPage(-1));
            GalleryPageArrow(grid, true, () => ChangeBonusPage(1));
            PageCounter(grid, BonusPageIndex + 1, Math.Max(1, BonusPageCount));
        }

        private void RenderBonusPreview()
        {
            BuildHeader();
            var card = Rect("Bonus Preview Card", pageRoot, new Vector2(0, 6), new Vector2(222, 256));
            LovePlusWindowFrame.Create(card, "Bonus Preview Frame", LovePlusWindowStyle.TelephonePlus, Vector2.zero, card.sizeDelta);

            if (viewedBonus != null)
            {
                var (itemName, itemDesc) = ResolveBonusEntryText(viewedBonus);
                var badge = style.Label(
                    card,
                    "Bonus Category",
                    $"No.{viewedBonus.Index + 1:D3} · {viewedBonus.CategoryLabel}",
                    new Vector2(0, 106),
                    new Vector2(198, 18),
                    10);
                badge.color = new Color32(110, 124, 130, 255);

                var artFrame = Rect("Bonus Artwork Viewport", card, new Vector2(0, 36), new Vector2(132, 112));
                artFrame.gameObject.AddComponent<RectMask2D>();
                var bg = artFrame.gameObject.AddComponent<Image>();
                bg.color = Color.white;

                var tex = TryLoadBonusArtworkTexture(viewedBonus.ArtworkPath) ??
                          LovePlusResources.Load<Texture2D>(viewedBonus.BlindResourcePath);
                if (tex != null)
                {
                    var layer = Rect("Bonus Artwork Layer", artFrame, Vector2.zero, Vector2.zero);
                    layer.anchorMin = Vector2.zero;
                    layer.anchorMax = Vector2.one;
                    var viewer = layer.gameObject.AddComponent<LovePlusGalleryImageViewport>();
                    viewer.AllowZoom = true;
                    viewer.Configure(
                        tex,
                        new UnityEngine.Rect(0, 0, 1, 1),
                        new Vector2(Mathf.Max(64, tex.width), Mathf.Max(64, tex.height)),
                        preserveView: false,
                        fitWidth: false);
                }

                var titleLabel = style.Label(card, "Bonus Title", itemName, new Vector2(0, -34), new Vector2(198, 22), 13);
                titleLabel.horizontalOverflow = HorizontalWrapMode.Wrap;

                var descLabel = style.Label(card, "Bonus Description", itemDesc, new Vector2(0, -80), new Vector2(196, 66), 11, TextAnchor.UpperLeft);
                descLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
                descLabel.verticalOverflow = VerticalWrapMode.Truncate;
            }

            GalleryFooter(pageRoot, false, Back);
        }
    }
}
