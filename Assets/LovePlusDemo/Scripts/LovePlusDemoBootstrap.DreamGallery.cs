using System;
using System.Collections;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusDreamGalleryPlayback dreamGalleryPlayback;
        private Coroutine dreamResourceCleanup;
        private bool IsDreamGalleryPlaying => dreamGalleryPlayback != null && dreamGalleryPlayback.IsPlaying;

        private void PlayDreamGalleryEntry(LovePlusDreamGalleryEntry entry)
        {
            if (entry == null || IsDreamGalleryPlaying ||
                (!eventGalleryUi.AllContentAvailable && !dreamGalleryProgress.IsUnlocked(entry))) return;
            if (!LovePlusDreamGalleryPlayback.Supports(entry))
            {
                eventGalleryUi.ShowError("此梦境无法播放，请检查梦境资源。");
                return;
            }
            try
            {
                if (!EnsureScriptBankCatalogLoaded())
                    throw new InvalidOperationException("Scenario content is not available.");
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scriptBankScan, scriptBankCatalog, entry.Token);
                StopOriginalScenario();
                SetPrimaryPanelsInactive();
                characterRoot.SetActive(false);
                fullBleedBackdrop.SetActive(false);
                backgroundPresentation.SetBackgroundVisible(false);
                eventGalleryUi.Hide();
                var root = CreateRectObject("Dream Gallery Playback", canvas.transform);
                Stretch((RectTransform)root.transform);
                dreamGalleryPlayback = root.AddComponent<LovePlusDreamGalleryPlayback>();
                dreamGalleryPlayback.BindMicrophoneService(EnsureMicrophoneService());
                dreamGalleryPlayback.Play(entry, loaded, uiFont, audioPresentation.Document,
                    scenarioPresentation.VoiceResolver, gameSettings,
                    () =>
                    {
                        if (dreamGalleryProgress.MarkRead(entry))
                        {
                            try { dreamGalleryProgress.Save(); }
                            catch (Exception exception)
                            {
                                Debug.LogWarning("LOVEPLUS_DREAM_GALLERY_PROGRESS_SAVE_FAILED: " + exception.Message);
                            }
                        }
                    }, ReturnFromDreamGallery, callingProfile: ReadGalleryPlayerProfile());
                Debug.Log("LOVEPLUS_DREAM_GALLERY_PLAY: " + entry.Id);
            }
            catch (Exception exception)
            {
                StopDreamGalleryPlayback();
                EnsureTitleStoryBackground();
                eventGalleryUi.ResumeDreamGrid();
                eventGalleryUi.ShowError("梦境无法播放，请检查资源后重试。");
                Debug.LogError("LOVEPLUS_DREAM_GALLERY_PLAY_FAILED: " + exception);
            }
        }

        private void ReturnFromDreamGallery(string failure)
        {
            StopDreamGalleryPlayback();
            EnsureTitleStoryBackground();
            eventGalleryUi.ResumeDreamGrid();
            if (!string.IsNullOrEmpty(failure))
            {
                eventGalleryUi.ShowError("梦境播放失败，请重试。");
                Debug.LogError("LOVEPLUS_DREAM_GALLERY_FAULT: " + failure);
            }
            else Debug.Log("LOVEPLUS_DREAM_GALLERY_RETURNED");
        }

        private void StopDreamGalleryPlayback()
        {
            if (dreamGalleryPlayback == null) return;
            var previous = dreamGalleryPlayback;
            dreamGalleryPlayback = null;
            previous.StopWithoutCallback();
            Destroy(previous.gameObject);
            if (dreamResourceCleanup == null && isActiveAndEnabled)
                dreamResourceCleanup = StartCoroutine(ReleaseDreamResources());
        }

        private IEnumerator ReleaseDreamResources()
        {
            // Destroy releases native UI/audio references at the end of frame.
            // Shared Resources are borrowed; unload only those no longer used.
            yield return null;
            yield return Resources.UnloadUnusedAssets();
            dreamResourceCleanup = null;
        }
    }
}
