using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusFriendScheduleHistorySnapshot
    {
        public int previous_day = -1;
        public int[] previous_grades;
        public int pending_day = -1;
        public int[] pending_grades;
    }

    /// <summary>
    /// The grade portion of native shared owner +64 (previous ScheduleData).
    /// 4cdf24 copies current +60 with 54a178 before clearing it and advancing
    /// the day. A pending copy keeps Unity's cleared dream-boundary schedule
    /// available without publishing it before the original day-advance point.
    /// </summary>
    public sealed class LovePlusFriendScheduleHistoryState
    {
        private int[] previousGrades;
        private int[] pendingGrades;

        private LovePlusFriendScheduleHistoryState() { }

        public int PreviousDay { get; private set; } = -1;
        public int PendingDay { get; private set; } = -1;

        public static LovePlusFriendScheduleHistoryState CreateNew() =>
            new LovePlusFriendScheduleHistoryState
            {
                previousGrades = Enumerable.Repeat(LovePlusScheduleSlot.UnresolvedGrade, 4).ToArray()
            };

        public IReadOnlyList<int> ReadPreviousGrades(int currentDay) =>
            currentDay >= 0 && PreviousDay == currentDay - 1 && previousGrades != null
                ? Array.AsReadOnly(previousGrades) : null;

        public void StageCompletedDay(int completedDay, IReadOnlyList<int> grades)
        {
            if (completedDay < 0) throw new ArgumentOutOfRangeException(nameof(completedDay));
            var copy = CopyGrades(grades, "Completed schedule grades");
            if (copy == null) throw new ArgumentNullException(nameof(grades));
            if (pendingGrades != null && (PendingDay != completedDay || !pendingGrades.SequenceEqual(copy)))
                throw new InvalidOperationException("A different completed schedule is already pending day advance.");
            PendingDay = completedDay;
            pendingGrades = copy;
        }

        public bool CommitDayAdvance(int currentDay)
        {
            // Legacy dream checkpoints have no retained current-day record.
            // Keep it unknown; never manufacture a result from today's grades.
            if (pendingGrades == null) return false;
            if (currentDay != checked(PendingDay + 1))
                throw new InvalidOperationException("Pending schedule does not match the newly advanced day.");
            if (previousGrades != null && PreviousDay == PendingDay && !previousGrades.SequenceEqual(pendingGrades))
                throw new InvalidOperationException("The previous schedule cannot be overwritten by a different same-day result.");
            previousGrades = pendingGrades;
            PreviousDay = PendingDay;
            pendingGrades = null;
            PendingDay = -1;
            return true;
        }

        internal LovePlusFriendScheduleHistorySnapshot CaptureSnapshot() =>
            new LovePlusFriendScheduleHistorySnapshot
            {
                previous_day = PreviousDay,
                previous_grades = previousGrades?.ToArray(),
                pending_day = PendingDay,
                pending_grades = pendingGrades?.ToArray()
            };

        internal static LovePlusFriendScheduleHistoryState FromSnapshot(LovePlusFriendScheduleHistorySnapshot snapshot)
        {
            // Missing in older saves means unknown, not an inferred history.
            if (snapshot == null) return new LovePlusFriendScheduleHistoryState();
            if (snapshot.previous_day < -1 || snapshot.pending_day < -1 ||
                (snapshot.pending_day == -1) != (snapshot.pending_grades == null) ||
                snapshot.previous_grades == null && snapshot.previous_day != -1)
                throw new FormatException("Saved Friend schedule history has invalid day ownership.");
            return new LovePlusFriendScheduleHistoryState
            {
                PreviousDay = snapshot.previous_day,
                previousGrades = CopyGrades(snapshot.previous_grades, "Previous schedule grades"),
                PendingDay = snapshot.pending_day,
                pendingGrades = CopyGrades(snapshot.pending_grades, "Pending schedule grades")
            };
        }

        private static int[] CopyGrades(IReadOnlyList<int> grades, string label)
        {
            if (grades == null) return null;
            if (grades.Count != 4 || grades.Any(value => value < 0 || value > LovePlusScheduleSlot.UnresolvedGrade))
                throw new FormatException(label + " must contain four native grades in 0..5.");
            return grades.ToArray();
        }
    }
}
