using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        private const uint MeetingMailAcceptedKnown = AvailabilityKey + 1192;
        private const uint MeetingMailAcceptedValue = AvailabilityKey + 1193;
        private const uint CallingFeelingKnown = AvailabilityKey + 1160;
        private void InitializeCallingDateNewSave()
        {
            //498ffc constructs Date499c04+ac as2, independently of +a8 and+b4.
            state.WriteNativeValue(CallingFeelingKnown, 1);
            state.WriteNativeValue(MeetingMailAcceptedKnown, 1);
            state.WriteNativeValue(MeetingMailAcceptedValue, 0); //498ffc Date owner+b8.
            //DateStateKey is initialized to2 by the shared original constructor.
        }
        public bool TryReadMeetingMailAccepted(out bool accepted)
        {
            accepted = false;
            if (state.ReadNativeValue(MeetingMailAcceptedKnown) != 1 || !state.TryReadNativeValue(MeetingMailAcceptedValue, out var value)) return false;
            accepted = value != 0; return true;
        }
        //288e24 follows the RTM HomeDataWork+6c -> aggregate+10 Date499c04.
        public void RecordMeetingMailAccepted()
        {
            state.WriteNativeValue(MeetingMailAcceptedValue, 1);
            state.WriteNativeValue(MeetingMailAcceptedKnown, 1);
        }
        public bool TryReadCallingDateFeeling(out uint category)
        {
            category = 0;
            return (IsAvailable || state.ReadNativeValue(CallingFeelingKnown) == 1) && state.TryReadNativeValue(DateStateKey, out category);
        }
        //5d4864(appointments,1), after record2 gets status6 and its current clock.
        public void RecordCallingDateFeeling(uint category)
        {
            if (category >= 5) return;
            state.WriteNativeValue(DateStateKey, category);
            state.WriteNativeValue(CallingFeelingKnown, 1);
        }
    }
}
