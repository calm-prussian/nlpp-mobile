using System;

namespace LovePlus.Scenario
{
    /// <summary>40625c +c4 is Quest Process. Reuses the original quest save owner.</summary>
    public static class LovePlusLoverQuestPredicates
    {
        // 40628c/246 ->728b6c: QuestProcess+94 records, flags bit1.
        public static bool AnyFinished(ScenarioGameState state, uint argument)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (argument == uint.MaxValue) return false; // Native list terminator.
            var set = LovePlusFriendQuestNativeTable.ActiveSet(unchecked((int)argument));
            if (set != null)
            {
                foreach (var id in set)
                    if (LovePlusFriendQuestState.IsFinished(state, id)) return true;
                return false;
            }
            return LovePlusFriendQuestState.IsFinished(state, argument < 179 ? (int)argument : 0);
        }

        // 72c27c returns the minimum age across the native group; no finished
        // records leave its original280-year sentinel102200. Comparisons use signed int32.
        public static int MinimumFinishedAge(ScenarioGameState state, uint argument, DateTime now)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var minimum = 102200;
            if (argument == uint.MaxValue) return minimum;
            var ids = LovePlusFriendQuestNativeTable.ActiveSet(unchecked((int)argument)) ??
                new[] { argument < 179 ? (int)argument : 0 };
            foreach (var id in ids)
            {
                if (!LovePlusFriendQuestState.IsFinished(state, id)) continue;
                if (!LovePlusFriendQuestState.TryGetCompletionDate(state, id, out var date))
                    throw new NotSupportedException("Finished quest has no saved native completion date: " + id);
                minimum = Math.Min(minimum, (int)(now - date).TotalDays);
            }
            return minimum;
        }

        public static bool AnyActive(ScenarioGameState state, uint argument)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (argument >= 1000 && argument <= 1002)
                return LovePlusFriendQuestState.AnyActive(state, (int)argument);
            // 3c5c08 aliases every out-of-range unsigned ID to record zero.
            return LovePlusFriendQuestState.IsActive(state, argument < 179 ? (int)argument : 0);
        }

        /// <summary>
        /// Returns false only when an active legacy record has no known deadline.
        /// An inactive record is a known false predicate for every operator.
        /// 251 uses signed whole days to deadline 23:59:59, truncating toward zero.
        /// </summary>
        public static bool TryEvaluateDeadline(ScenarioGameState state, uint argument,
            int currentGameDay, TimeSpan timeOfDay, uint expected, int operand, out bool result)
            => TryEvaluateDeadlineCore(state, argument, null, () => currentGameDay, timeOfDay, expected, operand, out result);

        internal static bool TryEvaluateDeadline(ScenarioGameState state, uint argument,
            DateTime currentDate, Func<int> legacyGameDay, uint expected, int operand, out bool result)
            => TryEvaluateDeadlineCore(state, argument, currentDate.Date, legacyGameDay, currentDate.TimeOfDay,
                expected, operand, out result);

        private static bool TryEvaluateDeadlineCore(ScenarioGameState state, uint argument,
            DateTime? currentDate, Func<int> legacyGameDay, TimeSpan timeOfDay, uint expected, int operand, out bool result)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            result = false;
            var id = argument < 179 ? (int)argument : 0;
            if (!LovePlusFriendQuestState.IsActive(state, id)) return true;
            int delta;
            if (currentDate.HasValue && LovePlusFriendQuestState.TryGetDeadlineDate(state, id, out var dueDate))
                delta = (int)(dueDate - currentDate.Value).TotalDays;
            else if (!LovePlusFriendQuestState.TryGetNativeDeadlineDifference(state, id, legacyGameDay(), out delta))
                return false;
            var actual = RemainingWholeDays(delta, timeOfDay);
            var value = unchecked((int)expected);
            switch (operand)
            {
                case 0: result = actual == value; break;
                case 1: result = actual != value; break;
                case 2: result = actual >= value; break;
                case 3: result = actual <= value; break;
                case 4: result = actual > value; break;
                case 5: result = actual < value; break;
            }
            return true;
        }

        public static int RemainingWholeDays(int calendarDayDifference, TimeSpan timeOfDay)
        {
            if (timeOfDay < TimeSpan.Zero || timeOfDay >= TimeSpan.FromDays(1))
                throw new ArgumentOutOfRangeException(nameof(timeOfDay));
            return checked((int)((calendarDayDifference * 86400L + 86399L - (long)timeOfDay.TotalSeconds) / 86400L));
        }
    }
}
