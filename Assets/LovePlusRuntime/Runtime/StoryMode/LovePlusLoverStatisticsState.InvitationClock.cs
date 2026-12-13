using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        private const uint CallingDateClockAvailability = AvailabilityKey + 1152;
        private const uint CallingDateClockCurrent = CallingDateClockAvailability + 1;
        private const uint CallingDateClockPrevious = CallingDateClockAvailability + 2;

        private void InitializeInvitationClockNewSave()
        {
            //49a7b0 constructs Clock+8c: current+90, previous+94, range0..3fffffff.
            state.WriteNativeValue(CallingDateClockCurrent, 0);
            state.WriteNativeValue(CallingDateClockPrevious, 0);
            state.WriteNativeValue(CallingDateClockAvailability, 3);
        }

        public bool TryReadCallingDateClock(out uint days)
        {
            return TryReadInvitationClock(1, CallingDateClockCurrent, out days);
        }

        public bool TryReadCallingDatePreviousClock(out uint days)
        {
            return TryReadInvitationClock(2, CallingDateClockPrevious, out days);
        }

        private bool TryReadInvitationClock(uint mask, uint key, out uint days)
        {
            days = 0;
            var known = state.ReadNativeValue(CallingDateClockAvailability);
            if ((known & ~3u) != 0) throw new FormatException("Invalid invitation clock availability.");
            if ((known & mask) == 0 || !state.TryReadNativeValue(key, out var value)) return false;
            if (value > 0x3fffffff) throw new FormatException("Invalid original invitation clock scalar.");
            days = value; return true;
        }

        private void AdvanceInvitationClock(uint days)
        {
            if (!TryReadCallingDateClock(out var previous)) return;
            state.WriteNativeValue(CallingDateClockPrevious, previous);
            state.WriteNativeValue(CallingDateClockCurrent, Math.Min(0x3fffffffu, unchecked(previous + days)));
            state.WriteNativeValue(CallingDateClockAvailability, 3);
        }

        //Native1081: after Date4998d8 increments its short counter, the
        //independent Clock+8c setter records its old current then writes0.
        public void ResetInvitationClock()
        {
            var known = TryReadCallingDateClock(out var previous);
            if (known) state.WriteNativeValue(CallingDateClockPrevious, previous);
            state.WriteNativeValue(CallingDateClockCurrent, 0);
            state.WriteNativeValue(CallingDateClockAvailability, known ? 3u : 1u);
        }
    }
}
