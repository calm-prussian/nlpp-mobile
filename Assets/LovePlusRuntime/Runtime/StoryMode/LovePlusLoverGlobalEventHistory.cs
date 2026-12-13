using System;

namespace LovePlus.Scenario
{
    /// <summary>4873ec+e64: eight global dates, independent of the24 girl dates.
    /// Native230 writes,229 reads age; new constructor486e40 invalidates all.</summary>
    public sealed class LovePlusLoverGlobalEventHistory
    {
        public const uint KnownMaskKey = 0x4c480100;
        private const uint TimeBase = KnownMaskKey + 9;
        private readonly ScenarioGameState state;
        public LovePlusLoverGlobalEventHistory(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        public void InitializeNewSave()
        {
            EnsureCanInitializeNewSave();
            for (uint i = 0; i < 8; i++) state.WriteNativeValue(KnownMaskKey + 1 + i, 0);
            state.WriteNativeValue(KnownMaskKey, 255);
        }
        internal void EnsureCanInitializeNewSave()
        {
            for (uint i = 0; i <= 8; i++)
                if (state.TryReadNativeValue(KnownMaskKey + i, out _))
                    throw new InvalidOperationException("Global event date history or partial records already exist.");
        }
        public void Record(uint kind, DateTime date)
        {
            if (kind >= 8) return;
            WriteDate(kind, date);
            if (state.TryReadNativeValue(TimeBase + kind, out _))
                state.WriteNativeValue(TimeBase + kind, uint.MaxValue);
        }

        internal void RecordTimestamp(uint kind, DateTime timestamp)
        {
            if (kind >= 8) return;
            WriteDate(kind, timestamp);
            state.WriteNativeValue(TimeBase + kind, (uint)(timestamp.TimeOfDay.Ticks / TimeSpan.TicksPerMillisecond));
        }

        private void WriteDate(uint kind, DateTime date)
        {
            state.WriteNativeValue(KnownMaskKey + 1 + kind, (uint)(date.Year * 10000 + date.Month * 100 + date.Day));
            state.WriteNativeValue(KnownMaskKey, state.ReadNativeValue(KnownMaskKey) | 1u << (int)kind);
        }

        public bool TryReadTimestamp(uint kind, out DateTime timestamp)
        {
            timestamp = default;
            if (!TryReadDate(kind, out var date) || !date.HasValue ||
                !state.TryReadNativeValue(TimeBase + kind, out var milliseconds) ||
                milliseconds >= TimeSpan.TicksPerDay / TimeSpan.TicksPerMillisecond)
                return false;
            timestamp = date.Value.AddMilliseconds(milliseconds);
            return true;
        }
        //3eab44 checks the resolved logical background, not its resource or
        //requested selector. The caller binds only the live Lover VM context.
        public void RecordBackgroundVisit(int girl, int resolvedBackground, DateTime date)
        {
            var target = resolvedBackground == 37 || resolvedBackground == 38 || resolvedBackground == 221 || resolvedBackground == 483 ? 0 :
                resolvedBackground == 41 || resolvedBackground == 42 || resolvedBackground == 222 || resolvedBackground == 484 ? 1 :
                resolvedBackground == 44 || resolvedBackground == 45 || resolvedBackground == 223 || resolvedBackground == 485 ? 2 : -1;
            if (target >= 0 && target == girl) Record(0, date);
        }
        public bool TryAge(uint kind, DateTime date, out int age)
        {
            age = -1;
            if (!TryReadDate(kind, out var recorded)) return false;
            if (recorded.HasValue) age = (date.Date - recorded.Value).Days;
            return true;
        }

        private bool TryReadDate(uint kind, out DateTime? date)
        {
            date = null;
            if (kind >= 8) return true;
            if ((state.ReadNativeValue(KnownMaskKey) & 1u << (int)kind) == 0) return false;
            if (!state.TryReadNativeValue(KnownMaskKey + 1 + kind, out var encoded)) return false;
            if (encoded == 0) return true;
            var year = (int)(encoded / 10000); var month = (int)(encoded / 100 % 100); var day = (int)(encoded % 100);
            if (year < 2000 || year > 9999 || month < 1 || month > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return true;
            date = new DateTime(year, month, day);
            return true;
        }
    }
}
