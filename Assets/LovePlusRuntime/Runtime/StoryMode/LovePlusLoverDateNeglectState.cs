using System;

namespace LovePlus.Scenario
{
    /// <summary>Original DateStatistics+30 bounded U16 owner: current+34,
    /// previous+36, range0..32767. This is separate from anger and no-shows.</summary>
    public sealed class LovePlusLoverDateNeglectState
    {
        public const uint AvailabilityKey = 0x4c530110;
        public const uint CountKey = AvailabilityKey + 1;
        public const uint PreviousKey = AvailabilityKey + 2;
        private readonly ScenarioGameState state;
        public LovePlusLoverDateNeglectState(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        public bool IsAvailable => state.ReadNativeValue(AvailabilityKey) == 1 && state.TryReadNativeValue(CountKey, out _);
        public int Count
        {
            get
            {
                if (!IsAvailable) throw new InvalidOperationException("Original date neglect counter is unavailable in this save.");
                var value = state.ReadNativeValue(CountKey);
                if (value > short.MaxValue) throw new InvalidOperationException("Invalid original date neglect counter.");
                return (int)value;
            }
        }
        internal void EnsureCanInitializeNewSave()
        {
            if (state.TryReadNativeValue(AvailabilityKey, out _) || state.TryReadNativeValue(CountKey, out _) ||
                state.TryReadNativeValue(PreviousKey, out _))
                throw new InvalidOperationException("Date neglect counter or partial history already exists.");
        }
        public void InitializeNewSave()
        {
            EnsureCanInitializeNewSave();
            state.WriteNativeValue(CountKey, 0);
            state.WriteNativeValue(PreviousKey, 0);
            state.WriteNativeValue(AvailabilityKey, 1);
        }

        internal void RestoreImported(short count)
        {
            var clamped = (uint)Math.Max(0, Math.Min((int)short.MaxValue, (int)count));
            state.WriteNativeValue(CountKey, clamped);
            state.WriteNativeValue(PreviousKey, clamped);
            state.WriteNativeValue(AvailabilityKey, 1);
        }
        public bool TryReadPrevious(out int previous)
        {
            previous = 0;
            if (!IsAvailable || !state.TryReadNativeValue(PreviousKey, out var value)) return false;
            if (value > short.MaxValue) throw new InvalidOperationException("Invalid original previous date neglect counter.");
            previous = (int)value;
            return true;
        }
        public bool TryIncrement(bool isReplay = false) //159→3ac8f8→499704→78a648
        {
            if (isReplay || !IsAvailable) return false;
            var current = Count;
            state.WriteNativeValue(PreviousKey, (uint)current);
            state.WriteNativeValue(CountKey, (uint)Math.Min(short.MaxValue, current + 1));
            return true;
        }
    }
}
