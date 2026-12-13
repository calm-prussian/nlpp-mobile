using System;

namespace LovePlus.Scenario
{
    /// <summary>Original owner 4873ec: three girls × eight calendar records at
    /// +ec4. Primitive4871a8/native227 writes a record; 72d5d8 reads its day age.
    /// Native-value persistence retains unknown legacy entries separately.</summary>
    public sealed class LovePlusLoverEventDateHistory
    {
        public const uint KnownMaskKey = 0x4c480000u;
        private const uint FirstDateKey = KnownMaskKey + 1;
        //The old portable record retained only YYYYMMDD. A complete4871a8
        //write also observes the original twelve-byte ScriptProcess clock.
        private const uint ClockKnownMaskKey = KnownMaskKey + 0x80;
        private const uint FirstClockKey = ClockKnownMaskKey + 1;
        private readonly ScenarioGameState state;

        public LovePlusLoverEventDateHistory(ScenarioGameState state)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
        }

        // 486e40 initializes each original record to an invalid date.
        public void InitializeNewSave()
        {
            for (uint i = 0; i <= 24; i++)
                if (state.TryReadNativeValue(KnownMaskKey + i, out _))
                    throw new InvalidOperationException("Event date history or partial records already exist.");
            for (uint i = 0; i <= 72; i++)
                if (state.TryReadNativeValue(ClockKnownMaskKey + i, out _))
                    throw new InvalidOperationException("Event date clock or partial records already exist.");
            var global = new LovePlusLoverGlobalEventHistory(state);
            global.EnsureCanInitializeNewSave();
            for (uint i = 0; i < 24; i++) state.WriteNativeValue(FirstDateKey + i, 0);
            state.WriteNativeValue(KnownMaskKey, 0xffffff);
            state.WriteNativeValue(ClockKnownMaskKey, 0);
            global.InitializeNewSave();
        }

        public bool Record(uint girl, uint kind, DateTime date)
        {
            if (girl >= 3 || kind >= 8) return false;
            var index = girl * 8 + kind;
            state.WriteNativeValue(FirstDateKey + index,
                checked((uint)(date.Year * 10000 + date.Month * 100 + date.Day)));
            state.WriteNativeValue(KnownMaskKey, state.ReadNativeValue(KnownMaskKey) | (1u << (int)index));
            var clock = FirstClockKey + index * 3;
            state.WriteNativeValue(clock, (uint)date.Year);
            state.WriteNativeValue(clock + 1, (uint)date.Month | (uint)date.Day << 8 |
                (uint)date.DayOfWeek << 16 | (uint)date.Hour << 24);
            state.WriteNativeValue(clock + 2, (uint)date.Minute | (uint)date.Second << 8 | (uint)date.Millisecond << 16);
            state.WriteNativeValue(ClockKnownMaskKey, state.ReadNativeValue(ClockKnownMaskKey) | (1u << (int)index));
            return true;
        }

        public bool TryReadNativeClock(uint girl, uint kind, out DateTime clock)
        {
            clock = default;
            if (girl >= 3 || kind >= 8) return false;
            var index = girl * 8 + kind;
            if ((state.ReadNativeValue(ClockKnownMaskKey) & (1u << (int)index)) == 0) return false;
            var key = FirstClockKey + index * 3;
            if (!state.TryReadNativeValue(key, out var year) || !state.TryReadNativeValue(key + 1, out var middle) ||
                !state.TryReadNativeValue(key + 2, out var tail)) return false;
            var month = (int)(middle & 255); var day = (int)(middle >> 8 & 255);
            var hour = (int)(middle >> 24); var minute = (int)(tail & 255); var second = (int)(tail >> 8 & 255);
            var millisecond = (int)(tail >> 16);
            if (year < 1 || year > 9999 || month < 1 || month > 12 || day < 1 ||
                day > DateTime.DaysInMonth((int)year, month) || hour > 23 || minute > 59 || second > 59 || millisecond > 999)
                throw new FormatException("The observed native event clock is invalid.");
            clock = new DateTime((int)year, month, day, hour, minute, second, millisecond);
            return true;
        }

        public bool TryRead(uint girl, uint kind, out DateTime? date)
        {
            date = null;
            if (girl >= 3 || kind >= 8) return false;
            var index = girl * 8 + kind;
            if ((state.ReadNativeValue(KnownMaskKey) & (1u << (int)index)) == 0) return false;
            if (!state.TryReadNativeValue(FirstDateKey + index, out var encoded)) return false;
            if (encoded == 0) return true;
            var year = (int)(encoded / 10000);
            var month = (int)(encoded / 100 % 100);
            var day = (int)(encoded % 100);
            // 486d38 rejects years before 2000 and invalid calendar fields.
            if (year < 2000 || year > 9999 || month < 1 || month > 12 ||
                day < 1 || day > DateTime.DaysInMonth(year, month)) return true;
            date = new DateTime(year, month, day);
            return true;
        }

        public bool TryHasOtherGirlOn(DateTime time, int selectedGirl, out bool result)
        {
            result = false;
            var date = time.Hour < 5 ? time.Date.AddDays(-1) : time.Date;
            var known = true;
            for (uint girl = 0; girl < 3; girl++)
            {
                if (girl == selectedGirl) continue;
                for (uint kind = 0; kind < 8; kind++)
                {
                    if (!TryRead(girl, kind, out var recorded)) { known = false; continue; }
                    if (recorded == date) { result = true; return true; }
                }
            }
            return known;
        }
    }
}
