using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverCalendar
    {
        //3cd094/3cdbec: these seven Today kinds are not the unrelated script
        //calendar descriptor indices consumed by TryMatches.
        public bool IsTodaySpecial(DateTime clock, uint selector)
        {
            if (selector < 1 || selector > 7) return false;
            if (selector == 7)
            {
                if (!anniversary.HasValue)
                {
                    if (girl < 0) return false;
                    throw new NotSupportedException("The actual Today anniversary clock is unknown.");
                }
                var start = anniversary.Value.Date;
                var date = clock.Date;
                if (date < start || date.Month == start.Month &&
                    date.Day == Math.Min(start.Day, DateTime.DaysInMonth(date.Year, date.Month))) return false;
                return date.Day == Math.Min(start.Day, DateTime.DaysInMonth(date.Year, date.Month));
            }
            var query = selector == 1 ? 74 : selector == 2 ? girl : selector == 3 ? 75 :
                selector == 4 ? 10 : selector == 5 ? 13 : 40;
            if (query < 0) return false;
            if (!TryIsDay(clock, query, out var value))
                throw new NotSupportedException("The actual Today special-day input is unknown.");
            return value;
        }
    }
}
