using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusEventGalleryUi
    {
        private LovePlusCapsuleGalleryCatalog capsuleCatalog;
        private LovePlusCapsuleGalleryProgress capsuleProgress;
        private LovePlusCapsuleGallerySelection capsuleSelection;
        private Action<LovePlusCapsuleGalleryProgress.Snapshot> saveCapsule;
        private Action<LovePlusCapsuleGalleryCatalog.Entry> playCapsule;
        private Action<LovePlusCapsuleGalleryCatalog.Entry> previewCapsule;
        private LovePlusCapsuleGalleryCatalog.Entry[] capsuleEntries = Array.Empty<LovePlusCapsuleGalleryCatalog.Entry>();
        private LovePlusCapsuleGalleryCatalog.Entry capsuleConfirmed;
        private string capsuleSelectedId;
        private float capsuleScrollPosition = 1;
        private bool capsuleBusy, capsuleDispatched;

        public int CapsuleGirl { get; private set; }
        public bool CapsuleDirectoryAvailable { get; private set; }
        public bool CapsuleDirectoryComplete { get; private set; }
        public IReadOnlyList<LovePlusCapsuleGalleryCatalog.Entry> DisplayedCapsuleEntries => Array.AsReadOnly(capsuleEntries);
        public LovePlusCapsuleGalleryCatalog.Entry SelectedCapsuleEntry => capsuleSelection?.Pending ?? capsuleConfirmed ??
            (previewCapsule != null && capsuleSelectedId != null ? capsuleCatalog.RequireEntry(capsuleSelectedId) : null);

        //Only a host with both real storage and playback may advertise this
        //menu. Binding a UI component is separate from Bootstrap integration.
        public void InitializeCapsule(LovePlusCapsuleGalleryCatalog data, LovePlusCapsuleGalleryProgress state,
            Action<LovePlusCapsuleGalleryCatalog.Entry> start, Action<LovePlusCapsuleGalleryProgress.Snapshot> save,
            Action<LovePlusCapsuleGalleryCatalog.Entry> previewLocked = null)
        {
            if (capsuleBusy) throw new InvalidOperationException("Cannot replace the Capsule owner during confirmation.");
            if (data == null || state == null || start == null || save == null) throw new ArgumentNullException();
            state.TryReadUnlocked(data.AllEntries[0], out _); //Require the actual catalog owner, without guessing a bit.
            pageGeneration++;
            capsuleCatalog = data; capsuleProgress = state;
            capsuleSelection = new LovePlusCapsuleGallerySelection(data, state);
            playCapsule = start; saveCapsule = save; previewCapsule = previewLocked;
            capsuleEntries = Array.Empty<LovePlusCapsuleGalleryCatalog.Entry>();
            capsuleSelectedId = null; capsuleConfirmed = null; capsuleDispatched = false;
            if (IsVisible && (CurrentPage == Page.CapsuleGirls || CurrentPage == Page.CapsuleEntries)) ShowCapsuleGirls();
        }

        public void ShowCapsuleGirls()
        {
            if (capsuleBusy) return;
            if (capsuleSelection == null) throw new InvalidOperationException("Capsule page has no storage/playback owner.");
            capsuleSelection.Cancel(); capsuleConfirmed = null; capsuleSelectedId = null; capsuleDispatched = false;
            capsuleEntries = Array.Empty<LovePlusCapsuleGalleryCatalog.Entry>();
            Show(Page.CapsuleGirls);
        }

        public void SelectCapsuleGirl(int girl)
        {
            if (!IsVisible || CurrentPage != Page.CapsuleGirls || capsuleBusy) return;
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            CapsuleGirl = girl; capsuleScrollPosition = 1;
            capsuleSelection.Cancel(); capsuleConfirmed = null; capsuleSelectedId = null; capsuleDispatched = false;
            Show(Page.CapsuleEntries, enterEntryList: true);
        }

        public void ResumeCapsuleList()
        {
            if (capsuleBusy) return;
            if (capsuleSelection == null) throw new InvalidOperationException("Capsule page has no owner.");
            capsuleDispatched = false; capsuleConfirmed = null;
            Show(Page.CapsuleEntries);
        }

        public void ResumeCapsuleListAfterPlayback()
        {
            if (capsuleBusy) return;
            capsuleSelection.Cancel();
            capsuleSelectedId = null;
            capsuleDispatched = false;
            capsuleConfirmed = null;
            Show(Page.CapsuleEntries, immediate: true);
            BeginEntryListTransition(ListTransition.ReplayReturn);
        }

        private void BuildCapsuleEntries()
        {
            capsuleEntries = CapsuleEntries(out var complete).ToArray();
            CapsuleDirectoryComplete = complete;
            CapsuleDirectoryAvailable = complete || capsuleEntries.Length > 0;
            var selected = Array.FindIndex(capsuleEntries, entry => entry.Id == capsuleSelectedId);
            if (selected < 0)
            {
                capsuleSelection.Cancel(); capsuleConfirmed = null; capsuleSelectedId = null;
            }
            else if (capsuleConfirmed == null && capsuleSelection.Pending == null && IsCapsuleUnlocked(capsuleEntries[selected]))
                capsuleSelection.SelectKnownEntry(capsuleEntries[selected]);
            BuildEntryList(capsuleEntries.Length, i => capsuleEntries[i].Title,
                i => capsuleProgress.TryReadNew(capsuleEntries[i], out var fresh) && fresh,
                SelectCapsuleEntry, ConfirmCapsuleSelection, selected, capsuleScrollPosition);
            confirm.interactable = !capsuleDispatched;
            status.text = UsesTitleHost ? "" : CapsuleDirectoryNotice;
        }

        private IReadOnlyList<LovePlusCapsuleGalleryCatalog.Entry> CapsuleEntries(out bool complete)
        {
            var known = capsuleProgress.KnownVisibleEntries(CapsuleGirl, out complete);
            return previewCapsule == null ? known : capsuleCatalog.VisibleMetadata(CapsuleGirl);
        }

        private bool IsCapsuleUnlocked(LovePlusCapsuleGalleryCatalog.Entry entry) =>
            capsuleProgress.TryReadUnlocked(entry, out var unlocked) && unlocked;

        private string CapsuleDirectoryNotice => CapsuleDirectoryComplete ? "" : capsuleEntries.Length > 0
            ? "部分历史未保留，仅显示已知条目。" : "历史数据不完整，暂无可确认的条目。";

        public void SelectCapsuleEntry(int position)
        {
            if (!IsVisible || CurrentPage != Page.CapsuleEntries || capsuleBusy || capsuleDispatched || EntryListTransitionActive ||
                position < 0 || position >= capsuleEntries.Length) return;
            var current = CapsuleEntries(out _);
            if (!current.SequenceEqual(capsuleEntries))
            {
                capsuleSelection.Cancel(); capsuleSelectedId = null; capsuleConfirmed = null;
                Render(); status.text = "列表已更新，请重新选择。"; return;
            }
            if (capsuleSelectedId == capsuleEntries[position].Id) { ConfirmCapsuleSelection(); return; }
            capsuleConfirmed = null;
            capsuleSelection.Cancel();
            var entry = capsuleEntries[position];
            if (previewCapsule == null || IsCapsuleUnlocked(entry)) capsuleSelection.SelectKnownEntry(entry);
            capsuleSelectedId = entry.Id;
            SetListCursor(position);
            SelectListTitle(position);
            newMarkerAnimation?.Restart();
            confirm.transform.parent.gameObject.SetActive(true);
            status.text = UsesTitleHost ? "" : CapsuleDirectoryNotice;
            playListSound?.Invoke(ListSelectSound);
        }

        public void ConfirmCapsuleSelection()
        {
            if (!IsVisible || CurrentPage != Page.CapsuleEntries || capsuleBusy || capsuleDispatched || EntryListTransitionActive ||
                SelectedCapsuleEntry == null) return;
            capsuleScrollPosition = scroll.verticalNormalizedPosition;
            BeginEntryListTransition(ListTransition.Confirm);
        }

        private void CompleteCapsuleSelection()
        {
            var generation = pageGeneration;
            capsuleBusy = true;
            try
            {
                var selected = SelectedCapsuleEntry;
                if (previewCapsule != null && selected != null && !IsCapsuleUnlocked(selected))
                {
                    capsuleDispatched = true;
                    confirm.interactable = false;
                    previewCapsule(selected);
                    return;
                }
                if (capsuleConfirmed == null && capsuleSelection.Pending == null && selected != null)
                    capsuleSelection.SelectKnownEntry(selected);
                //A failed player launch retries the already saved confirmation;
                //a failed save retains Selection.Pending and performs no launch.
                var entry = capsuleConfirmed ?? capsuleSelection.Confirm(saveCapsule);
                if (!IsVisible || generation != pageGeneration || CurrentPage != Page.CapsuleEntries) return;
                capsuleConfirmed = entry;
                for (var i = 0; i < capsuleEntries.Length; i++)
                    newMarkers[i].SetActive(capsuleProgress.TryReadNew(capsuleEntries[i], out var fresh) && fresh);
                capsuleDispatched = true; confirm.interactable = false;
                playCapsule(entry);
            }
            catch (Exception exception)
            {
                if (IsVisible && generation == pageGeneration && CurrentPage == Page.CapsuleEntries)
                {
                    capsuleDispatched = false; confirm.interactable = true;
                    status.text = capsuleConfirmed == null && capsuleSelection.Pending != null
                        ? "保存失败，请重试或返回。" : "播放启动失败，请重试或返回。";
                }
                Debug.LogWarning("LOVEPLUS_CAPSULE_PAGE_CONFIRM_FAILED: " + exception.Message);
            }
            finally { capsuleBusy = false; }
        }
    }
}
