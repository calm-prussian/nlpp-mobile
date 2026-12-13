using System;

namespace LovePlus.Scenario
{
    /// <summary>43dd44/43d6c0 input selection only; no private Relationship or Process is fabricated.</summary>
    public static class LovePlusCapsulePlaybackInputs
    {
        public enum OwnerPresence { Unknown, Absent, Present }
        public enum AppearanceSource { ConstructedDefault, History, AssociatedFashion }

        public sealed class Result
        {
            private readonly LovePlusCoordinateAppearance appearance;
            public DateTime Clock { get; }
            public long RawSelectedClock { get; }
            public bool UsesHistoryClock { get; }
            public AppearanceSource Source { get; }
            public string EntryId { get; }
            internal Result(string entryId, DateTime clock, long rawClock, bool historyClock, AppearanceSource source, LovePlusCoordinateAppearance appearance)
            {
                EntryId = entryId;
                Clock = clock; RawSelectedClock = rawClock; UsesHistoryClock = historyClock;
                Source = source; this.appearance = appearance.Copy();
            }
            public LovePlusCoordinateAppearance CaptureAppearance() => appearance.Copy();
        }

        //associatedProfileGirl is the actual private Profile+34; uint.MaxValue
        //is its known native no-girl value, null is unknown. The callback must
        //read actual Fashion41d7ac with background8b/filter0. It may have native
        //display effects, so require all preceding unknown inputs first.
        public static Result Prepare(LovePlusCapsuleGalleryCatalog.Entry entry, DateTime rtc,
            OwnerPresence historyPresence, LovePlusCapsuleHistory history,
            uint? associatedProfileGirl,
            Func<uint, int, bool, LovePlusCoordinateAppearance> captureAssociatedFashion = null)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            if (historyPresence == OwnerPresence.Unknown)
                throw new InvalidOperationException("Unknown Capsule history owner presence.");
            if (historyPresence != OwnerPresence.Absent && historyPresence != OwnerPresence.Present)
                throw new ArgumentOutOfRangeException(nameof(historyPresence));
            if ((historyPresence == OwnerPresence.Present) != (history != null))
                throw new ArgumentException("Capsule history owner disagrees with its observed presence.");
            var rawClock = LovePlusCapsuleHistory.EncodeClock(rtc);
            //43dd44 does not run602340 against RTC. That validation belongs
            //only to the historical clock reader, so it cannot reject RTC
            //before a valid historical override or a known-unavailable fallback.
            var clock = DateTime.SpecifyKind(rtc, DateTimeKind.Unspecified);
            long historicalClock = 0;
            var historyClock = history != null && history.TryReadClock(entry.Girl, entry.Index, out historicalClock);
            if (historyClock) { rawClock = historicalClock; clock = LovePlusCapsuleHistory.DecodeClock(rawClock); }
            clock = DateTime.SpecifyKind(clock.AddHours(12 - clock.Hour), DateTimeKind.Unspecified);
            //Raw weekday is separately0 in the actual Process clock consumer.

            var source = AppearanceSource.ConstructedDefault;
            LovePlusCoordinateAppearance selected;
            if (history == null) selected = LovePlusCapsuleHistory.CreateNativeDefaultAppearance(entry.Girl);
            else if (history.TryReadAppearance(entry.Girl, entry.Index, out var archived))
            { source = AppearanceSource.History; selected = archived; }
            else
            {
                if (!associatedProfileGirl.HasValue)
                    throw new InvalidOperationException("Unknown associated Capsule Profile girl.");
                if (associatedProfileGirl.Value == (uint)entry.Girl)
                {
                    if (captureAssociatedFashion == null)
                        throw new InvalidOperationException("The actual associated Capsule Fashion owner is unavailable.");
                    selected = captureAssociatedFashion((uint)entry.Girl, 0x8b, false);
                    if (selected == null) throw new InvalidOperationException("Associated Capsule Fashion did not return a descriptor.");
                    source = AppearanceSource.AssociatedFashion;
                }
                else selected = LovePlusCapsuleHistory.CreateNativeDefaultAppearance(entry.Girl);
            }
            //Validate completeness, then clear only the seven manual slots.
            //GeneratedItems, variants, hair/color/tan retain the chosen source.
            selected.ToNativeDescriptor();
            var frozen = selected.Copy();
            for (var index = 0; index < frozen.Items.Length; index++) frozen.Items[index] = -1;
            return new Result(entry.Id, clock, rawClock, historyClock, source, frozen);
        }
    }
}
