using System;

namespace LovePlus.Scenario
{
    /// <summary>Actual explicit synchronization producer: Profile+38 captures the
    /// prior game clock, +28 receives hardware time, +62 requests reconstruction.
    /// The accepted action clears its clock offset. All writes are staged.</summary>
    public sealed class LovePlusLoverClockSynchronizationState
    {
        private const uint BaseKey = 0x4c560000;
        private static readonly DateTime Epoch = new DateTime(2000, 1, 1);
        private readonly ScenarioGameState state;
        public LovePlusLoverClockSynchronizationState(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        public TimeSpan Offset => ReadOffset(state);
        public static TimeSpan ReadOffset(ScenarioGameState state) => TimeSpan.FromTicks(unchecked((long)(
            state.ReadNativeValue(BaseKey + 6) | (ulong)state.ReadNativeValue(BaseKey + 7) << 32)));

        internal void SetOffset(TimeSpan offset)
        {
            // Preserve signed offsets across the two unsigned native save words.
            var ticks = unchecked((ulong)offset.Ticks);
            state.WriteNativeValue(BaseKey + 6, (uint)ticks);
            state.WriteNativeValue(BaseKey + 7, (uint)(ticks >> 32));
        }

        public bool IsCompleteAt(DateTime target) => state.ReadNativeValue(BaseKey) == 1 &&
            state.ReadNativeValue(BaseKey + 5) == 0 && Offset == TimeSpan.Zero && ReadClock(3) == Milliseconds(target);
        public void Begin(DateTime previousGameClock, DateTime hardwareClock)
        {
            WriteClock(1, previousGameClock); WriteClock(3, hardwareClock);
            state.WriteNativeValue(BaseKey + 5, 1);
            SetOffset(TimeSpan.Zero);
            state.WriteNativeValue(BaseKey, 1);
        }
        public void Complete()
        {
            if (state.ReadNativeValue(BaseKey) != 1 || state.ReadNativeValue(BaseKey + 5) != 1)
                throw new InvalidOperationException("No original explicit synchronization is pending.");
            state.WriteNativeValue(BaseKey + 5, 0); //4ce32c state11.
        }
        private ulong ReadClock(uint index) => state.ReadNativeValue(BaseKey + index) |
            (ulong)state.ReadNativeValue(BaseKey + index + 1) << 32;
        private void WriteClock(uint index, DateTime clock)
        { var value = Milliseconds(clock); state.WriteNativeValue(BaseKey + index, (uint)value); state.WriteNativeValue(BaseKey + index + 1, (uint)(value >> 32)); }
        private static ulong Milliseconds(DateTime value)
        {
            if (value.Date < Epoch.AddDays(1) || value.Year > 2189) throw new ArgumentOutOfRangeException(nameof(value));
            return checked((ulong)((value.Ticks - Epoch.Ticks) / TimeSpan.TicksPerMillisecond));
        }
    }
}
