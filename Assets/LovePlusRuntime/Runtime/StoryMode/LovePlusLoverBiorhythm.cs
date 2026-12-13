using System;

namespace LovePlus.Scenario
{
    /// <summary>3abc38/3e1b50/3e1b98. The anchor year is profile+38's accepted
    /// confession clock date, already persisted as Progression.ProfileConfessionDate.</summary>
    public static partial class LovePlusLoverBiorhythm
    {
        private static readonly int[] Periods = { 23, 28, 33, 38 };
        private static readonly int[] Thresholds = { -99, -70, -30, 0, 1, 31, 71, 100 };

        public static int Value(int birthMonth, int birthDay, DateTime profileConfessionDate, DateTime target, int axis)
        {
            if (axis < 0 || axis >= 4) throw new ArgumentOutOfRangeException(nameof(axis));
            // The profile encodes birthday with year2000, so February29 is valid.
            new DateTime(2000, birthMonth, birthDay);
            var day = birthMonth == 2 && birthDay == 29 && !DateTime.IsLeapYear(profileConfessionDate.Year) ? 28 : birthDay;
            var anchor = new DateTime(profileConfessionDate.Year, birthMonth, day);
            var elapsed = (int)(target.Date - anchor).TotalDays;
            // Preserve each original VFP float32 boundary before sinf and rounding.
            var angle = (float)((float)(elapsed * 6.2831855f) / Periods[axis]);
            var value = (float)(OriginalSine(angle) * 100f);
            return (int)(value >= 0.5f ? value + 0.5f : value <= -0.5f ? value - 0.5f : value);
        }

        // 69b584→632620 uses the original 256-row linear lookup, not libm sinf.
        // The difference is visible for long dates, before the integer rounding.
        private static float OriginalSine(float radians)
        {
            var index = (float)(radians * SineScale);
            var absolute = Math.Abs(index);
            while (absolute >= 65536f) absolute = (float)(absolute - 65536f);
            var whole = (uint)absolute;
            var offset = (int)(whole & 255) * 2;
            var fraction = (float)(absolute - (float)(whole & 65535));
            var value = (float)(SineTable[offset] + (float)(fraction * SineTable[offset + 1]));
            return index < 0 ? -value : value;
        }

        public static int Grade(int value)
        {
            for (var grade = 0; grade < Thresholds.Length; grade++) if (value < Thresholds[grade]) return grade;
            return 8;
        }

        public static int[] Grades(int birthMonth, int birthDay, DateTime profileConfessionDate, DateTime target)
        {
            var result = new int[4];
            for (var axis = 0; axis < 4; axis++) result[axis] = Grade(Value(birthMonth, birthDay, profileConfessionDate, target, axis));
            return result;
        }
    }
}
