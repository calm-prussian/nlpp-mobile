using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Read-only month navigation over the supported native calendar range.</summary>
    public sealed class LovePlusLoverCalendarMonth
    {
        public const int FirstYear = 1900;
        public const int LastYear = 2189;
        public DateTime Month { get; private set; }
        public DateTime SelectedDate { get; private set; }
        private readonly DateTime firstMonth;
        private readonly DateTime lastMonth;
        public bool CanMovePrevious => Month > firstMonth;
        public bool CanMoveNext => Month < lastMonth;

        public LovePlusLoverCalendarMonth(DateTime selectedDate, DateTime? first = null, DateTime? last = null)
        {
            var earliest = new DateTime(FirstYear, 1, 1);
            var latest = new DateTime(LastYear, 12, 1);
            firstMonth = first.HasValue ? MonthOf(first.Value) : earliest;
            lastMonth = last.HasValue ? MonthOf(last.Value) : latest;
            if (firstMonth < earliest || firstMonth > latest) throw new ArgumentOutOfRangeException(nameof(first));
            if (lastMonth < firstMonth || lastMonth > latest) throw new ArgumentOutOfRangeException(nameof(last));
            SelectDate(selectedDate);
        }

        public void SelectDate(DateTime date)
        {
            var month = MonthOf(date);
            if (month < firstMonth || month > lastMonth)
                throw new ArgumentOutOfRangeException(nameof(date));
            SelectedDate = DateTime.SpecifyKind(date.Date, DateTimeKind.Unspecified);
            Month = month;
        }

        private static DateTime MonthOf(DateTime date) => new DateTime(date.Year, date.Month, 1);

        public bool MoveMonth(int direction)
        {
            if (direction != -1 && direction != 1)
                throw new ArgumentOutOfRangeException(nameof(direction));
            if (direction < 0 ? !CanMovePrevious : !CanMoveNext) return false;
            var next = Month.AddMonths(direction);
            SelectDate(new DateTime(next.Year, next.Month,
                Math.Min(SelectedDate.Day, DateTime.DaysInMonth(next.Year, next.Month))));
            return true;
        }

        // UI navigation does not change the game's observed clock or create appointments.
        public IReadOnlyList<DateTime?> Cells()
        {
            var cells = new DateTime?[42];
            var offset = (int)Month.DayOfWeek;
            for (var day = 1; day <= DateTime.DaysInMonth(Month.Year, Month.Month); day++)
                cells[offset + day - 1] = new DateTime(Month.Year, Month.Month, day);
            return cells;
        }
    }
}
