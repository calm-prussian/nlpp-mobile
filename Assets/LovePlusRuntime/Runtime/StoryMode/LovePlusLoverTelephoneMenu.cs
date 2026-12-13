using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public enum LovePlusLoverTelephoneMenuAction
    {
        CallHistory, ReserveDate, ExtraDate, InviteOut, CancelDate, ChangeDate, ChangeTravel
    }

    /// <summary>Actual owners read by 29af24/29b0d0. Nullable records remain unknown;
    /// they must never be supplied as false merely because an old save lacks them.</summary>
    public sealed class LovePlusLoverTelephoneMenuInput
    {
        public DateTime Now;
        public LovePlusLoverAppointmentState Appointments;
        public bool IsSkipMode;
        public bool? HasCallHistory; // Telephone persistent record+28, not its flag bank.
        public bool? TelephoneFlag42;
        public bool? MeetingTaskBusy; // 54ae18(0) -> 200cbc, only read by 5d7058.
        public bool? HasEligibleExtraDateTicket; // Original category2 inventory / 5d45f8.
        // Future start-day candidates from original3cfb5c consecutive holiday pairs.
        // Null means the original calendar owner is absent (5d821c bypasses it).
        public int? RemainingTravelHolidays;
    }

    public sealed class LovePlusLoverTelephoneMenuEntry
    {
        public LovePlusLoverTelephoneMenuAction Action { get; }
        public string IconName { get; }
        public string TextName { get; }
        public int NativeSelection { get; }
        public int OutgoingType { get; }
        public bool AvailabilityKnown { get; }
        internal LovePlusLoverTelephoneMenuEntry(LovePlusLoverTelephoneMenuAction action,
            int icon, int text, int selection, int outgoing, bool known)
        {
            Action = action; IconName = "Sel_Icon_te" + icon.ToString("00") + "_RGBA4";
            TextName = "Sel_Tex_te" + text.ToString("00") + "_RGBA4";
            NativeSelection = selection; OutgoingType = outgoing; AvailabilityKnown = known;
        }
    }

    /// <summary>5d242c selects the no-date/date list; 29af24 and 29b0d0 append
    /// only eligible rows. The native main list has no outgoing9 conversation row.</summary>
    public static class LovePlusLoverTelephoneMenu
    {
        public static IReadOnlyList<LovePlusLoverTelephoneMenuEntry> Read(LovePlusLoverTelephoneMenuInput input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (input.Appointments == null) throw new NotSupportedException("Original telephone appointment owner is unavailable.");
            var result = new List<LovePlusLoverTelephoneMenuEntry>();
            var hasDate = input.Appointments.HasDate;
            var available = CanContact(input);
            Add(result, input.HasCallHistory, LovePlusLoverTelephoneMenuAction.CallHistory, 1, 1, 0, 0);
            if (!hasDate)
            {
                Add(result, available, LovePlusLoverTelephoneMenuAction.ReserveDate, 2, 2, 1, 2);
                Add(result, And(!input.IsSkipMode, And(available, input.HasEligibleExtraDateTicket)),
                    LovePlusLoverTelephoneMenuAction.ExtraDate, 3, 3, 2, 3);
            }
            var withinMeetingHours = input.Now.Hour >= 8 && (input.Now.Hour < 20 || input.Now.Hour == 20 && input.Now.Minute <= 50);
            Add(result, And(!input.IsSkipMode && withinMeetingHours, And(available, Not(input.MeetingTaskBusy))),
                LovePlusLoverTelephoneMenuAction.InviteOut, 4, 4, 6, 1);
            if (hasDate)
            {
                Add(result, available, LovePlusLoverTelephoneMenuAction.CancelDate, 6, 6, 3, 4);
                Add(result, And(!input.IsSkipMode && AtLeastThreeHours(input.Appointments.MainDate.Date.Value, input.Now), available),
                    LovePlusLoverTelephoneMenuAction.ChangeDate, 7, 7, 4, 5);
            }
            var trip = input.Appointments.Record(3);
            Add(result, And(!input.IsSkipMode && trip.IsActive && AtLeastThreeHours(trip.Date.Value, input.Now) &&
                (!input.RemainingTravelHolidays.HasValue || input.RemainingTravelHolidays.Value >= 2), available),
                LovePlusLoverTelephoneMenuAction.ChangeTravel, 8, 11, 8, 7);
            return result.AsReadOnly();
        }

        // 5d8f0c: Skip bypasses both time and flag42/travel gates. CalendarBusy
        // is a later call-script rejection, and is not a menu visibility gate.
        public static bool? CanContact(LovePlusLoverTelephoneMenuInput input)
        {
            if (input.IsSkipMode) return true;
            if (LovePlusLoverTelephoneRules.TimeBandForHour(input.Now.Hour) < 2) return false;
            return input.Appointments.Record(3).IsActive ? Not(input.TelephoneFlag42) : true;
        }

        private static bool AtLeastThreeHours(DateTime appointment, DateTime now) =>
            appointment.Ticks - now.Ticks >= 3 * TimeSpan.TicksPerHour;
        private static bool? Not(bool? value) => value.HasValue ? !value.Value : (bool?)null;
        private static bool? And(bool? left, bool? right) => left == false || right == false ? false :
            left.HasValue && right.HasValue ? true : (bool?)null;
        private static void Add(List<LovePlusLoverTelephoneMenuEntry> entries, bool? available,
            LovePlusLoverTelephoneMenuAction action, int icon, int text, int selection, int outgoing)
        {
            if (available == false) return;
            entries.Add(new LovePlusLoverTelephoneMenuEntry(action, icon, text, selection, outgoing, available.HasValue));
        }
    }
}
