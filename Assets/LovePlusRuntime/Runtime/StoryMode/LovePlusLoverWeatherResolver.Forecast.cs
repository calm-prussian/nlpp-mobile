using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverWeatherResolver
    {
        //458674: independently seeded daily forecast, majority of08/12/15
        //weather plus the original20-percent uncertainty. Does not consume VM RNG.
        public static uint Forecast(DateTime date, bool? forcedSunnyCalendarDay)
        {
            if (!forcedSunnyCalendarDay.HasValue && !(date.Month == 1 && date.Day <= 3))
                throw new NotSupportedException("Forecast calendar owner is unavailable.");
            var force = forcedSunnyCalendarDay == true || date.Month == 1 && date.Day <= 3;
            var morning = ResolveWeather(date.Date.AddHours(8), force);
            var noon = ResolveWeather(date.Date.AddHours(12), force);
            var afternoon = ResolveWeather(date.Date.AddHours(15), force);
            var result = morning == noon || morning == afternoon ? morning : noon; //No majority retains noon.
            var random = new ForecastRandom((uint)(date.Year * 365 + date.Month * 30 + date.Day));
            random.Next(3); random.Next(3); //Original forecast icon variation draws.
            if (random.Next(100) < 20)
            {
                var winter = date.Month <= 2 || date.Month == 12;
                if (result == 0) result = 1;
                else if (result == 1)
                {
                    result = random.Next(4);
                    if (result == 3 && !winter) result = 2;
                }
                else if (result == 2) result = winter && random.Next(2) != 0 ? 3u : 1u;
                else if (result == 3) result = random.Next(2) == 0 ? 2u : 1u;
            }
            return result;
        }

        private sealed class ForecastRandom
        {
            private uint x, y, z, w;
            public ForecastRandom(uint seed)
            {
                unchecked { x=seed; y=x*0x6c078965u+1; z=y*0x6c078965u+1; w=z*0x6c078965u+1; }
            }
            public uint Next(uint bound)
            {
                unchecked
                {
                    var t=x^(x<<11); x=y; y=z; z=w;
                    w=w^(w>>19)^t^(t>>8); return w%bound;
                }
            }
        }
    }
}
