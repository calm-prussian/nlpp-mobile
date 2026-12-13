using System;
namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        public int ObserveTravelClock(DateTime clock)
        {
            if (IsReplay || HasActiveScript) throw new InvalidOperationException("Travel cannot roll its clock during a replay or an active script.");
            var day = Story.LoverCurrentDay;
            var elapsed = LovePlusLoverTravelClock.Observe(State, Progression, day, clock);
            Story.CommitLoverDay(day);
            if (HomeOpened) Refill(clock);
            return elapsed;
        }
    }
}
