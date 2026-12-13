using System;

namespace LovePlus.Scenario
{
    /// <summary>History4873ec +ffc eight uint days. 486e40 initializes -1;
    /// native853/487198 writes the real Clock+24, not a calendar ordinal.</summary>
    public sealed class LovePlusLoverEventTotalDays
    {
        private const uint Known = 0x4c510140;
        //A new observed write can establish one slot in a legacy save where
        //the original whole-bank initialization marker was never captured.
        private const uint ObservedSlots = Known + 9;
        private readonly ScenarioGameState state;
        public LovePlusLoverEventTotalDays(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        internal void RequireCanInitializeNewSave()
        {
            for (uint i = 0; i <= 9; i++)
                if (state.TryReadNativeValue(Known + i, out _))
                    throw new InvalidOperationException("Event day history or partial records already exist.");
        }
        public void InitializeNewSave()
        {
            RequireCanInitializeNewSave();
            for (uint i = 0; i < 8; i++) state.WriteNativeValue(Known + 1 + i, uint.MaxValue);
            state.WriteNativeValue(Known, 1);
        }
        public bool TryRead(uint index, out uint day)
        {
            day = uint.MaxValue;
            if (index >= 8) return true;
            if (state.ReadNativeValue(Known) != 1 &&
                (state.ReadNativeValue(ObservedSlots) & 1u << (int)index) == 0) return false;
            return state.TryReadNativeValue(Known + 1 + index, out day);
        }
        public void Record(uint index, uint currentElapsedDays)
        {
            if (index >= 8) return;
            if (state.ReadNativeValue(Known) != 1)
                throw new InvalidOperationException("Original event-day history is unavailable.");
            state.WriteNativeValue(Known + 1 + index, currentElapsedDays);
        }

        internal void RecordProgress(uint index, uint day)
        {
            if (index >= 8) return;
            state.WriteNativeValue(Known + 1 + index, day);
            if (state.ReadNativeValue(Known) != 1)
                state.WriteNativeValue(ObservedSlots, state.ReadNativeValue(ObservedSlots) | 1u << (int)index);
        }

        internal void RestoreImported(ReadOnlySpan<uint> days)
        {
            for (uint i = 0; i < 8; i++)
                state.WriteNativeValue(Known + 1 + i, i < (uint)days.Length ? days[(int)i] : uint.MaxValue);
            state.WriteNativeValue(Known, 1);
        }

        //Condition selector215 reads Context+28 (RTC Clock), even though
        //native853 writes from Process+70 (independent progress statistics).
        public bool Evaluate(uint category, uint days, uint currentElapsedDays)
        {
            uint previous = 0;
            if (category < 6 && !TryRead(category, out previous))
                throw new InvalidOperationException("Original event-day history is unavailable.");
            return previous == uint.MaxValue || currentElapsedDays >= previous && days < currentElapsedDays - previous;
        }

        public void Configure(NativeCommandRegistry commands, Func<uint> currentElapsedDays, byte replay = 0)
        {
            if (commands == null || currentElapsedDays == null) throw new ArgumentNullException();
            commands.Register(853, c =>
            {
                if (replay == 0 && c.Arguments.Count != 0)
                    Record(unchecked((byte)c.RequireLastArgument()), currentElapsedDays());
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            }, replace: true);
        }
    }
}
