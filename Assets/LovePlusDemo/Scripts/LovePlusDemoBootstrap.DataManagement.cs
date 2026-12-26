using System;
using System.Threading.Tasks;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusDataManagementUi dataManagementUi;

        private void ShowDataManagement()
        {
            if (TryTitleSettingsTransition(ShowDataManagement)) return;
            StopOriginalScenario();
            SetPrimaryPanelsInactiveCore(true, preserveTitlePresentation: true);
            EnsureTitleStoryBackground();
            backgroundPresentation.SetBackgroundVisible(false);
            fullBleedBackdrop.SetActive(false);
            characterRoot.SetActive(false);
            if (dataManagementUi == null)
            {
                var root = CreateRectObject("Data Management", titleRoot.transform);
                Stretch((RectTransform)root.transform);
                dataManagementUi = root.AddComponent<LovePlusDataManagementUi>();
                dataManagementUi.Initialize(uiFont,
                    index => saveStore.TryLoad(SaveSlotName(index), out var document) ? document : null,
                    DeleteManagedSave, () => NavigateTitleSettings(ShowTitleMenu, returningToMainMenu: true),
                    saveStore, SaveSlotName, index =>
                    {
                        InvalidateTitleSaveSummaries(index);
                        PublishImportedTravelGallery(index);
                        specialGalleryProgress = null;
                        InvalidateRoomWallpaper();
                        SyncEventGalleryProgress(includeOtherSlots: true);
                        var importedSlot = SaveSlotName(index);
                        if (persistentSession != null &&
                            (persistentSession.SlotName == importedSlot ||
                             persistentSession.SlotName == "title-preview-empty"))
                        {
                            var previewSlot = persistentSession.SlotName == importedSlot
                                ? importedSlot
                                : saveStore.ResolveTitlePreviewSlot(importedSlot) ?? importedSlot;
                            persistentSession = new LovePlusPersistentSession(
                                saveStore, previewSlot, localNowProvider: () => LoverDeviceNow);
                            if (persistentSession.TryLoad())
                            {
                                ObserveLoadedLoginDate();
                            }
                            ResetActiveManagedSaveSession();
                            RefreshPersistentUi();
                        }
                    });
                dataManagementUi.TryTitlePageTransition = TryTitleSettingsTransition;
                dataManagementUi.PlaySoundEffect = PlayUiSoundEffect;
                dataManagementUi.DeleteSlotAsync = DeleteManagedSaveAsync;
                dataManagementUi.DeleteGalleryData = DeleteManagedCommonGalleryData;
            }
            dataManagementUi.ShowHome();
            RefreshScenarioDebugPanel();
        }

        private void DeleteManagedCommonGalleryData()
        {
            saveStore.DeleteCommonGalleryData();
            eventGalleryProgress = null;
            dreamGalleryProgress = null;
            specialGalleryProgress = null;
            InvalidateRoomWallpaper();
            RefreshPersistentUi();
            Debug.Log("LOVEPLUS_GALLERY_DATA_DELETED");
        }

        private void PublishImportedTravelGallery(int index)
        {
            try
            {
                if (!saveStore.TryLoad(SaveSlotName(index), out var imported)) return;
                var source = imported.story_mode?.lover_travel;
                if (source == null) return;
                var gallery = saveStore.LoadTravelGallery().Merge(source);
                saveStore.SaveTravelGallery(gallery);
            }
            catch (Exception error) when (error is System.IO.IOException || error is UnauthorizedAccessException || error is FormatException)
            {
                Debug.LogWarning("LOVEPLUS_TRAVEL_GALLERY_IMPORT_FAILED: " + error.Message);
            }
        }

        private void DeleteManagedSave(int index)
        {
            if (index < 0 || index >= LovePlusJsonSaveStore.StorySlotCount) throw new ArgumentOutOfRangeException(nameof(index));
            var slot = SaveSlotName(index);
            if (persistentSession.SlotName == slot)
            {
                persistentSession.DeleteSave();
                ResetActiveManagedSaveSession();
            }
            else saveStore.Delete(slot);
            FinalizeDeletedManagedSave(index, slot);
        }

        private async Task DeleteManagedSaveAsync(int index)
        {
            if (index < 0 || index >= LovePlusJsonSaveStore.StorySlotCount) throw new ArgumentOutOfRangeException(nameof(index));
            var slot = SaveSlotName(index);
            var store = saveStore;
            await Task.Run(() => store.Delete(slot));
            if (this == null) return;
            if (persistentSession.SlotName == slot)
            {
                persistentSession.ResetInMemoryAfterDeletedSaveFiles();
                ResetActiveManagedSaveSession();
            }
            FinalizeDeletedManagedSave(index, slot);
        }

        private void ResetActiveManagedSaveSession()
        {
            friendModeDebugTracker.Reset();
            fashionPresentation?.ResetAllCharacters();
            RecreateStoryModeSession();
            activeOpeningProfile = persistentSession.Progression.OpeningProfile;
            RefreshDialogueTextResolver();
        }

        private void FinalizeDeletedManagedSave(int index, string slot)
        {
            InvalidateRoomWallpaper();
            InvalidateTitleSaveSummaries(index);
            RefreshPersistentUi();
            Debug.Log("LOVEPLUS_GAME_SAVE_DELETED: " + slot);
        }
    }
}
