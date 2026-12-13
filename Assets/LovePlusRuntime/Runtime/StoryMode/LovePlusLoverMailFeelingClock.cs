using System;

namespace LovePlus.Scenario
{
    /// <summary>Mail+18/+1c last successful send to the current Lover. Incoming
    /// delivery and read actions never update this clock (288770).</summary>
    public sealed class LovePlusLoverMailFeelingClock
    {
        private const uint Key = 0x4c4d0900;
        private readonly ScenarioGameState state;
        public LovePlusLoverMailFeelingClock(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        internal void RequireCanInitializeNewSave()
        {
            for (uint offset = 0; offset < 3; offset++)
                if (state.TryReadNativeValue(Key + offset, out _))
                    throw new InvalidOperationException("Mail feeling clock or residual fields already exist.");
        }
        public void InitializeNewSave()
        {
            RequireCanInitializeNewSave();
            ObserveOriginalClock(new DateTime(2000, 1, 1)); //2791ec constructor+18=0.
        }
        public void ObserveOriginalClock(DateTime time)
        {
            var value = LovePlusLoverTelephoneManagerSession.NativeClock(time);
            state.WriteNativeValue(Key + 1, (uint)value);
            state.WriteNativeValue(Key + 2, (uint)(value >> 32));
            state.WriteNativeValue(Key, 1);
        }
        public bool TryRead(out DateTime time)
        {
            time = default;
            if (state.ReadNativeValue(Key) != 1 || !state.TryReadNativeValue(Key + 1, out var low) ||
                !state.TryReadNativeValue(Key + 2, out var high)) return false;
            var value = low | (ulong)high << 32;
            if (value > (ulong)((DateTime.MaxValue.Ticks - new DateTime(2000, 1, 1).Ticks) / TimeSpan.TicksPerMillisecond))
                throw new FormatException("Invalid original Mail+18 clock.");
            time = new DateTime(2000, 1, 1).AddTicks((long)value * TimeSpan.TicksPerMillisecond);
            return true;
        }
        public bool TryDaysSinceSend(DateTime observed, out int days)
        {
            days = 0;
            if (!TryRead(out var sent)) return false;
            //70cf04 zeroes hour/minute/second/millisecond on both operands.
            days = (observed.Date - sent.Date).Days;
            return true;
        }
        //Call only after actual outgoing-mail allocation/send completes and
        //recipient equals current Lover. The unresolved reply UI does not call it.
        public void RecordSuccessfulSend(DateTime originalClock)
        {
            ObserveOriginalClock(originalClock);
            new LovePlusLoverDateArchiveHistory(state).RecordMailSent();
        }
    }
}
