using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        public const uint ClockTotalsKnownKey = AvailabilityKey + 1216;
        private static readonly int[] ClockTotalsOffsets = { 0x10, 0x7c, 0xcc };
        private void InitializeClockTotals()
        {
            for (uint index = 0; index < 6; index++) state.WriteNativeValue(ClockTotalsKnownKey + 1 + index, 0);
            state.WriteNativeValue(ClockTotalsKnownKey, 7);
        }
        public bool TryReadClockTotal(int nativeOffset, out uint value)
        {
            var index = Array.IndexOf(ClockTotalsOffsets, nativeOffset);
            if (index < 0) throw new ArgumentOutOfRangeException(nameof(nativeOffset));
            value = 0;
            if ((state.ReadNativeValue(ClockTotalsKnownKey) & (1u << index)) == 0 ||
                !state.TryReadNativeValue(ClockTotalsKnownKey + 1 + (uint)index * 2, out var current)) return false;
            if (current > 0x3fffffff) throw new FormatException("Invalid original Clock scalar.");
            value = current; return true;
        }
        private void AdvanceClockTotals(uint days)
        {
            for (var index = 0; index < ClockTotalsOffsets.Length; index++)
            {
                if (!TryReadClockTotal(ClockTotalsOffsets[index], out var previous)) continue;
                if (previous > 0x3fffffff) throw new FormatException("Invalid original Clock scalar.");
                var key = ClockTotalsKnownKey + 1 + (uint)index * 2;
                state.WriteNativeValue(key + 1, previous);
                state.WriteNativeValue(key, Math.Min(0x3fffffffu, unchecked(previous + days)));
            }
        }
    }
}
