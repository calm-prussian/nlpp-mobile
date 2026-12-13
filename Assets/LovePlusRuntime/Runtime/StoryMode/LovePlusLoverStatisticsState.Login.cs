using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        public const uint LoginKnownKey = AvailabilityKey + 1136;
        public const uint LoginCountKey = LoginKnownKey + 1;
        public const uint LoginClockLowKey = LoginKnownKey + 2;
        public const uint LoginClockHighKey = LoginKnownKey + 3;
        private static readonly DateTime LoginEpoch = new DateTime(2000, 1, 1);
        private void InitializeLoginNewSave()
        {
            //49a7b0 constructs counter+108 and zeroes clock+120/+124.
            state.WriteNativeValue(LoginKnownKey, 1);
            state.WriteNativeValue(LoginCountKey, 0);
            state.WriteNativeValue(LoginClockLowKey, 0); state.WriteNativeValue(LoginClockHighKey, 0);
        }
        public bool TryReadLogin(out uint count, out DateTime observed)
        {
            count = 0; observed = default;
            if (state.ReadNativeValue(LoginKnownKey) != 1 || !state.TryReadNativeValue(LoginCountKey, out var current) ||
                !state.TryReadNativeValue(LoginClockLowKey, out var low) || !state.TryReadNativeValue(LoginClockHighKey, out var high)) return false;
            count = current;
            var raw = low | (ulong)high << 32;
            if (count > 0x3fffffff || raw > (ulong)(DateTime.MaxValue - LoginEpoch).TotalMilliseconds)
                throw new FormatException("Invalid original login counter/clock.");
            observed = LoginEpoch.AddMilliseconds(raw);
            return true;
        }
        //49a430: one increment per newly observed05:00 day, even after a
        //long absence. Going backward moves the observation baseline only.
        public bool TryObserveLogin(DateTime observed, out bool incremented)
        {
            incremented = false;
            if (!TryReadLogin(out var count, out var previous)) return false;
            if (observed < LoginEpoch) throw new ArgumentOutOfRangeException(nameof(observed));
            var delta = (observed.AddHours(-5).Date - previous.AddHours(-5).Date).Days;
            if (delta == 0) return true;
            var raw = checked((ulong)((observed.Ticks - LoginEpoch.Ticks) / TimeSpan.TicksPerMillisecond));
            if (delta > 0)
            {
                state.WriteNativeValue(LoginCountKey, Math.Min(0x3fffffffu, count + 1));
                incremented = true;
            }
            state.WriteNativeValue(LoginClockLowKey, (uint)raw);
            state.WriteNativeValue(LoginClockHighKey, (uint)(raw >> 32));
            return true;
        }
    }
}
