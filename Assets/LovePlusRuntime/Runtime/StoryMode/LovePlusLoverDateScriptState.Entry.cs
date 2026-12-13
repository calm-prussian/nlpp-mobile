using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        // code.bin7a2f78, read by3b01bc..3b0240. Keep the half-hour entries,
        // including the early/late caps, rather than deriving a new meal schedule.
        private static readonly sbyte[] EntryHunger = { 4, 3, 2, 2, 2, 2, 2, 4, 4, 4, 3, 2, 2, 3, 4, 3, 2, 2, 3, 4, 4, 3, 2, 2, 3, 4, 4 };

        /// <summary>The map/hunger assignments within3b0078, not its full
        /// initialization. executionTime is the event's RTC time; scheduled
        /// appointment hour/minute belong to a separate arrival owner.</summary>
        public void InitializeEntryLocationAndHunger(int mainMap, DateTime executionTime)
        {
            if (Stage != 0) throw new InvalidOperationException("Date entry fields must precede the first stage.");
            if (mainMap < short.MinValue || mainMap > short.MaxValue) throw new ArgumentOutOfRangeException(nameof(mainMap));
            var hour = executionTime.Hour;
            var index = hour < 8 ? 0 : hour >= 21 ? 26 : (hour - 8) * 2 + executionTime.Minute / 30;
            var next = EntryHunger[index];
            state.hunger_previous = state.hunger;
            state.hunger = next >= state.hunger_upper ? state.hunger_upper : next <= state.hunger_lower ? state.hunger_lower : next;
            state.main_map = (short)mainMap;
        }
    }
}
