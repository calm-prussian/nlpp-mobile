using System;

namespace LovePlus.Scenario
{
    /// <summary>RTM Home Context+96, retained until that Context is destroyed.
    /// It is independent of the recorded scene clock and the visible background.</summary>
    public sealed class LovePlusLoverHomeActionMap
    {
        public short? Value { get; private set; } = -1;

        public void Invalidate() => Value = null;
        public void RestoreObservation(short? value) => Value = value;

        public short? Observe(DateTime clock, LovePlusLoverDayState day)
        {
            var slot = LovePlusLoverScheduleDirectory.SlotAt(clock);
            //4b99b4 skips the entire category/grade/map update in slot4.
            if (slot == 4) return Value;
            if (day?.HasClockOwner != true || day.Date.Date != clock.Date || day.Plan == null)
                return Value = null;
            try
            {
                return Value = LovePlusLoverActionLocation.Resolve(day.Plan.Record(slot).Action);
            }
            catch (NotSupportedException)
            {
                //An unrestored full tuple is unknown, not a native -1/0.
                //Only a consumer requiring this field must reject the query.
                return Value = null;
            }
        }
    }
}
