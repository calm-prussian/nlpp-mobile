using System;

namespace LovePlus.Scenario
{
    /// <summary>Player+30 child+48: five original12-byte clocks. Native270
    /// shifts this FIFO through57a330/3e6098; condition143/7 reads entry0.</summary>
    public sealed class LovePlusLoverScriptDateHistory
    {
        public const uint KnownKey = 0x4c550000;
        private readonly ScenarioGameState state;
        public LovePlusLoverScriptDateHistory(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        public void InitializeNewSave()
        {
            //3e5b94 clears exactly0x3c bytes, five clocks with year0.
            for (uint i = 1; i <= 15; i++) state.WriteNativeValue(KnownKey + i, 0);
            state.WriteNativeValue(KnownKey, 31);
        }

        internal void RestoreImported(LovePlusLoverDateStageRules.Clock[] clocks)
        {
            if (clocks == null || clocks.Length < 5) return;
            for (var i = 0; i < 5; i++)
            {
                var c = clocks[i];
                state.WriteNativeValue(Key(i), c.year);
                state.WriteNativeValue(Key(i) + 1, (uint)(c.month | c.day << 8 | c.weekday << 16 | c.hour << 24));
                state.WriteNativeValue(Key(i) + 2, (uint)(c.minute | c.second << 8 | c.millisecond << 16));
            }
            state.WriteNativeValue(KnownKey, 31);
        }
        public void Record(DateTime date) => Record(LovePlusLoverDateStageRules.Clock.FromDateTime(date));
        public void Record(LovePlusLoverDateStageRules.Clock clock)
        {
            uint known = 0;
            for (var i = 0; i < 5; i++)
                if (TryReadClock(i, out _)) known |= 1u << i;
            for (var i = 4; i > 0; i--)
                for (uint word = 0; word < 3; word++)
                    state.CopyNativeValue(Key(i - 1) + word, Key(i) + word);
            state.WriteNativeValue(Key(0), clock.year);
            state.WriteNativeValue(Key(0) + 1, (uint)(clock.month | clock.day << 8 | clock.weekday << 16 | clock.hour << 24));
            state.WriteNativeValue(Key(0) + 2, (uint)(clock.minute | clock.second << 8 | clock.millisecond << 16));
            state.WriteNativeValue(KnownKey, ((known << 1) | 1) & 31);
        }
        public bool TryReadClock(int index, out LovePlusLoverDateStageRules.Clock clock)
        {
            if (index < 0 || index >= 5) throw new ArgumentOutOfRangeException(nameof(index));
            clock = default;
            if ((state.ReadNativeValue(KnownKey) & (1u << index)) == 0) return false;
            if (!state.TryReadNativeValue(Key(index), out var year) ||
                !state.TryReadNativeValue(Key(index) + 1, out var second) ||
                !state.TryReadNativeValue(Key(index) + 2, out var third)) return false;
            clock = new LovePlusLoverDateStageRules.Clock
            {
                year = year, month = (byte)second, day = (byte)(second >> 8),
                weekday = (byte)(second >> 16), hour = (byte)(second >> 24), minute = (byte)third,
                second = (byte)(third >> 8), millisecond = (ushort)(third >> 16)
            };
            return true;
        }
        public bool TryRead(int index, out DateTime? date)
        {
            date = null;
            if (!TryReadClock(index, out var clock)) return false;
            if (clock.year == 0) return true;
            if (clock.year > 9999 || clock.month < 1 || clock.month > 12 || clock.day < 1 ||
                clock.day > DateTime.DaysInMonth((int)clock.year, clock.month) || clock.hour > 23 ||
                clock.minute > 59 || clock.second > 59 || clock.millisecond > 999)
                throw new NotSupportedException("Original script clock cannot be represented as a calendar date.");
            date = new DateTime((int)clock.year, clock.month, clock.day, clock.hour, clock.minute, clock.second, clock.millisecond);
            return true;
        }
        public bool TryMatchesAge(DateTime current, uint days, out bool result)
        {
            result = false;
            if (!TryReadClock(0, out var clock)) return false;
            if (clock.year == 0 || clock.year > 3000) return true;
            TryRead(0, out var date);
            result = unchecked((uint)(current.Date - date.Value.Date).Days) == days;
            return true;
        }
        private static uint Key(int index) => KnownKey + 1 + (uint)index * 3;
    }
}
