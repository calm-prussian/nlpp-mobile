using System;

namespace LovePlus.Scenario
{
    /// <summary>4d10b8's local day delta. The later4ce32c Action/Diary stage
    /// independently uses the unadjusted calendar difference.</summary>
    public static class LovePlusLoverClockDayAdvance
    {
        private const long MillisecondsPerDay = 86400000L;
        private const long NanosecondsPerDay = 86400000000000L;

        public static int Resolve(DateTime previous, DateTime target, LovePlusLoverDiaryDay currentDiary)
        {
            var raw = CalendarNanoseconds(Encode(previous), Encode(target)) / NanosecondsPerDay;
            if (previous.Hour >= 5) return unchecked((int)raw);
            //A missing portable live day is unknown, not evidence for an absent
            //native owner. A known empty summary head needs no other fields.
            if (currentDiary == null || !currentDiary.TryReadClockAdvanceHead(out var clock))
                throw new NotSupportedException("The original early-morning clock needs its live Diary summary head.");
            if (clock.HasValue)
            {
                var history = CalendarNanoseconds(unchecked((long)clock.Value), Encode(target)) / NanosecondsPerDay;
                if (history > raw) raw = history;
            }
            return unchecked((int)raw);
        }

        private static long Encode(DateTime value) => (value.Ticks - new DateTime(2000, 1, 1).Ticks) / TimeSpan.TicksPerMillisecond;
        private static long Midnight(long value)
        {
            var remainder = value % MillisecondsPerDay;
            if (remainder < 0) remainder += MillisecondsPerDay;
            return unchecked(value - remainder);
        }
        //70cf04 clears hour/minute/second/millisecond before the signed64
        //nanosecond multiply. Compare full signed64 day quotients before low32.
        private static long CalendarNanoseconds(long previous, long target) =>
            unchecked((Midnight(target) - Midnight(previous)) * 1000000L);
    }
}
