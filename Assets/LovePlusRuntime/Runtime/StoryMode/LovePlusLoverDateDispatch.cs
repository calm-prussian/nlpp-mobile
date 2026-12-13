using System;

namespace LovePlus.Scenario
{
    public sealed class LovePlusLoverAppointmentEvent
    {
        internal LovePlusLoverAppointmentEvent(int slot, LovePlusLoverAppointmentRecord appointment, DateTime requestedAt)
        { Slot = slot; Appointment = appointment; RequestedAt = requestedAt; }
        public int Slot { get; }
        public LovePlusLoverAppointmentRecord Appointment { get; }
        public DateTime RequestedAt { get; }
        public int NativeEventType => 2;
        public int NativeEventSubtype => Slot == 2 ? 2 : 1;
        public int NativeExecutionTask => Slot == 2 ? 0x74 : 0x76;
    }

    /// <summary>Appointment -> RealTime descriptor bridge, not a DatePlayProcess
    /// implementation. A date descriptor intentionally has no fixed script token;
    /// DatePlayProcess selects the token for each stage through 3b1a94/40de6c.</summary>
    public static class LovePlusLoverDateDispatch
    {
        //4da218 idle Home update -> the same8d6ad4 descriptor as manual
        //4d95cc choice4. Midnight is the original immediate-meeting marker;
        //the automatic request does not use4daa54's separate departure window.
        public static bool ShouldAutoRequestAppointment(LovePlusLoverAppointmentState owner, DateTime now)
        {
            var calling = owner?.Record(2);
            return calling?.IsActive == true && now >= calling.Date.Value;
        }

        // 4b8630 message24 -> manager vtable+1c=3b365c. The original compares
        // full timestamps and gives slot2 priority on equality. This is a user
        // event request; this function does not invent an automatic due-time gate.
        public static LovePlusLoverAppointmentEvent SelectRequestedAppointment(
            LovePlusLoverAppointmentState owner, DateTime now)
        {
            if (owner == null) return null;
            var date = owner.MainDate;
            var call = owner.Record(2);
            if (call.IsActive && (date == null || call.Date.Value <= date.Date.Value))
                return new LovePlusLoverAppointmentEvent(2, call, now);
            if (date != null)
                return new LovePlusLoverAppointmentEvent(owner.Record(0).IsActive ? 0 : 1, date, now);
            return null;
        }

        // 4b8630 messages15/25 and 4ce354 write categories0x18/0x19 into the
        // four Action slots. 54b930 maps seven clock bands2..5 to action slots0..3.
        public static bool TryGetDateAction(LovePlusLoverAppointmentState owner,
            DateTime day, out int slot, out byte category)
        {
            if (owner?.MainDate?.Date?.Date == day.Date)
                return TryGetDateAction(owner, out slot, out category);
            slot = -1; category = 0; return false;
        }

        internal static bool TryGetDateAction(LovePlusLoverAppointmentState owner, out int slot, out byte category)
        {
            slot = -1; category = 0;
            var date = owner.MainDate?.Date;
            if (!date.HasValue) return false;
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(date.Value.Hour);
            if (band < 2 || band > 5) return false;
            slot = band - 2;
            category = owner.Record(1).IsActive ? (byte)0x19 : (byte)0x18;
            return true;
        }
    }
}
