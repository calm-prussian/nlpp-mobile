using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusStoryModeSession
    {
        public static bool IsLoverHomeSecondaryEvent(LovePlusEventState entry) =>
            entry != null && ((entry.Type==2 && entry.Subtype==0x2c) ||
                (entry.Type==8 && entry.Subtype==0x2f &&
                    (entry.Token==0x14006c03b6000000ul || entry.Token==0x0b006c03b6000000ul)));

        public bool IsExecutingLoverHomeSecondary => StoryMode.Phase == LovePlusStoryModePhase.ExecutingScenario &&
            progression.LoverMode.IsActive && IsLoverHomeSecondaryEvent(StoryMode.PendingFollowupEvent);

        public void BeginLoverHomeSecondary(LovePlusEventState selected)
        {
            if (StoryMode.Phase==LovePlusStoryModePhase.ExecutingScenario &&
                IsLoverHomeSecondaryEvent(StoryMode.PendingFollowupEvent) && selected!=null &&
                StoryMode.PendingFollowupEvent.Type==selected.Type && StoryMode.PendingFollowupEvent.Subtype==selected.Subtype &&
                StoryMode.PendingFollowupEvent.Token==selected.Token) return; //Retry a failed checkpoint save without selecting again.
            RequireLoverHomeBoundary();
            if (!IsLoverHomeSecondaryEvent(selected) || selected.Token==0)
                throw new ArgumentException("Not an original Lover Home secondary event.",nameof(selected));
            StoryMode.EnterLoverHome();
            StoryMode.BeginLoverScriptEvent(selected.Copy());
        }

        private bool TryCompleteLoverHomeSecondary()
        {
            if (!progression.LoverMode.IsActive || !IsLoverHomeSecondaryEvent(StoryMode.PendingFollowupEvent)) return false;
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(StoryMode.PendingFollowupEvent,scenarioState);
            StoryMode.CompleteLoverScriptEvent();
            return true;
        }
    }
}
