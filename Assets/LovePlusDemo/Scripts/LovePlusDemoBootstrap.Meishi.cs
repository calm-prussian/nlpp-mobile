using System.IO;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusMeishiStore meishiStore;
        private LovePlusMeishiUi meishiUi;

        private LovePlusMeishiStore EnsureMeishiStore() =>
            meishiStore ??= new LovePlusMeishiStore(Application.persistentDataPath);

        internal void ShowCommunicationHome(string statusMessage = null)
        {
            StopOriginalScenario();
            instructionDebugPage?.Hide();
            titlePresentation?.Hide();
            characterRoot.SetActive(false);
            backgroundPresentation?.SetBackgroundVisible(false);
            fullBleedBackdrop.SetActive(true);

            var store = EnsureMeishiStore();
            SyncMeishiAchievementsAcrossSaves();
            if (meishiUi == null)
            {
                meishiUi = LovePlusMeishiUi.Create(
                    safeAreaRoot,
                    uiFont,
                    store,
                    saveStore ?? new LovePlusJsonSaveStore(Path.Combine(Application.persistentDataPath, "saves")),
                    ResolvePhotoAlbumForSlot,
                    SyncMeishiAchievementsAcrossSaves,
                    ShowTitle);
            }
            meishiUi.ShowHub(statusMessage);
        }

        private LovePlusPhotoAlbum ResolvePhotoAlbumForSlot(string slotId)
        {
            var gallerySaveRoot = Path.Combine(Application.persistentDataPath, "saves");
            var sharedLegacy = Path.Combine(Application.persistentDataPath, "photographs");
            var slotPhotos = Path.Combine(sharedLegacy, slotId);
            var imported3dsDir = Path.Combine(gallerySaveRoot, slotId + ".3ds");
            var imported3dsPhotos = Path.Combine(imported3dsDir, "photographs");
            var is3dsImported = Directory.Exists(imported3dsDir);
            return LovePlusPhotoAlbum.ForSlot(
                slotPhotos,
                is3dsImported ? imported3dsPhotos : null,
                !is3dsImported ? sharedLegacy : null,
                null);
        }

        private void SyncMeishiAchievementsAcrossSaves()
        {
            var mStore = EnsureMeishiStore();
            if (persistentSession?.ScenarioState != null)
                mStore.SyncSpecialItems(persistentSession.ScenarioState);

            var jsonStore = saveStore;
            if (jsonStore == null) return;
            for (var i = 1; i <= LovePlusJsonSaveStore.StorySlotCount; i++)
            {
                var slot = $"save{i:00}";
                if (!jsonStore.TryLoad(slot, out var doc) || doc == null)
                    continue;
                try
                {
                    var restored = LovePlusSaveCodec.Restore(doc);
                    var granted = mStore.SyncSpecialItems(restored.ScenarioState);
                    if (granted.Length > 0)
                    {
                        var updated = LovePlusSaveCodec.Capture(
                            restored.Progression,
                            restored.ScenarioState,
                            doc.revision + 1,
                            storyMode: restored.StoryMode);
                        jsonStore.Save(slot, updated);
                    }
                }
                catch
                {
                    // Never block UI if an individual slot cannot be updated.
                }
            }
        }
    }
}
