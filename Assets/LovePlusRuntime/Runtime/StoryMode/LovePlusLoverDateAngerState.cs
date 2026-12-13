using System;

namespace LovePlus.Scenario
{
    /// <summary>Original date-statistics +24 bounded short owner (current+28).
    /// It is separate from date counts/evaluation and persists in the VM.</summary>
    public sealed class LovePlusLoverDateAngerState
    {
        public const uint AvailabilityKey = 0x4c530100;
        public const uint CountKey = AvailabilityKey + 1;
        public const uint PreviousKey = AvailabilityKey + 2;
        private readonly ScenarioGameState state;
        public LovePlusLoverDateAngerState(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        public bool IsAvailable => state.ReadNativeValue(AvailabilityKey) == 1 && state.TryReadNativeValue(CountKey, out _);
        public int Count
        {
            get
            {
                if (!IsAvailable) throw new InvalidOperationException("Original date anger counter is unavailable in this save.");
                var value = state.ReadNativeValue(CountKey);
                if (value > short.MaxValue) throw new InvalidOperationException("Invalid original date anger counter.");
                return (int)value;
            }
        }
        public void InitializeNewSave() //499c04→78a678, range0..32767
        {
            EnsureCanInitializeNewSave();
            state.WriteNativeValue(CountKey, 0);
            state.WriteNativeValue(PreviousKey, 0);
            state.WriteNativeValue(AvailabilityKey, 1);
        }
        internal void EnsureCanInitializeNewSave()
        {
            if (state.TryReadNativeValue(AvailabilityKey, out _) || state.TryReadNativeValue(CountKey, out _) ||
                state.TryReadNativeValue(PreviousKey, out _))
                throw new InvalidOperationException("Date anger counter or partial history already exists.");
        }
        public bool TryReadPrevious(out int previous)
        {
            previous = 0;
            if (!IsAvailable || !state.TryReadNativeValue(PreviousKey, out var value)) return false;
            if (value > short.MaxValue) throw new InvalidOperationException("Invalid original previous date anger counter.");
            previous = (int)value;
            return true;
        }

        //A new event cannot reconstruct an absent legacy cumulative count.
        //A known current can, however, establish previous on the real write.
        public bool TryIncrement(bool isReplay = false)
        {
            if (isReplay || !IsAvailable) return false;
            var current = Count;
            state.WriteNativeValue(PreviousKey, (uint)current);
            state.WriteNativeValue(CountKey, (uint)Math.Min(short.MaxValue, current + 1));
            return true;
        }
        public void Increment(bool isReplay) //158→3ac308→4996a8
        {
            if (isReplay) return;
            if (!TryIncrement()) throw new InvalidOperationException("Original date anger counter is unavailable in this save.");
        }
    }
}
