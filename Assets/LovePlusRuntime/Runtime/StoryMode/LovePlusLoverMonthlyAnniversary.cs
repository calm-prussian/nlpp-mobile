using System;

namespace LovePlus.Scenario
{
    /// <summary>Native399 ->410a70 and Today kind7. Uses the Profile+38 date
    /// copied by3cf844; this is distinct from calendar table query7.</summary>
    public static class LovePlusLoverMonthlyAnniversary
    {
        public static uint Evaluate(DateTime clock, DateTime? confession, bool realTime, bool friendMode)
        {
            if (!realTime || friendMode || !confession.HasValue) return 0;
            var date = clock.Date;
            if (Matches(date, confession.Value)) return 1;
            for (var offset = -3; offset <= 3; offset++)
                if (offset != 0 && Matches(date.AddDays(offset), confession.Value)) return 2;
            return 0;
        }

        private static bool Matches(DateTime date, DateTime confession)
        {
            if (date <= confession) return false;
            var annual = new DateTime(date.Year, confession.Month,
                Math.Min(confession.Day, DateTime.DaysInMonth(date.Year, confession.Month)))
                .AddTicks(confession.TimeOfDay.Ticks);
            if (date == annual) return false;
            return date.Day == Math.Min(confession.Day, DateTime.DaysInMonth(date.Year, date.Month));
        }

        public static void Configure(NativeCommandRegistry commands, Func<DateTime> scriptClock,
            DateTime? confession, bool realTime, bool friendMode)
        {
            if (commands == null || scriptClock == null) throw new ArgumentNullException();
            commands.Register(399, _ => ScenarioCommandResult.Completed(
                Evaluate(scriptClock(), confession, realTime, friendMode)), replace: true);
        }
    }
}
