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
            return BeginIdleBoundarySaveCore(gallery, returnToTitle);
        }

        /// <summary>Offloads manual Room / Retrospect / Friend boundary JSON serialization,
        /// checksum validation, backup rotation and flash writes to the store's FIFO worker
        /// while keeping the modal progress spinner rotating smoothly on the Unity thread.</summary>
        public PendingHomeSave BeginIdleBoundarySave(bool returnToTitle = false)
        {
            if (!CanSave || scheduledEventCheckpoint != null || skipHomeSave != null)
                throw new InvalidOperationException("Background boundary save requires an idle committed save boundary.");
            return BeginIdleBoundarySaveCore(gallery: null, returnToTitle);
        }

        private PendingHomeSave BeginIdleBoundarySaveCore(LovePlusCapsuleHomeGallery gallery, bool returnToTitle)
        {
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
            pending.Write = store.EnqueueBackgroundWrite(() =>
            {
                if (pending.Gallery == null) store.SaveWithSharedBandSettings(slot, document, detachedBand);
                else store.WriteFrozenCapsuleHome(slot, document, detachedBand, pending.Gallery, true);
                return document;
            });
            return pending;
        }

        /// <summary>Captures a lightweight in-memory DTO snapshot on the Unity main thread and
        /// serializes/flushes it sequentially on the store's background write queue so lightweight
        /// browsing mutations (mail read/poll/reply, ToDo viewed, map NEW cleared) never stall UI frames.</summary>
        public bool TrySaveInBackground(Action<Exception> onError = null)
        {
            if (!CanSave || scheduledEventCheckpoint != null || skipHomeSave != null)
                return false;
            ApplyPasswordRewards();
            var document = CaptureSlotSave(Progression, ScenarioState, checked(Revision + 1), storyMode: StoryMode);
            var band = ScenarioState.SharedBandSettings?.Capture();
            var detachedBand = LovePlusSharedBandSettings.Restore(band);
            if (band?.pending_write == true)
                ScenarioState.SharedBandSettings.MarkSaved();
            RecordCommittedSave(document);
            var writeTask = store.EnqueueBackgroundWrite(() =>
            {
                store.SaveWithSharedBandSettings(slot, document, detachedBand);
                return document;
            });
            if (onError != null)
            {
                _ = writeTask.ContinueWith(
                    faulted => onError(faulted.Exception?.GetBaseException() ?? faulted.Exception),
                    TaskContinuationOptions.OnlyOnFaulted);
            }
            return true;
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
