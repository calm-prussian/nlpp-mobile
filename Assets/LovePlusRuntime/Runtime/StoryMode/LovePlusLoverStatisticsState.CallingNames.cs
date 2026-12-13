using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        // Conversation4916ac+38 is a separate uint bounded owner. In particular,
        // it is neither Quiz+14/+28 nor the Player quest-point owner+a4.
        private const uint CallingNameCountKnown = AvailabilityKey + 1184;
        private const uint CallingNameCountValue = AvailabilityKey + 1185;
        private const uint CallingNameCountPrevious = AvailabilityKey + 1186;

        private void InitializeCallingNameCountNewSave()
        {
            state.WriteNativeValue(CallingNameCountKnown, 1);
            state.WriteNativeValue(CallingNameCountValue, 0);
            state.WriteNativeValue(CallingNameCountPrevious, 0);
        }

        public bool TryReadCallingNameCount(out uint value)
        {
            value = 0;
            return state.ReadNativeValue(CallingNameCountKnown) == 1 && state.TryReadNativeValue(CallingNameCountValue, out value);
        }
    }
}
