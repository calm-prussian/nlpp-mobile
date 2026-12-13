using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Views the six original16-byte banks; Band stays with its existing owner.</summary>
    public sealed class LovePlusCapsuleGalleryProgress
    {
        public const string Schema = "loveplus-capsule-gallery-progress-v1";
        public const int BankBits = 3 * 128;
        [Serializable]
        public sealed class Snapshot
        {
            public string schema;
            public bool?[] unlocked;
            public bool?[] new_markers;
        }
        private readonly LovePlusCapsuleGalleryCatalog catalog;
        private bool?[] unlocked;
        private bool?[] newMarkers;
        public LovePlusCapsuleGalleryProgress(LovePlusCapsuleGalleryCatalog catalog)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            unlocked = new bool?[BankBits]; newMarkers = new bool?[BankBits];
        }

        //Only an actual public Gallery+18 constructor establishes these zeros.
        public static LovePlusCapsuleGalleryProgress CreateNativeConstructed(LovePlusCapsuleGalleryCatalog catalog)
        {
            var progress = new LovePlusCapsuleGalleryProgress(catalog);
            progress.unlocked = Enumerable.Repeat<bool?>(false, BankBits).ToArray();
            progress.newMarkers = Enumerable.Repeat<bool?>(false, BankBits).ToArray();
            return progress;
        }

        public bool TryReadUnlocked(LovePlusCapsuleGalleryCatalog.Entry entry, out bool value) => Read(unlocked, entry, out value);
        public bool TryReadNew(LovePlusCapsuleGalleryCatalog.Entry entry, out bool value) => Read(newMarkers, entry, out value);
        private bool Read(bool?[] bank, LovePlusCapsuleGalleryCatalog.Entry entry, out bool value)
        {
            var known = bank[Position(entry)]; value = known ?? false; return known.HasValue;
        }
        private int Position(LovePlusCapsuleGalleryCatalog.Entry entry)
        {
            if (entry == null || !ReferenceEquals(catalog.RequireEntry(entry.Id), entry))
                throw new ArgumentException("Capsule row belongs to a different catalog.", nameof(entry));
            return entry.Girl * 128 + entry.Index;
        }

        //25260c receives the history ID even for native76(value0). Replay
        //gating belongs to the actual Process, supplied explicitly by the caller.
        public bool ObserveHistoryWrite(uint historyId, bool isReplay = false)
        {
            if (isReplay) return false;
            var entry = catalog.FindHistory(historyId);
            if (entry == null) return false;
            var position = Position(entry);
            if (!unlocked[position].HasValue)
                throw new InvalidOperationException("Unknown previous Capsule unlock bit: " + entry.Id);
            if (unlocked[position] == true) return false;
            unlocked[position] = true; newMarkers[position] = true;
            return true;
        }

        //A real replay0 native76 was observed, rather than inferred from saved
        //zero bits. With an unknown old unlock, every native branch guarantees
        //unlocked=true; whether it also wrote NEW remains unknown.
        public bool ObserveHistoryOccurrence(uint historyId, bool isReplay)
        {
            if (isReplay) return false;
            var entry = catalog.FindHistory(historyId);
            if (entry == null) return false;
            var position = Position(entry);
            if (unlocked[position].HasValue) return ObserveHistoryWrite(historyId);
            unlocked[position] = true;
            if (newMarkers[position] != true) newMarkers[position] = null;
            return true;
        }

        //Used only by the actual confirm-to-play path, not selection or Back.
        internal void ClearConfirmedNew(LovePlusCapsuleGalleryCatalog.Entry entry)
        {
            var position = Position(entry);
            if (unlocked[position] != true) throw new InvalidOperationException("Capsule playback is locked or unknown.");
            newMarkers[position] = false;
        }

        public IReadOnlyList<LovePlusCapsuleGalleryCatalog.Entry> VisibleEntries(int girl)
        {
            var result = new List<LovePlusCapsuleGalleryCatalog.Entry>();
            foreach (var entry in catalog.VisibleMetadata(girl))
            {
                if (!TryReadUnlocked(entry, out var available))
                    throw new InvalidOperationException("Unknown Capsule directory unlock bit: " + entry.Id);
                if (available) result.Add(entry);
            }
            return result;
        }

        //Portable legacy view only. This is not the native full-directory
        //count/index query: unknown bits remain unknown and are reported.
        public IReadOnlyList<LovePlusCapsuleGalleryCatalog.Entry> KnownVisibleEntries(int girl, out bool complete)
        {
            var result = new List<LovePlusCapsuleGalleryCatalog.Entry>();
            complete = true;
            foreach (var entry in catalog.VisibleMetadata(girl))
            {
                if (!TryReadUnlocked(entry, out var available)) complete = false;
                else if (available) result.Add(entry);
            }
            return result.AsReadOnly();
        }

        public Snapshot Capture() => new Snapshot
        {
            schema = Schema, unlocked = (bool?[])unlocked.Clone(), new_markers = (bool?[])newMarkers.Clone()
        };
        public static LovePlusCapsuleGalleryProgress Restore(LovePlusCapsuleGalleryCatalog catalog, Snapshot snapshot)
        {
            if (snapshot == null) return null;
            if (snapshot.schema != Schema || (snapshot.unlocked != null && snapshot.unlocked.Length != BankBits) ||
                (snapshot.new_markers != null && snapshot.new_markers.Length != BankBits))
                throw new FormatException("Invalid Capsule gallery bank shape.");
            return new LovePlusCapsuleGalleryProgress(catalog)
            {
                unlocked = snapshot.unlocked == null ? new bool?[BankBits] : (bool?[])snapshot.unlocked.Clone(),
                newMarkers = snapshot.new_markers == null ? new bool?[BankBits] : (bool?[])snapshot.new_markers.Clone()
            };
        }
        internal void Publish(Snapshot snapshot)
        {
            var copy = Restore(catalog, snapshot);
            unlocked = copy.unlocked; newMarkers = copy.newMarkers;
        }
    }
}
