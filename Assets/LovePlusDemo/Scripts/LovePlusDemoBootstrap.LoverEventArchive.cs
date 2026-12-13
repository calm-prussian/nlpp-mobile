using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverEventArchiveCapture scheduledEventArchive;

        private void ConfigureLoverEventArchive(NativeCommandRegistry commands)
        {
            DisposeLoverEventArchive();
            if (activePlayMode != DemoPlayMode.ScheduledEvent || !persistentSession.HasScheduledEventCheckpoint) return;
            var homeEvent = storyModeSession?.IsExecutingLoverHomeInterrupt == true;
            if (!homeEvent && storyModeSession?.IsExecutingLoverAction != true) return;
            var selected = persistentSession.StoryMode.PendingFollowupEvent;
            if (homeEvent ? !LovePlusLoverEventArchiveCapture.CanRecordHomeEvent(selected) :
                selected == null || selected.Subtype == 1 || LovePlusLoverDiaryDay.DiaryGroup(selected.Subtype) == 0) return;
            var diary = persistentSession.StoryMode.LoverDiary;
            var clock = homeEvent ? scheduledHomeScriptClock ?? throw new InvalidOperationException("Home event archive has no actual entry clock.")
                : storyModeSession.LoverActionTime.Value;
            if (diary?.Current == null || diary.Current.Date != clock.Date ||
                !diary.Current.TryGetArchiveOwners(out _, out _, out _))
            {
                Debug.LogWarning("LOVEPLUS_ORDINARY_ARCHIVE_UNAVAILABLE: old daily archive owners are absent.");
                return;
            }
            var observedClock = scheduledRecordObservedClock ?? throw new InvalidOperationException("Event archive has no actual Home recording observation.");
            var context = LovePlusLoverDiaryContextSnapshot.Capture(persistentSession.StoryMode.Profile,
                persistentSession.Progression, scenarioDriver.Runtime.GameState);
            if (homeEvent)
            {
                scheduledEventArchive = LovePlusLoverEventArchiveCapture.BeginHomeEvent(scenarioDriver.Runtime, commands,
                    diary, clock, observedClock, selected, context, fashionPresentation.CaptureVisibleCoordinateAppearance,
                    () => unchecked((uint)backgroundPresentation.NativeLightingEnvironment));
                return;
            }
            var day = storyModeSession.LoverCurrentDay;
            scheduledEventArchive = new LovePlusLoverEventArchiveCapture(scenarioDriver.Runtime, commands,
                diary, clock, selected.Token, selected.Subtype,
                context, day.Plan.CaptureSnapshot(), day.Plan.ActiveSlot,
                fashionPresentation.CaptureVisibleCoordinateAppearance,
                () => unchecked((uint)backgroundPresentation.NativeLightingEnvironment), observedClock);
        }

        private LovePlusLoverDiaryArchive CompleteLoverEventArchive()
        {
            if (scheduledEventArchive == null) return null;
            var diary = scheduledEventArchive.Complete(scenarioDriver.Runtime);
            if (diary == null) Debug.LogWarning("LOVEPLUS_ORDINARY_ARCHIVE_UNAVAILABLE: " + scheduledEventArchive.UnavailableReason);
            return diary;
        }

        private void DisposeLoverEventArchive()
        {
            scheduledEventArchive?.Dispose(); scheduledEventArchive = null;
        }
    }
}
