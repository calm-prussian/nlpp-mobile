using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>The shared travel album; the active trip clock and VM token remain in the story slot.</summary>
    public sealed class LovePlusTravelGallery
    {
        public const int SlotsPerGirl = 6;
        public const int LockLimit = 5;
        private readonly HashSet<uint> collectedFlags;
        public LovePlusLoverTravelState Archive { get; }
        public bool UnlockedByFlags { get; private set; }
        public IReadOnlyCollection<uint> CollectedFlags => collectedFlags;
        public int CollectedFlagCount => collectedFlags.Count;
        public bool IsVisible => UnlockedByFlags || collectedFlags.Count > 0 ||
            Enumerable.Range(0, 3).Any(girl => Slots(girl).Any());

        public LovePlusTravelGallery(LovePlusLoverTravelState archive, bool unlockedByFlags,
            IEnumerable<uint> collectedFlagIds = null)
        {
            Archive = archive;
            collectedFlags = new HashSet<uint>();
            if (collectedFlagIds != null)
            {
                foreach (var flag in collectedFlagIds)
                    if (LovePlusLoverTravelTables.ContainsGalleryFlag(flag))
                        collectedFlags.Add(flag);
            }
            UnlockedByFlags = unlockedByFlags || collectedFlags.Count > 0;
        }

        public int[] Slots(int girl) => Enumerable.Range(0, SlotsPerGirl)
            .Where(slot => Archive.HasGalleryEvents(girl, slot)).ToArray();

        public static bool HasEvents(LovePlusLoverTravelRecordSnapshot row) => row.status != 0 && row.events.Length != 0;
        public static bool IsNew(LovePlusLoverTravelRecordSnapshot row) => (row.flags & 2) != 0;
        public static bool IsLocked(LovePlusLoverTravelRecordSnapshot row) => (row.flags & 1) != 0;

        public bool ObserveFlags(ScenarioGameState state)
        {
            var added = LovePlusLoverTravelTables.ObserveGalleryFlags(state, collectedFlags);
            var hadUnlock = UnlockedByFlags;
            UnlockedByFlags |= added || collectedFlags.Count > 0 || LovePlusLoverTravelTables.HasGalleryFlags(state);
            return added || UnlockedByFlags != hadUnlock;
        }

        public bool ObserveHistoryId(uint flagId, bool isReplay = false)
        {
            if (isReplay || !LovePlusLoverTravelTables.ContainsGalleryFlag(flagId)) return false;
            var added = collectedFlags.Add(flagId);
            var hadUnlock = UnlockedByFlags;
            UnlockedByFlags = true;
            return added || !hadUnlock;
        }
        public bool CanToggleLock(int girl, int slot) => IsLocked(Archive.Record(girl, slot)) ||
            Slots(girl).Count(index => IsLocked(Archive.Record(girl, index))) < LockLimit;

        public void MarkRead(int girl, int slot) => Archive.SetNew(girl, slot, false);
        public void ToggleLock(int girl, int slot)
        {
            var row = Archive.Record(girl, slot);
            if (HasEvents(row) && CanToggleLock(girl, slot)) Archive.SetProtected(girl, slot, !IsLocked(row));
        }

        public static string TripTitle(LovePlusLoverTravelRecordSnapshot row, LovePlusFriendMailTextCatalog text)
        {
            var clock = LovePlusLoverTravelState.ReplayDeparture(row);
            var season = clock.Month switch { >= 3 and <= 5 => 1, >= 6 and <= 8 => 2, >= 9 and <= 11 => 3, _ => 0 };
            return clock.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture) + "  " +
                text.Resolve(0x3103, row.kind) + "  " + text.Resolve(0x0105, season);
        }

        public static string EventTitle(int girl, LovePlusLoverTravelRecordSnapshot trip, int index,
            LovePlusFriendMailTextCatalog text)
        {
            var entry = trip.events[index];
            var group = (ushort)(0x3400 + (trip.kind << 8) + girl);
            // The localized TRB includes the authored day label.
            var title = entry.script_index < LovePlusLoverTravelTables.LogIndex(girl, trip.kind).Length
                ? text.Resolve(group, entry.script_index) : null;
            return string.IsNullOrWhiteSpace(title) ? $"第{entry.second_day + 1}天  片段 {index + 1}" : title;
        }

        // Migration and 3DS imports preserve physical slots where possible. Matching copies
        // can be present in more than one old save. A local flag edit owns the shared copy.
        public LovePlusTravelGallery Merge(LovePlusLoverTravelSnapshot incoming)
        {
            if (incoming?.records == null) return this;
            var merged = Archive.CaptureSnapshot();
            for (var girl = 0; girl < 3; girl++)
            {
                var start = girl * SlotsPerGirl;
                for (var slot = 0; slot < SlotsPerGirl; slot++)
                {
                    var row = incoming.records[start + slot];
                    if (row.status == 0) continue;
                    var match = Array.FindIndex(merged.records, start, SlotsPerGirl, previous =>
                        SameTrip(previous, row));
                    if (match >= 0)
                    {
                        var previous = merged.records[match];
                        if (row.events.Length <= previous.events.Length && row.status <= previous.status) continue;
                        row = LovePlusLoverTravelState.Copy(row);
                        row.flags = (byte)((previous.flags & 1) | (row.flags & 2));
                    }
                    else if (merged.records[start + slot].status == 0) match = start + slot;
                    else
                    {
                        var group = merged.records.Skip(start).Take(SlotsPerGirl).ToArray();
                        var replacement = LovePlusLoverTravelStart.SelectRecord(group.Select(r => r.status).ToArray(),
                            group.Select(r => r.flags).ToArray(), group.Select(r => r.status == 0
                                ? 0 : LovePlusLoverTravelState.ReplayDeparture(r).Ticks).ToArray());
                        if (replacement < 0) continue;
                        var previous = group[replacement];
                        if (previous.status != 0 && (previous.status != 2 || IsLocked(previous) ||
                            LovePlusLoverTravelState.ReplayDeparture(previous) >= LovePlusLoverTravelState.ReplayDeparture(row))) continue;
                        match = start + replacement;
                    }
                    merged.records[match] = row;
                }
            }
            return new LovePlusTravelGallery(LovePlusLoverTravelState.Restore(merged),
                UnlockedByFlags || incoming.original_gallery_unlocked, collectedFlags);
        }

        private static bool SameTrip(LovePlusLoverTravelRecordSnapshot a, LovePlusLoverTravelRecordSnapshot b) =>
            a.status != 0 && a.kind == b.kind && a.started == b.started &&
            a.context?.profile?.family_name == b.context?.profile?.family_name &&
            a.context?.profile?.given_name == b.context?.profile?.given_name;
    }
}
