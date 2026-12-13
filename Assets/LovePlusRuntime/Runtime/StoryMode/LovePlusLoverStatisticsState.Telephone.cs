using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        public const uint DeclinedInvitationPreviousE0Key = AvailabilityKey + 1080;
        private const uint DeclinedInvitationPreviousE0KnownKey = DeclinedInvitationPreviousE0Key + 1;

        //5d8a0c calls the Clock49a7b0 +dc bounded scalar setter: +e0
        //becomes0 while +e4 retains the previous current value.
        public void RecordDeclinedIncomingInvitation()
        {
            var known = IsAvailable && state.TryReadNativeValue(ClockCounterE0Key, out _);
            state.WriteNativeValue(DeclinedInvitationPreviousE0KnownKey, known ? 1u : 0u);
            if (known) state.WriteNativeValue(DeclinedInvitationPreviousE0Key, state.ReadNativeValue(ClockCounterE0Key));
            state.WriteNativeValue(ClockCounterE0Key, 0);
        }

        public bool TryReadDeclinedInvitationPreviousClock(out uint value)
        {
            value = 0;
            return state.ReadNativeValue(DeclinedInvitationPreviousE0KnownKey) == 1 && state.TryReadNativeValue(DeclinedInvitationPreviousE0Key, out value);
        }

        public const uint CancelledCallPreviousF4Key = AvailabilityKey + 1056;
        private const uint CancelledCallPreviousF4KnownKey = CancelledCallPreviousF4Key + 1;

        //5d6e44 resets Clock+f0 through its original bounded scalar setter.
        //The previous value lives at+f8, independently of the new current+f4.
        public void RecordCancelledDateCall()
        {
            var known = IsAvailable && state.TryReadNativeValue(ClockCounterF4Key, out _);
            state.WriteNativeValue(CancelledCallPreviousF4KnownKey, known ? 1u : 0u);
            if (known) state.WriteNativeValue(CancelledCallPreviousF4Key, state.ReadNativeValue(ClockCounterF4Key));
            state.WriteNativeValue(ClockCounterF4Key, 0);
        }

        public bool TryReadCancelledCallPreviousClock(out uint value)
        {
            value = 0;
            return state.ReadNativeValue(CancelledCallPreviousF4KnownKey) == 1 && state.TryReadNativeValue(CancelledCallPreviousF4Key, out value);
        }
    }
}
