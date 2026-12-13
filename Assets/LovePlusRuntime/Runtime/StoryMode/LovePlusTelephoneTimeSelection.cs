using System;

namespace LovePlus.Scenario
{
    /// <summary>Native126's3f9d5c/3f0b0c preparation and4a2a90 interval.
    /// Minutes are not clamped to a valid interval: a late current clock can
    /// leave the original lower bound past20:00, with no selectable time.</summary>
    public static class LovePlusTelephoneTimeSelection
    {
        public sealed class Window
        {
            public int MinimumMinutes { get; }
            public int MaximumMinutes { get; }
            public int InitialMinutes { get; }
            public int StepMinutes => 10;
            public bool HasChoices => MinimumMinutes <= MaximumMinutes;
            public bool Afternoon { get; }
            internal Window(int minimum, int maximum, int initial, bool afternoon)
            { MinimumMinutes = minimum; MaximumMinutes = maximum; InitialMinutes = initial; Afternoon = afternoon; }
            public DateTime MinimumTime(DateTime day) => day.Date.AddMinutes(MinimumMinutes);
            public DateTime InitialTime(DateTime day) => day.Date.AddMinutes(InitialMinutes);
            public bool Contains(int hour, int minute)
            {
                if (hour < 0 || hour > 23 || minute < 0 || minute > 59) return false;
                var value = hour * 60 + minute;
                return value >= MinimumMinutes && value <= MaximumMinutes &&
                    (value - MinimumMinutes) % StepMinutes == 0;
            }
        }

        /// <param name="explicitAfternoon">Null is argc0; any supplied word is
        /// the full last argument, tested for zero before byte storage.</param>
        /// <param name="isCalendarHoliday">Actual Calendar vtable+14. Null
        /// means its pointer is absent, not an unknown holiday observation.</param>
        public static Window Prepare(DateTime processClock, byte contextClockMode,
            LovePlusLoverAppointmentState schedule, uint? explicitAfternoon,
            Func<DateTime, bool> isCalendarHoliday = null)
        {
            var draft = schedule?.Draft;
            DateTime ReadDate()
            {
                if (draft == null || !draft.TryReadNativeDate(out var date))
                    throw new NotSupportedException("The actual time selector appointment date is unknown.");
                return date;
            }
            var afternoon = explicitAfternoon.HasValue ? explicitAfternoon.Value != 0 :
                contextClockMode != 0 && schedule != null && ReadDate().DayOfWeek != DayOfWeek.Sunday &&
                (isCalendarHoliday == null || !isCalendarHoliday(ReadDate()));
            var next = processClock.Hour * 60 + (processClock.Minute / 10 + 1) * 10;
            //3f0b0c's kind2 branch never writes child+85, retaining its ctor0.
            var immediate = schedule?.DraftKind == 2;
            var current = immediate || contextClockMode != 0 && schedule != null &&
                ReadDate().Date == processClock.Date;
            var minimum = current ? next : 8 * 60;
            var initial = current ? next : 12 * 60;
            afternoon &= !immediate;
            if (afternoon)
            {
                //4a2a90 tests the lower HOUR against16, not minutes<15:30.
                if (minimum / 60 < 16) minimum = 15 * 60 + 30;
                initial = minimum;
            }
            return new Window(minimum, 20 * 60, initial, afternoon);
        }
    }
}
