using System;

namespace LovePlus.Scenario
{
    /// <summary>Selection is reversible; confirmed NEW is saved before playback may start.</summary>
    public sealed class LovePlusCapsuleGallerySelection
    {
        private readonly LovePlusCapsuleGalleryCatalog catalog;
        private readonly LovePlusCapsuleGalleryProgress progress;
        private LovePlusCapsuleGalleryCatalog.Entry pending;
        private bool committing;
        public LovePlusCapsuleGalleryCatalog.Entry Pending => pending;

        public LovePlusCapsuleGallerySelection(LovePlusCapsuleGalleryCatalog catalog, LovePlusCapsuleGalleryProgress progress)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.progress = progress ?? throw new ArgumentNullException(nameof(progress));
        }

        public bool Select(int girl, int visiblePosition)
        {
            if (committing) return false;
            var entries = progress.VisibleEntries(girl);
            if (visiblePosition < 0 || visiblePosition >= entries.Count) throw new ArgumentOutOfRangeException(nameof(visiblePosition));
            return SelectKnownEntry(entries[visiblePosition]);
        }

        //The compatibility UI has a list of known entries, not a proven native
        //visible position. Validate that actual entry without reading other bits.
        public bool SelectKnownEntry(LovePlusCapsuleGalleryCatalog.Entry selected)
        {
            if (committing) return false;
            if (selected == null) throw new ArgumentNullException(nameof(selected));
            if (!ReferenceEquals(catalog.RequireEntry(selected.Id), selected)) throw new ArgumentException("Mismatched Capsule selection owner.");
            if (selected.Hidden || !progress.TryReadUnlocked(selected, out var available) || !available)
                throw new InvalidOperationException("Capsule entry is hidden, locked or unknown.");
            pending = selected;
            return true;
        }

        public bool Cancel()
        {
            if (committing) return false;
            pending = null;
            return true;
        }

        //The host must provide its real synchronous common-storage commit.
        //No result is returned for playback until that commit succeeds. Failure
        //retains the same pending index and NEW state for cancel or exact retry.
        public LovePlusCapsuleGalleryCatalog.Entry Confirm(Action<LovePlusCapsuleGalleryProgress.Snapshot> save)
        {
            if (save == null) throw new ArgumentNullException(nameof(save));
            if (committing || pending == null) throw new InvalidOperationException("No available Capsule confirmation.");
            var entry = pending;
            var working = LovePlusCapsuleGalleryProgress.Restore(catalog, progress.Capture());
            working.ClearConfirmedNew(entry);
            var confirmed = working.Capture();
            committing = true;
            try
            {
                save(working.Capture());
                progress.Publish(confirmed);
                pending = null;
                return entry;
            }
            finally { committing = false; }
        }
    }
}
