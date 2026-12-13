using System;
using System.Threading.Tasks;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusPersistentSession
    {
        /// <summary>The host freezes Home input/clock/SD until CompleteIdleHomeSave, on its main thread.</summary>
        public sealed class PendingHomeSave
        {
            internal LovePlusPersistentSession Owner;
            internal LovePlusSharedBandSettingsSnapshot Band;
            internal ScenarioGameState State;
            internal long Revision;
            internal LovePlusCapsuleHomeGallery.SaveSnapshot Gallery;
            public Task<LovePlusSaveDocument> Write { get; internal set; }
        }
        private PendingHomeSave pendingHomeSave;

        public PendingHomeSave BeginIdleHomeSave(LovePlusCapsuleHomeGallery gallery = null, bool returnToTitle = false)
        {
            if (!CanSave || scheduledEventCheckpoint != null || skipHomeSave != null ||
                StoryMode.Phase != LovePlusStoryModePhase.LoverHome)
                throw new InvalidOperationException("Background Home save requires an idle committed Home.");
            ApplyPasswordRewards();
            var document = CaptureSlotSave(Progression, ScenarioState, checked(Revision + 1), storyMode: StoryMode);
            if (returnToTitle && document.story_session_recovery != null)
                document.story_session_recovery = document.story_session_recovery.Saved(
                    document.story_session_recovery.LastGameplaySaveUtc, unfinished: false);
            var band = ScenarioState.SharedBandSettings?.Capture();
            var detachedBand = LovePlusSharedBandSettings.Restore(band);
            var pending = new PendingHomeSave { Owner = this, State = ScenarioState, Revision = Revision, Band = band, Gallery = gallery?.FreezeForCommonSave() };
            pendingHomeSave = pending;
            // Only private DTOs and a detached Band owner enter the worker.
            // Existing validation, primary/backup checks and rollback remain intact.
            pending.Write = Task.Run(() =>
            {
                if (pending.Gallery == null) store.SaveWithSharedBandSettings(slot, document, detachedBand);
                else store.WriteFrozenCapsuleHome(slot, document, detachedBand, pending.Gallery, true);
                return document;
            });
            return pending;
        }

        public LovePlusSaveDocument CompleteIdleHomeSave(PendingHomeSave pending)
        {
            if (pending == null || !ReferenceEquals(pendingHomeSave, pending) || !ReferenceEquals(pending.Owner, this))
                throw new InvalidOperationException("Home save belongs to a different or retired operation.");
            if (!pending.Write.IsCompleted) throw new InvalidOperationException("Home save is still being written.");
            try
            {
                var document = pending.Write.GetAwaiter().GetResult();
                if (!ReferenceEquals(ScenarioState, pending.State) || Revision != pending.Revision)
                    throw new InvalidOperationException("Home owner changed while its save was pending.");
                var currentBand = ScenarioState.SharedBandSettings?.Capture();
                if (pending.Band?.pending_write == true && currentBand?.band == pending.Band.band)
                    ScenarioState.SharedBandSettings.MarkSaved();
                pending.Gallery?.Owner.MarkSaved(pending.Gallery);
                RecordCommittedSave(document);
                return document;
            }
            finally { pendingHomeSave = null; }
        }
    }
}
