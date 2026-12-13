using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public interface ILovePlusLoverStudySessionConditionInput
    {
        bool TryHasStudySession(out bool result);
    }

    /// <summary>RTM extension40b7c0 selector223 ->2532a4. Five time-bank
    /// records are independent from bit/byte flags bearing the same IDs.</summary>
    public static class LovePlusLoverStudySessionQuery
    {
        public static int Count(ScenarioGameState state, uint? progressDay,
            DateTime date, LovePlusLoverCalendar calendar, bool ignoreFixedCapacity)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var count = CountFlags(state, progressDay);
            if (count == 0 || ignoreFixedCapacity) return count;
            if (calendar == null) throw new ArgumentNullException(nameof(calendar));
            var dayKind = calendar.ScheduleDayKind(date);
            // 2001ec/20016c clamp the non-action time-band4 to table slot3.
            var slot = Math.Min(3, LovePlusLoverScheduleDirectory.SlotAt(date));
            return count - LovePlusStoryActionContract.DaySlotCategories[dayKind][slot].Count(value => value == 20);
        }

        public static int CountFlags(ScenarioGameState state, uint? progressDay)
        {
            var count = 0;
            for (uint id = 0x04000000; id < 0x04000005; id++)
                if (LovePlusFriendTimeFlags.IsEnabledWithProgressDay(state, id, progressDay, 23, 0)) count++;
            return count;
        }
    }

    public sealed partial class LovePlusLoverDreamProgressionInput : ILovePlusLoverStudySessionConditionInput
    {
        // Context+b9 belongs to the calling RTM process. Unknown callers must
        // bind it explicitly before a nonempty time bank can be evaluated.
        public bool? IgnoreFixedStudySessionCapacity { get; set; }

        public bool TryHasStudySession(out bool result)
        {
            result = false;
            if (scenarioState == null || currentDay?.HasClockOwner != true) return false;
            var progressDay = new LovePlusProgressDayCounterState(scenarioState).ReadNullable();
            if (LovePlusLoverStudySessionQuery.CountFlags(scenarioState, progressDay) == 0) return true;
            if (!IgnoreFixedStudySessionCapacity.HasValue) return false;
            result = LovePlusLoverStudySessionQuery.Count(scenarioState, progressDay,
                currentDate, calendar, IgnoreFixedStudySessionCapacity.Value) > 0;
            return true;
        }
    }
}
