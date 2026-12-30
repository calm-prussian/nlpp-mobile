using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusPersistentSession loverHomeMenuOwner;
        private ScenarioGameState loverHomeMenuState;
        private long loverHomeMenuRevision;
        private long loverHomeMenuClockMinute;
        private bool loverHomeSaveNeedsRetry;

        private void RememberLoverHomeMenu()
        {
            loverHomeMenuOwner = persistentSession;
            loverHomeMenuState = persistentSession.ScenarioState;
            loverHomeMenuRevision = persistentSession.Revision;
            loverHomeMenuClockMinute = storyModeSession.LoverCurrentDay?.ObservedAt is DateTime observed
                ? observed.Ticks / TimeSpan.TicksPerMinute : long.MinValue;
        }

        // Child-menu browsing is still the same idle Home session. Committed
        // business actions already save at their own authoritative boundary.
        private void ReturnToLoverHome()
        {
            FlushPendingBrowsingFlagsIfNeeded("return-to-lover-home");
            var now = LoverLocalNow;
            var resume = CanResumeLoverHomeMenu(now);
            loverHomeMenuOwner = null;
            loverHomeMenuState = null;
            if (!resume) { ShowLoverHome(); return; }
            SetPrimaryPanelsInactive();
            EnsureLoverRoomShell();
            roomMenuTransition.Reset();
            characterRoot.SetActive(false);
            fullBleedBackdrop.SetActive(true);
            loverHomeRoot.SetActive(true);
            // Clear the old gate as well when scripts are hot-reloaded.
            var input = loverHomeRoot.GetComponent<CanvasGroup>();
            if (input != null) input.interactable = true;
            RefreshLoverHomeCurrentAction(now);
            RefreshLoverHomePresentation(resumeFromBrowsing: true);
            itemSpritePresenter?.SetSurfaceVisible(true);
            EnsureLoverHomeSd();
        }

        private bool CanResumeLoverHomeMenu(DateTime now)
        {
            if (IsSkipHome || loverHomeRoot == null || IsMyroomDebugTest || profilePreviewOnly ||
                dateTravelDebugOriginal != null || persistentSession?.CanSave != true ||
                persistentSession.HasScheduledEventCheckpoint || !loverHomeNativeActionsAvailable ||
                persistentSession.ScenarioState.ReadU8Flag(0x0400083b) != 0 ||
                !ReferenceEquals(loverHomeMenuOwner, persistentSession) ||
                !ReferenceEquals(loverHomeMenuState, persistentSession.ScenarioState) ||
                loverHomeMenuRevision != persistentSession.Revision ||
                storyModeSession?.StoryMode.Phase != LovePlusStoryModePhase.LoverHome ||
                loverHomeSaveNeedsRetry) return false;
            var sleep = persistentSession.Progression.LoverMode.CurrentSleep;
            if (sleep != null && !sleep.IsComplete) return false;
            // Time or business changes need full catch-up/automatic events.
            // Unchanged browsing must not draw/save another interrupt attempt.
            return storyModeSession.LoverCurrentDay?.ObservedAt is DateTime observed &&
                loverHomeMenuClockMinute == observed.Ticks / TimeSpan.TicksPerMinute &&
                now >= observed && now.Ticks / TimeSpan.TicksPerMinute == observed.Ticks / TimeSpan.TicksPerMinute;
        }
    }
}
