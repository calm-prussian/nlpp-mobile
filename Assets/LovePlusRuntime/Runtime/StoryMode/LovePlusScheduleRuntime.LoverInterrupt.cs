using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusStoryModeSession
    {
        public bool IsExecutingLoverHomeInterrupt => progression.LoverMode.IsActive &&
            StoryMode.Phase == LovePlusStoryModePhase.ExecutingScenario &&
            IsLoverHomeInterruptEvent(StoryMode.PendingFollowupEvent);

        public static bool IsLoverHomeInterruptEvent(LovePlusEventState descriptor) =>
            (descriptor?.Type == 4 || descriptor?.Type == 5) && descriptor.Token != 0;

        public static bool IsMandatoryTutorialEvent(LovePlusEventState descriptor) =>
            descriptor?.Type == 5 && descriptor.Subtype == 27 &&
            descriptor.Token == LovePlusLoverHomeInterruptResolver.TutorialToken;

        public LovePlusEventState TryBeginLoverWakeupSoon(DateTime now,
            Func<ScenarioGameState, LovePlusLoverScheduleEvent> resolve)
        {
            if (IsExecutingLoverHomeInterrupt) return StoryMode.PendingFollowupEvent.Copy();
            RequireLoverHomeBoundary();
            var sleep = progression.LoverMode.CurrentSleep;
            if (sleep != null && !sleep.IsComplete) return null;
            if (LovePlusFriendTimeFlags.IsClockFrozen(scenarioState)) return null;
            if (resolve == null) throw new ArgumentNullException(nameof(resolve));
            var staged = ScenarioGameState.FromSnapshot(scenarioState.CaptureSnapshot());
            var selected = resolve(staged);
            if (selected != null && (selected.Type != 4 || selected.Token == 0))
                throw new InvalidOperationException("Wakeup-soon picker returned another task owner.");
            scenarioState.RestoreSnapshot(staged.CaptureSnapshot());
            if (selected == null) return null;
            StoryMode.EnterLoverHome();
            var descriptor = new LovePlusEventState(selected.Type, selected.Subtype, selected.Token, progression.LoverMode.GirlId);
            StoryMode.BeginLoverScriptEvent(descriptor);
            return descriptor;
        }

        public LovePlusEventState TryBeginMandatoryLoverTutorial(DateTime now)
        {
            if (IsExecutingLoverHomeInterrupt) return StoryMode.PendingFollowupEvent.Copy();
            RequireLoverHomeBoundary();
            var sleep = progression.LoverMode.CurrentSleep;
            if (sleep != null && !sleep.IsComplete) return null;
            if (!LovePlusLoverHomeInterruptResolver.TryResolveMandatoryTutorial(scenarioState,
                progression.LoverMode.GirlId, now, 0x38, StoryMode.PendingFollowupEvent?.Type ?? 0,
                out var selected)) return null;
            StoryMode.EnterLoverHome();
            var descriptor = new LovePlusEventState(selected.Type, selected.Subtype, selected.Token,
                progression.LoverMode.GirlId);
            StoryMode.BeginLoverScriptEvent(descriptor);
            return descriptor;
        }

        public LovePlusEventState TryBeginLoverHomeInterrupt(DateTime now,
            Func<ScenarioGameState, LovePlusLoverScheduleEvent> resolve)
        {
            if (IsExecutingLoverHomeInterrupt) return StoryMode.PendingFollowupEvent.Copy();
            RequireLoverHomeBoundary();
            var sleep = progression.LoverMode.CurrentSleep;
            if (sleep != null && !sleep.IsComplete) return null;
            if (LovePlusFriendTimeFlags.IsClockFrozen(scenarioState)) return null;
            if (resolve == null) throw new ArgumentNullException(nameof(resolve));
            var staged = ScenarioGameState.FromSnapshot(scenarioState.CaptureSnapshot());
            var selected = resolve(staged);
            if (selected != null && (selected.Type != 5 || selected.Token == 0))
                throw new InvalidOperationException("RTC picker returned another task owner.");
            //Publish rule writes and RNG only after complete successful selection.
            scenarioState.RestoreSnapshot(staged.CaptureSnapshot());
            if (selected == null) return null;
            StoryMode.EnterLoverHome();
            var descriptor = new LovePlusEventState(selected.Type, selected.Subtype, selected.Token, progression.LoverMode.GirlId);
            StoryMode.BeginLoverScriptEvent(descriptor);
            return descriptor;
        }

        private bool TryCompleteLoverHomeInterrupt()
        {
            if (!IsExecutingLoverHomeInterrupt) return false;
            if (IsMandatoryTutorialEvent(StoryMode.PendingFollowupEvent) &&
                scenarioState.ReadBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag) == 0)
                throw new InvalidOperationException("The original tutorial did not publish its start flag.");
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(StoryMode.PendingFollowupEvent, scenarioState);
            StoryMode.CompleteLoverScriptEvent();
            return true;
        }
    }
}
