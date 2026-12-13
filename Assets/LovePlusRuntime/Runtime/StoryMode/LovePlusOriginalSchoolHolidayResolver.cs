using System;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Exact portable form of the original Today::Rtm school-holiday predicate
    /// used by FriendMode Home BGM selection.
    /// </summary>
    public static class LovePlusOriginalSchoolHolidayResolver
    {
        public static bool IsSchoolHoliday(DateTime calendar)
        {
            var date = calendar.Date;
            return IsSpringVacation(date) ||
                IsSummerVacation(date) ||
                IsWinterVacation(date) ||
                IsOriginalPublicHoliday(date);
        }

        private static bool IsSpringVacation(DateTime date)
        {
            var start = NthWeekday(
                date.Year,
                3,
                DayOfWeek.Saturday,
                ordinal: 3).AddDays(1);
            var end = new DateTime(date.Year, 4, 6);
            return date >= start && date <= end;
        }

        private static bool IsSummerVacation(DateTime date)
        {
            var start = NthWeekday(
                date.Year,
                7,
                DayOfWeek.Sunday,
                ordinal: 4);
            var endExclusive = new DateTime(date.Year, 9, 1);
            return date >= start && date < endExclusive;
        }

        private static bool IsWinterVacation(DateTime date) =>
            (date.Month == 12 && date.Day >= 22) ||
            (date.Month == 1 && date.Day <= 6);

        private static bool IsOriginalPublicHoliday(DateTime date)
        {
            if (IsOriginalPublicHolidayBaseDate(date))
            {
                return true;
            }

            // Today query 111 treats a Monday following a Sunday public
            // holiday as a substitute holiday.
            if (date.DayOfWeek == DayOfWeek.Monday &&
                date > DateTime.MinValue.Date &&
                IsOriginalPublicHoliday(date.AddDays(-1)))
            {
                return true;
            }

            // The original branch explicitly extends Golden Week when May 6
            // lands on Monday, Tuesday, or Wednesday.
            if (date.Month == 5 && date.Day == 6 &&
                (date.DayOfWeek == DayOfWeek.Monday ||
                 date.DayOfWeek == DayOfWeek.Tuesday ||
                 date.DayOfWeek == DayOfWeek.Wednesday))
            {
                return true;
            }

            // A Tuesday immediately before the autumnal equinox is the
            // original citizen-holiday bridge.
            var autumnalEquinoxDay = AutumnalEquinoxDay(date.Year);
            return autumnalEquinoxDay != 0 &&
                date.Month == 9 &&
                date.Day == autumnalEquinoxDay - 1 &&
                date.DayOfWeek == DayOfWeek.Tuesday;
        }

        private static bool IsOriginalPublicHolidayBaseDate(DateTime date)
        {
            if ((date.Month == 1 && date.Day == 1) ||
                (date.Month == 2 && date.Day == 11) ||
                (date.Month == 4 && date.Day == 29) ||
                (date.Month == 5 && date.Day >= 3 && date.Day <= 5) ||
                (date.Month == 11 && (date.Day == 3 || date.Day == 23)) ||
                (date.Month == 12 && date.Day == 23))
            {
                return true;
            }

            if (date == NthWeekday(date.Year, 1, DayOfWeek.Monday, ordinal: 2) ||
                date == NthWeekday(date.Year, 7, DayOfWeek.Monday, ordinal: 3) ||
                date == NthWeekday(date.Year, 9, DayOfWeek.Monday, ordinal: 3) ||
                date == NthWeekday(date.Year, 10, DayOfWeek.Monday, ordinal: 2))
            {
                return true;
            }

            var vernalEquinoxDay = VernalEquinoxDay(date.Year);
            if (vernalEquinoxDay != 0 &&
                date.Month == 3 &&
                date.Day == vernalEquinoxDay)
            {
                return true;
            }

            var autumnalEquinoxDay = AutumnalEquinoxDay(date.Year);
            return autumnalEquinoxDay != 0 &&
                date.Month == 9 &&
                date.Day == autumnalEquinoxDay;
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

        // ARM 0x003cd200, used by Today query 58.
        private static int VernalEquinoxDay(int year)
        {
            if (year < 1900 || year > 2099)
            {
                return 0;
            }

            switch (year & 3)
            {
                case 0:
                    return year <= 1956 ? 21 : year <= 2088 ? 20 : 19;
                case 1:
                    return year <= 1989 ? 21 : 20;
                case 2:
                    return year <= 2022 ? 21 : 20;
                case 3:
                    return year <= 1923 ? 22 : year <= 2055 ? 21 : 20;
                default:
                    throw new InvalidOperationException();
            }
        }

        // ARM 0x003cd0d0, used by Today query 59.
        private static int AutumnalEquinoxDay(int year)
        {
            if (year < 1900 || year > 2099)
            {
                return 0;
            }

            switch (year & 3)
            {
                case 0:
                    return year <= 2008 ? 23 : 22;
                case 1:
                    return year <= 1917 ? 24 : year <= 2041 ? 23 : 22;
                case 2:
                    return year <= 1946 ? 24 : year <= 2074 ? 23 : 22;
                case 3:
                    return year <= 1979 ? 24 : 23;
                default:
                    throw new InvalidOperationException();
            }
        }
    }
}
