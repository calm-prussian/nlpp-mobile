using System;

namespace LovePlus.Scenario
{
    //491028+10 shared Web read owner.488ad0,48895c,488870 and4af2d0.
    public sealed class LovePlusLocalWebReadState
    {
        private const uint KnownKey = 0x4c570100, NewKey = KnownKey + 1, DatesKey = KnownKey + 2;
        // Legacy low four bits described both dates and flags. Version2 stores
        // date bits0..3 and NEW bits4..7 independently in the same metadata word.
        private const uint Version2 = 0x80000000, PageMask = 15;
        private readonly ScenarioGameState state;
        public LovePlusLocalWebReadState(ScenarioGameState state)
            => this.state = state ?? throw new ArgumentNullException(nameof(state));
        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            for (uint offset = 0; offset < 6; offset++)
                if (state.TryReadNativeValue(KnownKey + offset, out _))
                    throw new InvalidOperationException("Web read owner or partial history already exists.");
            state.WriteNativeValue(KnownKey, Version2 | PageMask | PageMask << 4);
            state.WriteNativeValue(NewKey, 0);
            for (uint page = 0; page < 4; page++) state.WriteNativeValue(DatesKey + page, 2000u | 1u << 16 | 1u << 24);
        }
        internal void RestoreNative(byte newFlags, uint[] packedDates)
        {
            if (packedDates == null || packedDates.Length != 4)
                throw new ArgumentException("Expected four native Web date words.", nameof(packedDates));
            state.WriteNativeValue(KnownKey, Version2 | PageMask | PageMask << 4);
            state.WriteNativeValue(NewKey, newFlags & PageMask);
            for (uint page = 0; page < 4; page++) state.WriteNativeValue(DatesKey + page, packedDates[page]);
        }
        public bool? IsNew(int page)
        {
            Validate(page);
            return (NewKnown(state.ReadNativeValue(KnownKey)) & (1u << page)) == 0 ||
                !state.TryReadNativeValue(NewKey, out var flags) ? (bool?)null : (flags & (1u << page)) != 0;
        }
        public DateTime? LastRead(int page)
        {
            Validate(page);
            TryReadDate(page, out var date);
            return date;
        }
        private bool TryReadDate(int page, out DateTime? date)
        {
            date = null;
            if ((state.ReadNativeValue(KnownKey) & (1u << page)) == 0 ||
                !state.TryReadNativeValue(DatesKey + (uint)page, out var packed)) return false;
            var year = unchecked((short)packed); var month = (int)(packed >> 16 & 255); var day = (int)(packed >> 24);
            date = year >= 1 && year <= 9999 && month >= 1 && month <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year,month)
                ? new DateTime(year,month,day) : (DateTime?)null;
            // A present original zero/invalid date still has its original NEW
            // semantics. A missing word cannot be used as that zero date.
            return true;
        }
        private static uint NewKnown(uint known) => (known & Version2) == 0 ? known & PageMask : known >> 4 & PageMask;
        private void StoreKnown(uint known, uint newKnown) => state.WriteNativeValue(KnownKey,
            (known & ~0xf0u) | Version2 | (newKnown & PageMask) << 4);
        //Observing a real page establishes that page's date even for legacy saves;
        //it does not invent the other three pages' old history.
        public bool MarkRead(int page, DateTime date)
        {
            Validate(page);
            var known = state.ReadNativeValue(KnownKey);
            var present = state.TryReadNativeValue(NewKey, out var flags);
            var newKnown = present ? NewKnown(known) : 0;
            var value = (uint)date.Year | (uint)date.Month << 16 | (uint)date.Day << 24;
            var mask = 1u << page;
            var changed = (known & mask) == 0 || (newKnown & mask) == 0 || (flags & mask) != 0 ||
                !state.TryReadNativeValue(DatesKey + (uint)page, out var previous) || previous != value;
            if (!changed) return false;
            StoreKnown(known | mask, newKnown | mask);
            state.WriteNativeValue(NewKey, flags & ~mask);
            state.WriteNativeValue(DatesKey + (uint)page, value);
            return true;
        }
        public bool Refresh(DateTime today)
        {
            var known = state.ReadNativeValue(KnownKey);
            var present = state.TryReadNativeValue(NewKey, out var before); var flags = before;
            var newKnown = present ? NewKnown(known) : 0; var previousKnown = newKnown;
            for (var page = 0; page < 4; page++)
                if (TryReadDate(page, out var read) && NeedsNew(page, read, today))
                { flags |= 1u << page; newKnown |= 1u << page; }
            if (flags == before && newKnown == previousKnown) return false;
            StoreKnown(known, newKnown);
            state.WriteNativeValue(NewKey, flags); return true;
        }
        public static bool NeedsNew(int page, DateTime? readDate, DateTime today)
        {
            Validate(page);
            if (!readDate.HasValue || readDate.Value == new DateTime(2000,1,1)) return true;
            var read = readDate.Value.Date;
            if (today < read) return false;
            var days = (int)(today - read).TotalDays;
            if (page >= 2) return days > 0;
            var boundary = 7 - (int)read.DayOfWeek;
            if (days < boundary) return false;
            if (page == 0)
            {
                var sunday = today.Date.AddDays(-(int)today.DayOfWeek);
                var first = new DateTime(sunday.Year,sunday.Month,1);
                var firstSunday = first.AddDays((7 - (int)first.DayOfWeek) % 7);
                var week = (sunday - firstSunday).Days / 7 + 1;
                if (week > 4 && days < 14 - (int)read.DayOfWeek) return false;
            }
            return true;
        }
        private static void Validate(int page) { if ((uint)page >= 4) throw new ArgumentOutOfRangeException(nameof(page)); }
    }
}
