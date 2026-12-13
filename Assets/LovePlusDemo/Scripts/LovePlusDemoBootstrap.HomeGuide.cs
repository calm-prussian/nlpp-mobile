using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        // MainMenuWallpaper (4e8768), pane/mode table at 7c3728. Help
        // group 0 starts at text index 6. The original resume state opens
        // the selected destination after the acknowledgement closes.
        private const int FriendScheduleHelp = 7;
        private const int FriendMyDataHelp = 8;
        private const int FriendMailHelp = 9;
        private const int FriendSleepHelp = 10;
        private const int FriendSettingsHelp = 11;
        private const int FriendSaveHelp = 12;
        private const int LoverScheduleHelp = 22;
        private const int LoverMailHelp = 24;
        private const int LoverTelephoneHelp = 25;
        private const int LoverYouthHelp = 38;

        private LovePlusFirstTutorialDialog youthTutorial;
        private LovePlusFirstTutorialDialog friendIntroductionTutorial;
        private RectTransform roomHelp;
        private bool IsHomeGuideVisible => youthTutorial?.IsVisible == true ||
            friendIntroductionTutorial?.IsVisible == true ||
            (roomHelp != null && roomHelp.gameObject.activeInHierarchy);

        private void ShowFriendIntroductionTutorial()
        {
            friendIntroductionTutorial?.Dispose();
            friendIntroductionTutorial = LovePlusFirstTutorialDialog.ShowFriendIntroduction(
                roomRoot.transform, uiFont, persistentSession, PlayUiSoundEffect);
        }

        private bool TryShowYouthTutorial()
        {
            if (IsHomeGuideVisible) return true;
            CloseHomeGuide();
            youthTutorial = LovePlusFirstTutorialDialog.ShowYouth(
                loverHomeRoot.transform, uiFont, persistentSession, PlayUiSoundEffect);
            // Original MainMenuWallpaper returns to Home after this guide;
            // a new tap selects the still-available episode.
            return youthTutorial != null;
        }

        private void ShowRoomHelpOrContinue(GameObject owner, int? index, Action onContinue)
        {
            if (IsHomeGuideVisible) return;
            var slot = persistentSession;
            CloseHomeGuide();
            if (index.HasValue)
                roomHelp = TryShowGuideHelp(owner, slot, index.Value, "Room Help", () =>
                {
                    roomHelp = null;
                    if (ReferenceEquals(persistentSession, slot)) onContinue();
                });
            if (roomHelp == null) onContinue();
        }

        private RectTransform TryShowGuideHelp(GameObject owner, LovePlusPersistentSession slot, int index,
            string name, Action closed = null)
        {
            var everyTime = gameSettings?.ShowHelpEveryTime ?? LovePlusGameSettingsState.DefaultHelpEveryTime;
            if (slot == null || (!everyTime && slot.Guide?.HasSeenHelp(index) == true)) return null;

            var message = LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(0x1902, index);
            var overlay = LovePlusInformationDialog.CreateModalLayer(owner.transform, name);
            var dialog = LovePlusInformationDialog.Create(overlay, uiFont, name + " " + index, Vector2.zero, "H E L P");
            dialog.ConfigureSysPopupSounds(PlayUiSoundEffect);
            if (!everyTime) slot.MarkHelpSeen(index);
            dialog.ShowAcknowledgement(message, () =>
            {
                if (overlay == null || !overlay.gameObject.activeInHierarchy) return;
                CloseGuideHelp(overlay);
                closed?.Invoke();
            });
            return overlay;
        }

        private void CloseHomeGuide()
        {
            youthTutorial?.Dispose();
            youthTutorial = null;
            friendIntroductionTutorial?.Dispose();
            friendIntroductionTutorial = null;
            CloseGuideHelp(roomHelp);
            roomHelp = null;
        }

        private static void CloseGuideHelp(RectTransform overlay)
        {
            if (overlay == null) return;
            overlay.gameObject.SetActive(false);
            LovePlusOriginalLayoutUi.DisposeObject(overlay.gameObject);
        }
    }
}
