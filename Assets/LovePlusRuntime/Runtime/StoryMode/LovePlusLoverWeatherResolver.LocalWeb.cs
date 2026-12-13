using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverWeatherResolver
    {
        private static readonly byte[] WebSummaryTable =
            { 0,16,17,18,19,1,20,21,22,23,2,24,25,26,27,3,0,4,5,6,7,1,8,9,10,11,2,12,13,14,15,3 };
        //4af870 samples original time bands2..5:08,12,15,18. Its output indexes
        //TRB8700 and the Web weather icon, not the ordinary forecast native441.
        public static byte LocalWebSummary(DateTime date, bool? forcedSunnyCalendarDay)
        {
            var newYear = date.Month == 1 && date.Day <= 3;
            if (!newYear && !forcedSunnyCalendarDay.HasValue)
                throw new NotSupportedException("Local Web weather requires the actual Calendar owner.");
            var force = newYear || forcedSunnyCalendarDay == true;
            var a = ResolveWeather(date.Date.AddHours(8), force);
            var b = ResolveWeather(date.Date.AddHours(12), force);
            var c = ResolveWeather(date.Date.AddHours(15), force);
            var d = ResolveWeather(date.Date.AddHours(18), force);
            uint next; var combined = false;
            if (a == b)
            {
                if (c == d) { combined = true; next = c; }
                else next = a != c ? c : d;
            }
            else if (a == c) next = b;
            else
            {
                next = b != c && b != d ? c : b;
                combined = b == c || b == d || next == d;
            }
            return WebSummaryTable[a * 4 + next + (combined ? 16 : 0)];
        }
        public static byte[] LocalWebWeek(DateTime date, Func<DateTime,bool?> forcedSunnyCalendarDay)
        {
            if (forcedSunnyCalendarDay == null) throw new ArgumentNullException(nameof(forcedSunnyCalendarDay));
            var result = new byte[7];
            for (var i = 0; i < 7; i++)
            {
                var day = date.Date.AddDays(i);
                result[i] = LocalWebSummary(day, forcedSunnyCalendarDay(day));
            }
            return result;
        }
    }
}
