using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverCalendar
    {
        // 3cd404, with the selected-girl flag enabled by Today::Rtm.
        public int SchoolCalendarClass(DateTime date)
        {
            date = date.Date;
            if (date.Year < 1900 || date.Year > 2189) return 0;
            if (Window(date, Sunday(date.Year, 1, 4).AddDays(1), 6)) return 9;
            if (Window(date, Sunday(date.Year, 2, 3), 7)) return 7;
            if (Window(date, Sunday(date.Year, 4, 2).AddDays(1), 6) && !(girl == 2 && date.Day == 20)) return 4;
            if (Window(date, Sunday(date.Year, 6, 2).AddDays(1), 6)) return 5;
            if (girl == 0 && TryEvent(date.Year, 51, out var eventDate) && Window(date, eventDate, 7)) return 8;
            if (RequiredDay(date, 47)) return 3;
            if (RequiredDay(date, 32)) return 6;
            if (Window(date, Sunday(date.Year, 12, 3), 7)) return 10;
            if (RequiredDay(date, 119) || RequiredDay(date, 125)) return 1;
            if (RequiredDay(date, 120) || RequiredDay(date, 126) || RequiredDay(date, 114)) return 2;
            return 0;
        }

        // 1ffb1c selects the original action.btbl day row. This is distinct
        // from DayOfWeek and from the school-class descriptor above.
        public int ScheduleDayKind(DateTime date)
        {
            switch (SchoolCalendarClass(date))
            {
                case 1: case 2: return 9;
                case 3: return 7;
                case 6: return 8;
            }
            // Original queries150/151/152 are five days after the fourth
            // Sunday in March, July, August and December, respectively.
            if (date.Year >= 1900 && date.Year <= 2189)
                foreach (var month in new[] { 3, 7, 8, 12 })
                    if (Window(date.Date, Sunday(date.Year, month, 4).AddDays(1), 5)) return 10;
            // Today::Rtm virtual+0c ->3ca568/3ca580:115/121/127 then111.
            return RequiredDay(date, 115) || RequiredDay(date, 121) ||
                RequiredDay(date, 127) || RequiredDay(date, 111) ? 0 : (int)date.DayOfWeek;
        }

        private bool RequiredDay(DateTime date, int query)
        {
            if (!TryIsDay(date, query, out var match))
                throw new NotSupportedException("Original calendar query unavailable: " + query);
            return match;
        }
        private static bool Window(DateTime date, DateTime start, int days) => date >= start && date < start.AddDays(days);
        private static DateTime Sunday(int year, int month, int ordinal)
        {
            var first = new DateTime(year, month, 1);
            return first.AddDays(((7 - (int)first.DayOfWeek) % 7) + (ordinal - 1) * 7);
        }
    }
}
