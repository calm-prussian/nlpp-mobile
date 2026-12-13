using System;

namespace LovePlus.Scenario
{
    /// <summary>3ad39c / 458510 / 458cac, with the original private seeded RNG.</summary>
    public static partial class LovePlusLoverWeatherResolver
    {
        private static readonly byte[,] MonthlyWeather =
        {
            { 60, 25, 5, 10 }, { 60, 20, 5, 15 }, { 70, 20, 10, 0 },
            { 70, 20, 10, 0 }, { 70, 20, 10, 0 }, { 40, 20, 40, 0 },
            { 70, 20, 10, 0 }, { 80, 10, 10, 0 }, { 80, 10, 10, 0 },
            { 70, 15, 15, 0 }, { 70, 20, 10, 0 }, { 70, 10, 5, 15 }
        };
        private static readonly byte[] MonthlyWind = { 70, 70, 70, 60, 70, 60, 70, 70, 60, 70, 70, 70 };
        private static readonly int[] HourBoundaries = { 5, 8, 12, 15, 18, 21 };

        // 5d2a94's calendar-special predicate must be supplied by its owner.
        // Unknown calendar state is not equivalent to a normal day.
        public static bool TryResolve(DateTime date, bool? forcedSunnyCalendarDay,
            out LovePlusNativeDateWeatherState result, out uint wind)
            => TryResolveDateEntry(date, date, forcedSunnyCalendarDay, out result, out wind);

        //3ad39c: the date/seconds come from execution RTC, the hour/minute
        //from the appointment. Baseline's late-hour branch retains execution hour.
        public static bool TryResolveDateEntry(DateTime executedAt, DateTime scheduledAt,
            bool? forcedSunnyCalendarDay, out LovePlusNativeDateWeatherState result, out uint wind)
        {
            result = null;
            wind = 0;
            var date = new DateTime(executedAt.Year, executedAt.Month, executedAt.Day,
                scheduledAt.Hour, scheduledAt.Minute, executedAt.Second);
            var newYear = date.Month == 1 && date.Day <= 3;
            if (!newYear && !forcedSunnyCalendarDay.HasValue) return false;
            var force = newYear || forcedSunnyCalendarDay == true;
            var weather = ResolveWeather(date, force);
            var nextHour = scheduledAt.Hour < 12 ? 12 : scheduledAt.Hour < 15 ? 17 : scheduledAt.Hour <= 17 ? 20 : executedAt.Hour;
            var next = new DateTime(date.Year, date.Month, date.Day, nextHour, 0, date.Second);
            result = new LovePlusNativeDateWeatherState
            {
                selected = weather,
                baseline = ResolveWeather(next, force)
            };
            // The ARM branches at 458da0..458dcc really yield 1 below the
            // first threshold, otherwise 0. Do not repair the native quirk.
            wind = PrivateRoll(date) < MonthlyWind[date.Month - 1] ? 1u : 0u;
            return true;
        }

        public static bool TryApply(ScenarioGameState state, DateTime date, bool? forcedSunnyCalendarDay)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (!TryResolve(date, forcedSunnyCalendarDay, out var resolved, out var wind)) return false;
            state.NativeWeather.date = resolved;
            state.NativeWeather.ChangeWind(wind);
            state.NativeWeather.ChangeWeather(resolved.Weather);
            return true;
        }

        private static uint ResolveWeather(DateTime date, bool force)
        {
            if (force) return 0;
            var roll = PrivateRoll(date);
            var sum = 0;
            for (uint index = 0; index < 4; index++)
            {
                sum += MonthlyWeather[date.Month - 1, index];
                if (roll <= sum) return index;
            }
            return 0;
        }

        private static uint PrivateRoll(DateTime date)
        {
            var band = 0;
            while (band < HourBoundaries.Length && date.Hour >= HourBoundaries[band]) band++;
            unchecked
            {
                var x = (uint)(date.Day + date.Year * 365 + date.Month * 30 + band);
                var y = x * 0x6c078965u + 1;
                var z = y * 0x6c078965u + 1;
                var w = z * 0x6c078965u + 1;
                var t = x ^ (x << 11);
                return (w ^ (w >> 19) ^ t ^ (t >> 8)) % 100u;
            }
        }
    }
}
