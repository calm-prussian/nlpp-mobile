using System;
using System.Globalization;
using System.Linq;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusLoverDaySnapshot
    {
        public int schema = 1;
        public string date;
        public byte[] grades;
        public byte[] categories;
        public string observed_at;
        public string calendar_observed_at;
        public uint elapsed_days;
        public byte[] previous_grades;
        public byte[] previous_categories;
        public LovePlusLoverSchedulePlanSnapshot plan;
    }

    /// <summary>
    /// Current four native Action records (player context +60). These are
    /// outcomes, not the Friend planner's candidate/event directory.
    /// </summary>
    public sealed class LovePlusLoverDayState
    {
        private readonly byte[] grades;
        private readonly byte[] categories;
        private LovePlusLoverDayState(DateTime date, byte[] grades, byte[] categories)
        {
            Date = date.Date;
            this.grades = grades;
            this.categories = categories;
        }
        public DateTime Date { get; private set; }
        public LovePlusLoverSchedulePlanState Plan { get; private set; }
        //RTM previous observation, Clock+38/+3c (494e80).
        public DateTime? ObservedAt { get; private set; }
        //Shared calendar observation, Clock+28/+2c (494dc8). TripHome
        //advances this pair without touching the previous RTM observation.
        public DateTime? CalendarObservedAt { get; private set; }
        public uint ElapsedDays { get; private set; }
        private byte[] previousGrades;
        private byte[] previousCategories;
        public bool HasClockOwner => ObservedAt.HasValue;
        public bool IsEmpty => Enumerable.Range(0, 4).All(slot => Grade(slot) == 5 && Category(slot) == 0);
        // At Home, a processed ordinary action has already applied abilities
        // and any selected script has completed. Unknown special owners must
        // still use their own offline settlement path before rollover.
        public bool CanAdvanceClock => IsEmpty || Plan != null && Enumerable.Range(0, 4).All(slot =>
            Category(slot) == 0 || LovePlusLoverActionResolver.Supports(Plan.Record(slot).Action) &&
            Grade(slot) < 5 && Plan.Record(slot).EventProcessed != 0);
        public int Grade(int slot) => Plan?.Grade(RequireSlot(slot)) ?? grades[RequireSlot(slot)];
        public int Category(int slot) => Plan?.Record(RequireSlot(slot)).Category ?? categories[RequireSlot(slot)];

        // 4b5998 -> 4a3cec(vt+8=4a3974) -> 54a9c8 -> four
        // 1ffcec/200a40; then 54a5cc resets each action via vt+18.
        public static LovePlusLoverDayState CreateFresh(DateTime date) =>
            new LovePlusLoverDayState(date, new byte[] { 5, 5, 5, 5 }, new byte[4])
            { Plan = LovePlusLoverSchedulePlanState.CreateFresh() };

        public static LovePlusLoverDayState CreateFreshClock(DateTime observedAt) =>
            CreateImportedClock(observedAt, observedAt, 0);

        public static LovePlusLoverDayState CreateImportedClock(
            DateTime observedAt, DateTime calendarObservedAt, uint elapsedDays)
        {
            var result = CreateFresh(observedAt);
            result.ObservedAt = DateTime.SpecifyKind(observedAt, DateTimeKind.Unspecified);
            result.CalendarObservedAt = DateTime.SpecifyKind(calendarObservedAt, DateTimeKind.Unspecified);
            result.ElapsedDays = Math.Min(0x3fffffffu, elapsedDays);
            result.previousGrades = new byte[] { 5, 5, 5, 5 };
            result.previousCategories = new byte[4];
            return result;
        }

        internal void AdvanceSkipClockDays(uint days)
        {
            if (!HasClockOwner) throw new InvalidOperationException("Original Clock+24 is unavailable.");
            ElapsedDays = Math.Min(0x3fffffffu, unchecked(ElapsedDays + days));
        }

        //4c3b84 calls494dc8 only. Preserve494e80's RTM baseline, its
        //Action date and Current Diary until the actual RTM startup settles them.
        internal void ObserveTravelClock(DateTime observedAt)
        {
            if (!HasClockOwner) throw new InvalidOperationException("Travel needs the original observed clock owner.");
            CalendarObservedAt = DateTime.SpecifyKind(observedAt, DateTimeKind.Unspecified);
        }

        internal void ObserveClock(DateTime observedAt)
        {
            if (!ObservedAt.HasValue || observedAt < ObservedAt.Value)
                throw new InvalidOperationException("Lover RTC owner is unavailable or moved backwards.");
            CompleteClockObservation(observedAt, (observedAt.Date - ObservedAt.Value.Date).Days);
        }

        //4d10b8's effective delta advances Clock+24;4ce32c independently
        //copies previous Action only for a raw one-calendar-day difference.
        //A zero effective delta preserves the Action date even after rewind.
        internal void CompleteClockObservation(DateTime observedAt, int effectiveDays, bool discardPending = false)
        {
            if (!ObservedAt.HasValue || effectiveDays < 0)
                throw new InvalidOperationException("Original RTC day result is unavailable.");
            if (effectiveDays > 0)
            {
                if (!discardPending && !CanAdvanceClock)
                    throw new NotSupportedException("Pending Lover actions must settle before date rollover.");
                if ((observedAt.Date - ObservedAt.Value.Date).Days == 1)
                {
                    previousGrades = Enumerable.Range(0, 4).Select(slot => (byte)Grade(slot)).ToArray();
                    previousCategories = Enumerable.Range(0, 4).Select(slot => (byte)Category(slot)).ToArray();
                }
                for (var i = 0; i < 4; ++i) { grades[i] = 5; categories[i] = 0; }
                if (Plan != null) Plan = LovePlusLoverSchedulePlanState.CreateFresh();
                ElapsedDays = Math.Min(0x3fffffffu, unchecked(ElapsedDays + (uint)effectiveDays));
                Date = observedAt.Date;
            }
            ObservedAt = DateTime.SpecifyKind(observedAt, DateTimeKind.Unspecified);
            CalendarObservedAt = ObservedAt;
        }

        internal void SynchronizeClockForward(DateTime observedAt, int? effectiveDays = null)
        {
            if (!ObservedAt.HasValue || observedAt.Date <= ObservedAt.Value.Date || Plan == null || previousGrades == null || previousCategories == null)
                throw new InvalidOperationException("Original Action owners are unavailable for forward synchronization.");
            CompleteClockObservation(observedAt, effectiveDays ?? (observedAt.Date - ObservedAt.Value.Date).Days, true);
        }

        internal void ObserveClockRollback(DateTime observedAt)
        {
            if (!ObservedAt.HasValue || observedAt >= ObservedAt.Value)
                throw new InvalidOperationException("Expected an observed backward time.");
            if (observedAt.Date != Date)
            {
                if (Plan == null || previousGrades == null || previousCategories == null)
                    throw new NotSupportedException("Original current/previous Action owners are unavailable.");
                //4d10b8 Profile+62=0 calls both plans'54a8e8(4). It does
                //not settle pending actions, copy grades or refund Active.
                Plan = LovePlusLoverSchedulePlanState.CreateFresh();
                for (var i = 0; i < 4; i++)
                { grades[i] = previousGrades[i] = 5; categories[i] = previousCategories[i] = 0; }
                Date = observedAt.Date;
            }
            //Original Clock+24 and its time-deadline bank stay unchanged.
            //The next positive observation resumes accumulated RTC days.
            ObservedAt = DateTime.SpecifyKind(observedAt, DateTimeKind.Unspecified);
            CalendarObservedAt = ObservedAt;
        }

        internal void CommitPlan(LovePlusLoverSchedulePlanState plan)
        {
            if (Plan == null || plan == null)
                throw new InvalidOperationException("The saved Lover plan owner is unavailable.");
            Plan = LovePlusLoverSchedulePlanState.Restore(plan.CaptureSnapshot());
        }

        internal void RecordActionOutcome(int slot, byte category, byte grade)
        {
            RequireSlot(slot);
            if (grade > 4) throw new ArgumentOutOfRangeException(nameof(grade));
            if (Grade(slot) != 5)
                throw new InvalidOperationException("The Lover action has already settled.");
            if (Plan != null)
            {
                var row = Plan.Record(slot);
                if (row.Category != category)
                    throw new InvalidOperationException("The completed Lover action differs from its saved plan.");
                Plan.SetNativeSlotState(slot, grade, row.ActionLocked, row.ExternalLocked, row.EventProcessed);
            }
            categories[slot] = category;
            grades[slot] = grade;
        }

        public LovePlusLoverDaySnapshot CaptureSnapshot() => new LovePlusLoverDaySnapshot
        {
            date = Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            grades = Enumerable.Range(0, 4).Select(slot => (byte)Grade(slot)).ToArray(),
            categories = Enumerable.Range(0, 4).Select(slot => (byte)Category(slot)).ToArray(),
            plan = Plan?.CaptureSnapshot(),
            observed_at = ObservedAt?.ToString("O", CultureInfo.InvariantCulture), elapsed_days = ElapsedDays,
            calendar_observed_at = CalendarObservedAt?.ToString("O", CultureInfo.InvariantCulture),
            previous_grades = previousGrades == null ? null : (byte[])previousGrades.Clone(),
            previous_categories = previousCategories == null ? null : (byte[])previousCategories.Clone()
        };

        public static LovePlusLoverDayState Restore(LovePlusLoverDaySnapshot snapshot)
        {
            if (snapshot == null) return null; // Legacy absence is unknown.
            if (snapshot.schema != 1 || snapshot.grades?.Length != 4 || snapshot.categories?.Length != 4 ||
                snapshot.grades.Any(grade => grade > 5) ||
                !DateTime.TryParseExact(snapshot.date, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var date))
                throw new FormatException("Invalid Lover current-day action owner.");
            var result = new LovePlusLoverDayState(date, (byte[])snapshot.grades.Clone(), (byte[])snapshot.categories.Clone());
            result.Plan = LovePlusLoverSchedulePlanState.Restore(snapshot.plan);
            if (result.Plan != null && Enumerable.Range(0, 4).Any(slot =>
                result.Plan.Grade(slot) != snapshot.grades[slot] ||
                result.Plan.Record(slot).Category != snapshot.categories[slot]))
                throw new FormatException("Lover plan and day outcomes disagree.");
            if (snapshot.observed_at != null)
            {
                if (!DateTime.TryParseExact(snapshot.observed_at, "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var observed) ||
                    snapshot.elapsed_days > 0x3fffffff || snapshot.previous_grades?.Length != 4 ||
                    snapshot.previous_categories?.Length != 4 || snapshot.previous_grades.Any(value => value > 5))
                    throw new FormatException("Invalid Lover RTC owner.");
                result.ObservedAt = DateTime.SpecifyKind(observed, DateTimeKind.Unspecified);
                //Earlier portable saves only performed ordinary RTM updates,
                //which wrote both pairs together. Their one known clock is a
                //lossless migration; an absent RTC owner remains unknown.
                result.CalendarObservedAt = result.ObservedAt;
                if (snapshot.calendar_observed_at != null)
                {
                    if (!DateTime.TryParseExact(snapshot.calendar_observed_at, "O", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var calendarObserved))
                        throw new FormatException("Invalid Lover calendar observation.");
                    result.CalendarObservedAt = DateTime.SpecifyKind(calendarObserved, DateTimeKind.Unspecified);
                }
                result.ElapsedDays = snapshot.elapsed_days;
                result.previousGrades = (byte[])snapshot.previous_grades.Clone();
                result.previousCategories = (byte[])snapshot.previous_categories.Clone();
            }
            else if (snapshot.calendar_observed_at != null || snapshot.elapsed_days != 0 || snapshot.previous_grades != null || snapshot.previous_categories != null)
                throw new FormatException("Lover RTC data has no clock.");
            return result;
        }
        private static int RequireSlot(int slot) => slot >= 0 && slot < 4 ? slot :
            throw new ArgumentOutOfRangeException(nameof(slot));
    }
}
