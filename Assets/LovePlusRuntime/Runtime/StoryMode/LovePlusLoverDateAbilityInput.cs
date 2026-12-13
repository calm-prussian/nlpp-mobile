using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Retail340ac8 heart input and43f458's empty-selection notice.</summary>
    public static class LovePlusLoverDateAbilityInput
    {
        public const ushort NoticeTable = 0x9e01;
        public const int NoticeEntry = 0;

        //Each visible heart represents its one-based grade. Tapping the current
        //last selected heart removes only that heart, not the entire row.
        public static int[] ClickHeart(int[] selected, IReadOnlyList<int> available, int axis, int oneBasedHeart)
        {
            Validate(selected, available);
            if (axis < 0 || axis >= 4) throw new ArgumentOutOfRangeException(nameof(axis));
            if (oneBasedHeart < 1 || oneBasedHeart > available[axis])
                throw new ArgumentOutOfRangeException(nameof(oneBasedHeart));
            var result = (int[])selected.Clone();
            result[axis] = selected[axis] == oneBasedHeart ? oneBasedHeart - 1 : oneBasedHeart;
            return result;
        }

        //Continuous horizontal drag across an ability row directly sets grade 0..available[axis].
        public static int[] SetGrade(int[] selected, IReadOnlyList<int> available, int axis, int grade)
        {
            Validate(selected, available);
            if (axis < 0 || axis >= 4) throw new ArgumentOutOfRangeException(nameof(axis));
            var clamped = Math.Max(0, Math.Min(available[axis], grade));
            var result = (int[])selected.Clone();
            result[axis] = clamped;
            return result;
        }

        //The notice returns to allocation. Only an entirely empty capacity may
        //confirm four zero grades without it; this method does not submit.
        public static bool RequiresSelectionNotice(int[] selected, IReadOnlyList<int> available)
        {
            Validate(selected, available);
            var selectedSum = 0;
            var availableSum = 0;
            for (var axis = 0; axis < 4; axis++)
            {
                selectedSum += selected[axis];
                availableSum += available[axis];
            }
            return selectedSum == 0 && availableSum != 0;
        }

        private static void Validate(int[] selected, IReadOnlyList<int> available)
        {
            if (selected == null || selected.Length != 4)
                throw new ArgumentException("Four selected grades are required.", nameof(selected));
            if (available == null || available.Count != 4)
                throw new ArgumentException("Four available grades are required.", nameof(available));
            for (var axis = 0; axis < 4; axis++)
            {
                if (available[axis] < 0 || available[axis] > 6)
                    throw new ArgumentOutOfRangeException(nameof(available));
                if (selected[axis] < 0 || selected[axis] > available[axis])
                    throw new ArgumentOutOfRangeException(nameof(selected));
            }
        }
    }
}
