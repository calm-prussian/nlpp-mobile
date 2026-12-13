using System;

namespace LovePlus.Scenario
{
    public static class LovePlusLoverDateStageRules
    {
        // The native expanded clock is copied byte-for-byte, including invalid
        // calendar fields. A value type prevents one stage mutating its input.
        [Serializable]
        public struct Clock
        {
            public uint year;
            public byte month, day, weekday, hour, minute, second;
            public ushort millisecond;

            public static Clock FromDateTime(DateTime value) => new Clock
            {
                year = (uint)value.Year, month = (byte)value.Month, day = (byte)value.Day,
                weekday = (byte)value.DayOfWeek, hour = (byte)value.Hour,
                minute = (byte)value.Minute, second = (byte)value.Second,
                millisecond = (ushort)value.Millisecond
            };
        }

        //3ab588: the captured game clock, never a fresh platform RTC read.
        public static Clock ScriptClock(Clock executedAt, int scheduledHour)
        {
            if (scheduledHour < 15 || scheduledHour > 17 || executedAt.month < 1 ||
                executedAt.month > 12 || executedAt.hour > 23) return executedAt;
            var season = executedAt.month / 3 % 4; //winter0 -> native table winter3
            var offset = (season == 0 ? 3 : season - 1) * 3;
            var dawn = LovePlusLoverDateStageClockTables.SeasonalHourThresholds[offset];
            var night = LovePlusLoverDateStageClockTables.SeasonalHourThresholds[offset + 2];
            if (executedAt.hour < dawn || executedAt.hour >= night)
            {
                executedAt.hour = (byte)(night - 1);
                executedAt.minute = 0;
            }
            return executedAt;
        }

        public static uint GetHour(Clock? processClock) => processClock.HasValue
            ? unchecked((uint)(sbyte)processClock.Value.hour) : 0u;

        //132 ->3b03e8 ->35f40c. Both functions convert the hour to a band;
        //the second conversion reduces the table choice to columns3 and0.
        public static uint Warmth(int backgroundWord, byte executionMonth, byte scheduledHour)
        {
            var background = unchecked((short)backgroundWord);
            var month = unchecked((sbyte)executionMonth);
            if (month < 1 || month > 12 || IsExcluded(background)) return 0;
            var column = unchecked((sbyte)scheduledHour) < 18 ? 3 : 0;
            return LovePlusLoverDateStageClockTables.Warmth[WarmthGroup(background) * 48 + (month - 1) * 4 + column];
        }

        public static int WarmthGroup(int background)
        {
            if ((background >= 97 && background <= 119) || background == 170 ||
                (background >= 300 && background <= 340)) return 2;
            if ((background >= 120 && background <= 132) || (background >= 341 && background <= 378)) return 1;
            return background >= 408 && background <= 452 ? 3 : 0;
        }

        public static bool IsExcluded(int background)
        {
            if ((background >= 467 && background <= 471) || background == 476 || background == 477 ||
                (background >= 479 && background <= 482) || (background >= 8000 && background <= 8005)) return false;
            if ((background >= 472 && background <= 475) || background == 478 || (background >= 483 && background <= 490)) return true;
            var index = background >= 0 && background <= 466 ? background :
                background >= 5000 && background <= 5170 ? background - 4533 : -1;
            return index >= 0 && LovePlusLoverDateStageClockTables.SpotParameterFlags[index] != 0;
        }
    }
}
