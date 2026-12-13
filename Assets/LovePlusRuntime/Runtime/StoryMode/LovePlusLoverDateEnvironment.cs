using System;

namespace LovePlus.Scenario
{
    /// <summary>Verified ordinary appointment map/background inputs to3abcb0.</summary>
    public static partial class LovePlusLoverDateEnvironment
    {
        public static int CongestionFor(int appointmentSpot, int month, int hour)
        {
            if (month < 1 || month > 12 || hour < 0 || hour > 23) throw new ArgumentOutOfRangeException();
            if (!LovePlusLoverAppointmentCatalog.OriginalMapCongestion.TryGetValue(appointmentSpot, out var values))
                throw new NotSupportedException("DatePlay map is outside the original MapParam records.");
            return values[(month - 1) * 24 + hour];
        }

        public static int PatienceMinutes(int girl, int character, int feelingCategory,
            int appointmentSpot, int month, int scheduledHour, LovePlusLoverCalendar calendar)
        {
            var place = LovePlusLoverAppointmentCatalog.FindOriginalMap(appointmentSpot);
            // This apparently unusual date is literal 3abcb0→6022d0. Calendar
            // queries are evaluated for it, not for the actual appointment day.
            var synthetic = new DateTime(2011, month, 1, scheduledHour, 0, 0);
            var special = place.IsSpecialWithoutReputation(synthetic, query =>
            {
                //362ea4 keeps programme/season/month/Sunday matches when
                //the real Calendar pointer is NULL. Only its queries and
                //the Calendar-owned school-holiday condition are absent.
                if (calendar == null) return false;
                if (!calendar.TryIsDay(synthetic, query, out var result))
                    throw new InvalidOperationException("Original date environment query is unavailable: " + query);
                return result;
            }, calendar != null && LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(synthetic));
            return LovePlusLoverDateArrivalRules.PatienceMinutes(girl, character, feelingCategory,
                special, CongestionFor(appointmentSpot, month, scheduledHour));
        }

        public static uint RealTimeArrival(int girl, int character, int feeling, int appointmentSpot,
            DateTime scheduled, DateTime current, LovePlusLoverCalendar calendar)
        {
            // 3abf18 compares the current time of day with the appointment's
            // hour/minute; it intentionally does not add a calendar-day delta.
            var secondsLate = current.Hour * 3600 + current.Minute * 60 + current.Second -
                scheduled.Hour * 3600 - scheduled.Minute * 60;
            if (secondsLate < -300) return 0;
            var patience = PatienceMinutes(girl, character,
                LovePlusLoverTelephoneRules.FeelingCategory(character, feeling), appointmentSpot,
                current.Month, scheduled.Hour, calendar);
            return LovePlusLoverDateArrivalRules.RealTime(secondsLate, patience);
        }
    }
}
