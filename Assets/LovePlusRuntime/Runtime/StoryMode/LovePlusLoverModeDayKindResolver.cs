using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Exact portable form of code.bin FUN_001ffb1c's RTM schedule-day
    /// classifier. Kinds 7..9, kind 10, and the school-holiday fallback are
    /// calendar predicates. Kind 10 uses the first/last entries from the same
    /// consecutive-holiday list produced by native Today::Rtm.
    /// </summary>
    public static class LovePlusLoverModeDayKindResolver
    {
        public const int FirstSpecialDayKind = 7;
        public const int LastSpecialDayKind = 10;

        public static int ResolveRegular(LovePlusOriginalCalendarDate date)
        {
            if (date == null)
            {
                throw new ArgumentNullException(nameof(date));
            }
            return (int)new DateTime(date.Year, date.Month, date.Day).DayOfWeek;
        }

        public static int Resolve(LovePlusOriginalCalendarDate date)
        {
            if (date == null)
            {
                throw new ArgumentNullException(nameof(date));
            }

            var calendar = new DateTime(date.Year, date.Month, date.Day);

            // FUN_003cd3f4 classes 1/2. Queries 119/120/125/126 use
            // today.btbl nth-Sunday rows plus one day, while query 114 uses
            // the same extended rule. Each result remains active for five
            // days: Monday through Friday.
            if (IsFiveDayBlock(calendar, 2, 4) ||
                IsFiveDayBlock(calendar, 5, 4) ||
                IsFiveDayBlock(calendar, 7, 1) ||
                IsFiveDayBlock(calendar, 10, 3) ||
                IsFiveDayBlock(calendar, 12, 2))
            {
                return 9;
            }

            // Today queries 47 and 32 respectively.
            if (calendar == NthWeekday(
                    calendar.Year,
                    9,
                    DayOfWeek.Sunday,
                    ordinal: 4))
            {
                return 7;
            }
            if (calendar == NthWeekday(
                    calendar.Year,
                    11,
                    DayOfWeek.Sunday,
                    ordinal: 3))
            {
                return 8;
            }

            // FUN_003cdfa0/FUN_003cfb5c populate a compact list with the first
            // day of every consecutive pair of weekends/school holidays.
            // Query 96 selects the final April entry; 97/98 select the first
            // and final May entries. The native month table limits April to
            // days 2..23 and excludes query 2 (April 20); May uses days 1..20.
            if (IsNativeDayKind10Date(calendar))
            {
                return 10;
            }

            // Application::Today::Rtm vtable +0x0c: school vacations and
            // public holidays use the Sunday action table (day kind 0).
            if (LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(calendar))
            {
                return 0;
            }

            return (int)calendar.DayOfWeek;
        }

        internal static bool IsNativeDayKind10Date(DateTime calendar)
        {
            var date = calendar.Date;
            if (date.Month == 4)
            {
                return date.Day == NativeConsecutiveHolidayBoundary(
                    date.Year,
                    month: 4,
                    first: false);
            }
            if (date.Month == 5)
            {
                var first = NativeConsecutiveHolidayBoundary(
                    date.Year,
                    month: 5,
                    first: true);
                var last = NativeConsecutiveHolidayBoundary(
                    date.Year,
                    month: 5,
                    first: false);
                return date.Day == first || date.Day == last;
            }
            return false;
        }

        private static int NativeConsecutiveHolidayBoundary(
            int year,
            int month,
            bool first)
        {
            var minimumDay = month == 4 ? 2 : 1;
            var maximumDay = month == 4 ? 23 : 20;
            var selected = 0;
            var previousCandidate = 0;
            for (var day = minimumDay; day <= maximumDay; day++)
            {
                var date = new DateTime(year, month, day);
                var candidate = date.DayOfWeek == DayOfWeek.Saturday ||
                    date.DayOfWeek == DayOfWeek.Sunday ||
                    LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(date);
                if (month == 4 && day == 20)
                {
                    candidate = false;
                }
                if (!candidate)
                {
                    continue;
                }
                if (previousCandidate + 1 == day)
                {
                    if (first)
                    {
                        return previousCandidate;
                    }
                    selected = previousCandidate;
                }
                previousCandidate = day;
            }
            return selected;
        }

        private static bool IsFiveDayBlock(
            DateTime calendar,
            int month,
            int sundayOrdinal)
        {
            var start = NthWeekday(
                calendar.Year,
                month,
                DayOfWeek.Sunday,
                sundayOrdinal).AddDays(1);
            return calendar >= start && calendar < start.AddDays(5);
        }

        private static DateTime NthWeekday(
            int year,
            int month,
            DayOfWeek dayOfWeek,
            int ordinal)
        {
            var first = new DateTime(year, month, 1);
            var offset = ((int)dayOfWeek - (int)first.DayOfWeek + 7) % 7;
            return first.AddDays(offset + (ordinal - 1) * 7);
        }
    }
}
