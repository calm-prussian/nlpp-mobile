using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusPersistentSession
    {
        /// <summary>Save completed RTM scheduled-action roots before releasing
        /// their restart checkpoint. On write failure the caller can restore
        /// every root, including shop inventory/wallet and selected action.</summary>
        public void SaveCompletedLoverAction() => SaveCompletedLoverScript(LoverScriptBoundary.Action);

        /// <summary>Publish one completed Home interrupt together with its
        /// rewards and Diary. A failed write retains the restart checkpoint.</summary>
        public void SaveCompletedLoverHomeInterrupt() => SaveCompletedLoverScript(LoverScriptBoundary.HomeInterrupt);

        public void SaveCompletedLoverHomeSecondary() => SaveCompletedLoverScript(LoverScriptBoundary.HomeSecondary);

        private enum LoverScriptBoundary { Action, HomeInterrupt, HomeSecondary }

        private void SaveCompletedLoverScript(LoverScriptBoundary kind)
        {
            if (!CanSave || scheduledEventCheckpoint == null || StoryMode.Phase != LovePlusStoryModePhase.LoverHome)
                throw new InvalidOperationException("RTM action has not completed its save boundary.");
            var baseline = LovePlusSaveCodec.Restore(scheduledEventCheckpoint);
            var entry = baseline.StoryMode.PendingFollowupEvent;
            var ownsCheckpoint = kind == LoverScriptBoundary.Action
                ? LovePlusStoryModeSession.IsLoverActionBoundary(baseline.StoryMode)
                : baseline.StoryMode.Phase == LovePlusStoryModePhase.ExecutingScenario &&
                    (kind == LoverScriptBoundary.HomeInterrupt
                        ? LovePlusStoryModeSession.IsLoverHomeInterruptEvent(entry)
                        : LovePlusStoryModeSession.IsLoverHomeSecondaryEvent(entry));
            if (!baseline.Progression.LoverMode.IsActive || !ownsCheckpoint)
                throw new InvalidOperationException("The checkpoint does not belong to this completed Lover script owner.");
            var document = CaptureSlotSave(Progression, ScenarioState,
                checked(Revision + 1), storyMode: StoryMode);
            // Save() intentionally serializes the pending checkpoint; here the
            // real VM has ENDed and we explicitly save its completed roots.
            store.SaveWithSharedBandSettings(slot, document, ScenarioState.SharedBandSettings);
            scheduledEventCheckpoint = null;
            RecordCommittedSave(document);
        }
    }
}
