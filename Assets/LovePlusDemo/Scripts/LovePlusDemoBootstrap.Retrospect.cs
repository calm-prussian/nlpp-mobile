using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private bool selectedSaveRetrospect;
        private Button saveSelectModeButton;

        private void ChangeSavePlayMode()
        {
            if (!SaveSlotInputReady || !SelectedSaveHasLover() || SaveSlotModeLocked()) return;
            PlayUiSoundEffect(0x01000328u);
            saveSelectNativeUi.SwitchMode(()=> {
                selectedSaveRetrospect=!selectedSaveRetrospect;
                saveSelectNativeUi.SetLabel(selectedSaveRetrospect);
                RefreshSaveSelect();
            });
            RefreshSavePlayMode();
        }

        private bool SaveSlotModeLocked()
        {
            var summary = FileSelectSummary(selectedSaveSlot);
            return summary.has_data && summary.retrospect_locked;
        }

        private void RefreshSavePlayMode()
        {
            if (saveSelectModeButton == null) return;
            var lover=SelectedSaveHasLover();
            saveSelectModeButton.gameObject.SetActive(lover);
            saveSelectModeButton.interactable=saveSlotLoadCoroutine==null && saveSlotTransition>=1f && !saveSelectNativeUi.Busy && !SaveSlotModeLocked();
            var icon=(LovePlusFileSelectModeButton)saveSelectModeButton;
            icon.Locked=SaveSlotModeLocked();icon.Retrospect=selectedSaveRetrospect;icon.RefreshIcon();
        }

        private bool TrySelectSavedPlayMode()
        {
            try
            {
                persistentSession.SelectSavedPlayMode(selectedSaveRetrospect, LoverLocalNow);
                return true;
            }
            catch (Exception error)
            {
                CreateSaveSelectScreen();
                saveInformationPanel.Clear();
                saveSlotInformationText.gameObject.SetActive(true);
                saveSlotInformationText.text = "暂时无法进入所选模式。\n可切换模式重试，原存档已保留。";
                Debug.LogWarning("LOVEPLUS_FILE_SELECT_MODE: " + error);
                return false;
            }
        }

        private bool retrospectReturnSavePending;

        private bool TryCompleteRetrospectReturn()
        {
            if (retrospectReturnSavePending)
            {
                if (TrySaveRetrospectReturnToTitle())
                {
                    retrospectReturnSavePending = false;
                    ShowTitle();
                }
                else
                {
                    ShowStoryModeFailure("回想已结束，保存返回标题失败。请重试。");
                }
                return true;
            }
            if (persistentSession?.Progression?.IsRetrospectActive != true) return false;
            var committed = false;
            try
            {
                persistentSession.CompleteRetrospectAfterEnding();
                committed = true;
                RecreateStoryModeSession();
                activeOpeningProfile = persistentSession.Progression.OpeningProfile;
                RefreshDialogueTextResolver();
                //4ba848 -> task66 (RetrospectMode Save, 4ca058..4ca080) saves
                //directly without a confirmation prompt and sets next task 5 (Title).
                if (TrySaveRetrospectReturnToTitle())
                {
                    ShowTitle();
                }
                else
                {
                    retrospectReturnSavePending = true;
                    ShowStoryModeFailure("回想已结束，保存返回标题失败。请重试。");
                }
            }
            catch (Exception exception)
            {
                if (committed) retrospectReturnSavePending = true;
                ShowStoryModeFailure((committed ? "回想已结束，保存返回标题失败。请重试。" : "回想已结束，暂时无法完成结算。请重试。") + "\n" + exception.Message);
                Debug.LogWarning("LOVEPLUS_RETROSPECT_RETURN: " + exception);
            }
            return true;
        }

        private bool TrySaveRetrospectReturnToTitle()
        {
            if (IsMyroomDebugTest) return true;
            if (profilePreviewOnly || !persistentSession.CanSave) return false;
            try
            {
                ObserveFriendModeDebugBoundary(
                    LovePlusFriendModeDebugWriteSource.HostWrite("retrospect-ending-save-and-return"));
                var document = persistentSession.SaveAndEndStorySession(() => persistentSession.Save());
                loverHomeSaveNeedsRetry = false;
                InvalidateTitleSaveSummaries();
                if (!persistentSession.HasScheduledEventCheckpoint)
                    TrySyncEventGalleryProgress();
                Debug.Log(
                    $"LOVEPLUS_MOBILE_SAVE_WRITTEN: reason=retrospect-ending-save-and-return, revision={document.revision}, " +
                    $"savedAt={document.saved_at_utc}");
                RefreshPersistentUi();
                return true;
            }
            catch (Exception exception)
            {
                loverHomeSaveNeedsRetry = true;
                Debug.LogError($"LOVEPLUS_MOBILE_SAVE_FAILED: reason=retrospect-ending-save-and-return, error={exception.Message}");
                return false;
            }
        }
    }
}
