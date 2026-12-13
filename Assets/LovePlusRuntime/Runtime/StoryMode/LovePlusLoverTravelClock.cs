using System;
namespace LovePlus.Scenario
{
    /// <summary>4c4f74 and494dc8 after TripHome has supplied its startup application
    /// absence owner. No RTM Action, inventory, diary, friendship or fashion tick.</summary>
    public static class LovePlusLoverTravelClock
    {
        public static int Observe(ScenarioGameState state, LovePlusProgressionState progression,
            LovePlusLoverDayState day, DateTime clock)
        {
            if (state == null || progression == null || day == null || !day.HasClockOwner)
                throw new InvalidOperationException("Travel clock requires the original shared owners.");
            var days = (clock.Date - day.CalendarObservedAt.Value.Date).Days;
            ApplyCounters(state, progression, day, clock, days);
            day.ObserveTravelClock(clock);
            if (days > 0)
                state.WriteU8Flag(0x0400083c, (uint)Math.Min(3, state.ReadU8Flag(0x0400083c) + (long)days));
            return days;
        }
        public static void ApplyCounters(ScenarioGameState state, LovePlusProgressionState progression,
            LovePlusLoverDayState day, DateTime clock, int elapsedDays)
        {
            //+38 is already the shared LoginDayCounter; its host baseline may
            //have advanced at login before this cloned travel transaction opens.
            progression.LoginDayCounter.TryObserveDate(clock);
            var statistics = new LovePlusLoverStatisticsState(state);
            statistics.AdvanceRtcAttendance(elapsedDays);
            if (elapsedDays <= 0) return;
            //All nine original scalar owners: TryAdvanceClockCounters holds
            //+10/+7c/+90/+a4/+b8/+cc/+e0/+f4; the shared current-day owner is+24.
            statistics.TryAdvanceClockCounters((uint)elapsedDays);
            day.AdvanceSkipClockDays((uint)elapsedDays);
        }
    }
}
