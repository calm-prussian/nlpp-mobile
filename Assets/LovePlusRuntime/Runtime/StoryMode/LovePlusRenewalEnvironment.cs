using System;

namespace LovePlus.Scenario
{
    /// <summary>3645f0 and361f9c with the original absent downloadable
    /// reputation owner (grade3/category-1). Map/date remain explicit inputs.</summary>
    public static partial class LovePlusRenewalEnvironment
    {
        public readonly struct Value
        {
            public int PersonEyeLevel { get; }
            public bool SpecialSpot { get; }
            internal Value(int eyes, bool special) { PersonEyeLevel = eyes; SpecialSpot = special; }
        }

        public static Value ResolveWithoutReputation(int backgroundSelector, DateTime date,
            Func<int, bool> calendarQuery, bool schoolHoliday,
            Func<DateTime, int, int> programme = null)
        {
            if (calendarQuery == null) throw new ArgumentNullException(nameof(calendarQuery));
            if (backgroundSelector >= 483 && backgroundSelector <= 485) return new Value(0, true);
            if (backgroundSelector == 489) return new Value(0, false);
            var mood = FindSpotMood(backgroundSelector, date, calendarQuery, schoolHoliday, programme);
            return mood == null ? new Value(2, false) : new Value(mood[8], mood[9] != 0);
        }
    }
}
