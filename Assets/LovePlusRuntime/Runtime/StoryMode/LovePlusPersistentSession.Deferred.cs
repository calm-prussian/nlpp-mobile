using System;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusPersistentSession
    {
        public void SaveCompletedDeferredEvent(LovePlusLoverDeferredEventSession activity) =>
            PublishCompletedDeferredEventCore(activity, writeSave: true);

        public void PublishCompletedDeferredEvent(LovePlusLoverDeferredEventSession activity) =>
            PublishCompletedDeferredEventCore(activity, writeSave: false);

        private void PublishCompletedDeferredEventCore(LovePlusLoverDeferredEventSession activity, bool writeSave)
        {
            const string eventId = "lover-deferred-event";
            if (activity == null || !activity.IsComplete || activity.IsPublished || HasScheduledEventCheckpoint ||
                Progression.ActiveEventId != eventId || StoryMode.Phase != LovePlusStoryModePhase.LoverHome)
                throw new InvalidOperationException("Only the completed owning deferred activity may save.");
            var baseline = activity.Baseline;
            //Keep the source marker throughout storage. Closing it temporarily
            //only permits the same baseline comparison used by isolated dates.
            Progression.CompleteActiveEvent(false);
            try
            {
                var currentCommon = ScenarioState.SharedBandSettings?.Capture();
                var sourceCommon = baseline.scenario_state.shared_band_settings;
                if (Revision != baseline.revision ||
                    (currentCommon == null) != (sourceCommon == null) || currentCommon?.band != sourceCommon?.band ||
                    currentCommon?.pending_write != sourceCommon?.pending_write ||
                    JsonConvert.SerializeObject(Progression.CaptureSnapshot()) != JsonConvert.SerializeObject(baseline.progression) ||
                    JsonConvert.SerializeObject(ScenarioState.CaptureSnapshot()) != JsonConvert.SerializeObject(baseline.scenario_state) ||
                    JsonConvert.SerializeObject(StoryMode.CaptureSnapshot()) != JsonConvert.SerializeObject(baseline.story_mode))
                    throw new InvalidOperationException("The source save changed during the deferred activity.");
            }
            finally { Progression.BeginEvent(eventId); }
            var document = CaptureSlotSave(activity.Progression, activity.State,
                writeSave ? checked(Revision + 1) : Revision, storyMode: activity.Story);
            //Validate every restored owner before touching storage or live roots.
            var result = LovePlusSaveCodec.Restore(document);
            if (writeSave)
            {
                store.SaveWithSharedBandSettings(slot, document, activity.State.SharedBandSettings);
                result.ScenarioState.SharedBandSettings?.MarkSaved();
                RecordCommittedSave(document);
            }
            Progression = result.Progression; ScenarioState = result.ScenarioState; StoryMode = result.StoryMode;
            BindProcessRandom(restoreSnapshotState: true);
            activity.MarkPublished();
        }
    }
}
