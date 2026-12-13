using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Demo.LovePlusGalleryMenuStyle;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusEventGalleryUi
    {
        private LovePlusTravelGallery travelGallery;
        private Action<LovePlusTravelGallery> saveTravelGallery;
        private Action<int, int, int> playTravelGallery;
        private int[] travelSlots = Array.Empty<int>();
        private int selectedTravelTrip = -1;
        private int selectedTravelEvent = -1;
        private float travelTripScroll = 1;
        private float travelEventScroll = 1;
        private LovePlusTexturedButton travelLock;
        private bool TravelGalleryVisible => travelGallery?.IsVisible == true;

        public void BindTravelGallery(LovePlusTravelGallery data, Action<LovePlusTravelGallery> save,
            Action<int, int, int> replay)
        {
            travelGallery = data;
            saveTravelGallery = save;
            playTravelGallery = replay;
        }

        private void SelectTravelGirl(int girl)
        {
            Girl = girl;
            selectedTravelTrip = -1;
            travelTripScroll = 1;
            Show(Page.TravelTrips, enterEntryList: true);
        }

        private LovePlusLoverTravelRecordSnapshot TravelTrip(int row) => travelGallery.Archive.Record(Girl, travelSlots[row]);

        private void BuildTravelTrips()
        {
            travelSlots = travelGallery.Slots(Girl);
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            var listTop = BuildSharedEntryList(travelSlots.Length,
                row => LovePlusTravelGallery.TripTitle(TravelTrip(row), text),
                row => LovePlusTravelGallery.IsNew(TravelTrip(row)) && !LovePlusTravelGallery.IsLocked(TravelTrip(row)),
                SelectTravelTrip, ConfirmTravelTrip, selectedTravelTrip, travelTripScroll, topInset: 83, adornRow: AddTravelLock, compactTripTitle: true);
            travelLock = LovePlusTexturedButton.Create(pageRoot, sharedFont, "Travel Lock", "锁定", Vector2.zero,
                new Vector2(39, 26), GuardPage(ToggleTravelLock), padding: new RectOffset(1, 1, 1, 1), fontSize: 12);
            var rect = (RectTransform)travelLock.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1);
            rect.anchoredPosition = new Vector2(91.5f, 21 - listTop);
            RefreshTravelTripSelection();
            if (travelSlots.Length == 0) status.text = "暂无旅行回忆";
        }

        private void AddTravelLock(RectTransform row, int index)
        {
            if (!LovePlusTravelGallery.IsLocked(TravelTrip(index))) return;
            var graphic = Rect("Travel Protected", row, new Vector2(88.5f, -2), new Vector2(17, 18))
                .gameObject.AddComponent<LovePlusTravelLockGraphic>();
            graphic.color = new Color32(100, 104, 108, 255);
            graphic.raycastTarget = false;
        }

        private void SelectTravelTrip(int row)
        {
            if (CurrentPage != Page.TravelTrips || EntryListTransitionActive || (uint)row >= travelSlots.Length) return;
            selectedTravelTrip = row;
            SetListCursor(row);
            SelectListTitle(row);
            if (LovePlusTravelGallery.IsNew(TravelTrip(row)))
            {
                var slot = travelSlots[row];
                PersistTravelEdit(gallery => gallery.MarkRead(Girl, slot));
                newMarkers[row].SetActive(LovePlusTravelGallery.IsNew(TravelTrip(row)));
            }
            RefreshTravelTripSelection();
            playListSound?.Invoke(ListSelectSound);
        }

        private void RefreshTravelTripSelection()
        {
            var selected = selectedTravelTrip >= 0;
            confirm.transform.parent.gameObject.SetActive(selected);
            travelLock.gameObject.SetActive(selected && travelGallery.CanToggleLock(Girl, travelSlots[selectedTravelTrip]));
            if (selected) travelLock.Label.text = LovePlusTravelGallery.IsLocked(TravelTrip(selectedTravelTrip)) ? "解除" : "锁定";
        }

        private void ToggleTravelLock()
        {
            if (EntryListTransitionActive || selectedTravelTrip < 0) return;
            var slot = travelSlots[selectedTravelTrip];
            travelTripScroll = scroll.verticalNormalizedPosition;
            if (PersistTravelEdit(gallery => gallery.ToggleLock(Girl, slot))) Show(Page.TravelTrips, immediate: true);
        }

        private bool PersistTravelEdit(Action<LovePlusTravelGallery> edit)
        {
            var updated = new LovePlusTravelGallery(travelGallery.Archive.Copy(), travelGallery.UnlockedByFlags, travelGallery.CollectedFlags);
            edit(updated);
            try
            {
                saveTravelGallery(updated);
                travelGallery = updated;
                return true;
            }
            catch (Exception error) when (error is System.IO.IOException || error is UnauthorizedAccessException)
            {
                status.text = "旅行回忆保存失败，请重试。";
                Debug.LogWarning("LOVEPLUS_TRAVEL_GALLERY_SAVE_FAILED: " + error.Message);
                return false;
            }
        }

        private void ConfirmTravelTrip()
        {
            if (EntryListTransitionActive || selectedTravelTrip < 0) return;
            travelTripScroll = scroll.verticalNormalizedPosition;
            selectedTravelEvent = -1;
            travelEventScroll = 1;
            playListSound?.Invoke(ListConfirmSound);
            Show(Page.TravelEntries, enterEntryList: true);
        }

        private void BuildTravelEntries()
        {
            var trip = TravelTrip(selectedTravelTrip);
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            BuildSharedEntryList(trip.events.Length, index => LovePlusTravelGallery.EventTitle(Girl, trip, index, text),
                _ => false, SelectTravelEvent, ConfirmTravelEvent, selectedTravelEvent, travelEventScroll);
        }

        private void SelectTravelEvent(int index)
        {
            if (CurrentPage != Page.TravelEntries || EntryListTransitionActive) return;
            selectedTravelEvent = index;
            SetListCursor(index);
            SelectListTitle(index);
            confirm.transform.parent.gameObject.SetActive(true);
            playListSound?.Invoke(ListSelectSound);
        }

        private void ConfirmTravelEvent()
        {
            if (selectedTravelEvent < 0 || EntryListTransitionActive) return;
            travelEventScroll = scroll.verticalNormalizedPosition;
            BeginEntryListTransition(ListTransition.Confirm);
        }

        public void ResumeTravelListAfterPlayback(string notice = null)
        {
            selectedTravelEvent = -1;
            Show(Page.TravelEntries, immediate: true);
            BeginEntryListTransition(ListTransition.ReplayReturn);
            if (notice != null) status.text = notice;
        }
    }
}
