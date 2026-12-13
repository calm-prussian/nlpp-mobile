using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodSession
    {
        // 264730 uses a 31-day month ring, not Gregorian elapsed days.
        public static uint QueryRecordedMealDate(int month, int day, int recordedMonth, int recordedDay)
        {
            if (recordedMonth == 0 || recordedDay == 0) return 100;
            var current = month * 31 + day;
            var previous = recordedMonth * 31 + recordedDay;
            if (current == previous) return 0;
            var distance = Math.Abs(current - previous);
            if (distance >= 186) distance = 372 - distance;
            if (current < previous) distance = -distance;
            distance = Math.Max(-100, Math.Min(100, distance));
            return distance < 0 ? 100u : (uint)distance;
        }

    }
}
