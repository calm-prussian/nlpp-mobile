using System;
using System.Collections.Generic;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Demo.LovePlusGalleryMenuStyle;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusEventGalleryUi
    {
        private LovePlusDreamGalleryCatalog dreamCatalog;
        private LovePlusDreamGalleryProgress dreamProgress;
        private Action<LovePlusDreamGalleryEntry> playDream;
        private IReadOnlyList<LovePlusDreamGalleryEntry> dreamEntries;
        private int selectedDreamIndex = -1;
        private readonly List<GameObject> dreamSelections = new List<GameObject>();
        public int DreamPageIndex { get; private set; }
        public int DreamGirl { get; private set; }
        public int DreamPageCount => dreamEntries == null ? 0 :
            (dreamEntries.Count + LovePlusDreamGalleryCatalog.EntriesPerPage - 1) / LovePlusDreamGalleryCatalog.EntriesPerPage;
        public LovePlusDreamGalleryEntry SelectedDreamEntry => selectedDreamIndex < 0 ? null : dreamEntries[selectedDreamIndex];

        public void InitializeDream(LovePlusDreamGalleryCatalog data, LovePlusDreamGalleryProgress state,
            Action<LovePlusDreamGalleryEntry> start = null)
        {
            dreamCatalog = data;
            dreamProgress = state;
            playDream = start;
        }

        public void ShowIllustrations() => Show(Page.Illustrations);
        public void ShowDreamGirls() => Show(Page.DreamGirls);
        public void ResumeDreamGrid() => Show(Page.DreamGrid, immediate: true);

        public void SelectDreamGirl(int girl)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            DreamGirl = girl;
            dreamEntries = dreamCatalog.Entries(girl);
            DreamPageIndex = 0;
            selectedDreamIndex = -1;
            Show(Page.DreamGrid);
        }

        public void ChangeDreamPage(int delta)
        {
            if (CurrentPage != Page.DreamGrid || DreamPageCount <= 1) return;
            DreamPageIndex = (DreamPageIndex + delta % DreamPageCount + DreamPageCount) % DreamPageCount;
            selectedDreamIndex = -1;
            Render();
        }

        public void SelectDreamCell(int cell)
        {
            if (CurrentPage != Page.DreamGrid || cell < 0 || cell >= LovePlusDreamGalleryCatalog.EntriesPerPage) return;
            var index = DreamPageIndex * LovePlusDreamGalleryCatalog.EntriesPerPage + cell;
            if (index >= dreamEntries.Count) return;
            if (!IsDreamVisible(dreamEntries[index])) return;
            selectedDreamIndex = index;
            for (var i = 0; i < dreamSelections.Count; i++) dreamSelections[i].SetActive(i == cell);
            confirm.transform.parent.gameObject.SetActive(true);
        }

        private bool IsDreamVisible(LovePlusDreamGalleryEntry entry) => AllContentAvailable || dreamProgress.IsUnlocked(entry);

        public void ConfirmDreamSelection()
        {
            var entry = SelectedDreamEntry;
            if (CurrentPage != Page.DreamGrid || entry == null || !IsDreamVisible(entry)) return;
            if (playDream == null) { ShowError("梦境播放器尚未准备好。"); return; }
            playDream(entry);
        }

        private void RenderDreamContent()
        {
            BuildHeader();
            GalleryFooter(pageRoot, false, GuardPage(Back));
            var grid = Rect("Dream Grid", pageRoot, Vector2.zero, new Vector2(240, 208));
            dreamSelections.Clear();
            for (var cell = 0; cell < LovePlusDreamGalleryCatalog.EntriesPerPage; cell++)
            {
                var index = DreamPageIndex * LovePlusDreamGalleryCatalog.EntriesPerPage + cell;
                if (index >= dreamEntries.Count) break;
                var entry = dreamEntries[index];
                var column = cell % 3;
                var row = cell / 3;
                var resource = IsDreamVisible(entry) ? entry.ResourcePath :
                    ResourceRoot + "Dream/" + new[] { "Manaka", "Rinko", "Nene" }[DreamGirl] +
                    "/Tm_Blind_Dream01_" + (column * 3 + row + 1).ToString("00");
                var frame = Thumbnail(grid, "Dream Cell " + cell,
                    new Vector2(-62 + column * 62, 66 - row * 58), resource, out var selection);
                selection.SetActive(index == selectedDreamIndex);
                dreamSelections.Add(selection);
                if (dreamProgress.IsNew(entry))
                {
                    var marker = Texture(frame, "New", "Flist_New", new Vector2(13, -18), new Vector2(32, 24));
                    marker.gameObject.AddComponent<LovePlusPulse>();
                }
                var selectedCell = cell;
                Hit(frame, new Vector2(54, 54), GuardPage(() => SelectDreamCell(selectedCell)));
            }
            GalleryPageArrow(grid, false, GuardPage(() => ChangeDreamPage(-1)));
            GalleryPageArrow(grid, true, GuardPage(() => ChangeDreamPage(1)));
            PageCounter(grid, DreamPageIndex + 1, DreamPageCount);
            // Progress changes only after the host has prepared and started playback.
            confirm = GalleryFooter(pageRoot, true, GuardPage(ConfirmDreamSelection));
            confirm.transform.parent.gameObject.SetActive(SelectedDreamEntry != null);
            status = style.Label(pageRoot, "Gallery Status", "", new Vector2(0, 26), new Vector2(155, 26), 10);
            status.horizontalOverflow = HorizontalWrapMode.Wrap;
            status.rectTransform.anchorMin = status.rectTransform.anchorMax = new Vector2(.5f, 0);
        }
    }
}
