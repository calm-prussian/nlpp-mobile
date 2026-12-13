using System;

namespace LovePlus.Scenario
{
    public static class LovePlusSkipWeather
    {
        private static readonly byte[,] Weather = { {70,15,15,0}, {80,10,10,0}, {70,15,15,0}, {60,20,5,15} };
        private static readonly byte[] Wind = {60,70,60,70};
        public static void Apply(ScenarioGameState state, DateTime date, uint elapsedDays)
        {
            var season = date.Month < 3 || date.Month == 12 ? 3 : date.Month < 6 ? 0 : date.Month < 9 ? 1 : 2;
            var band = new[] {5,8,12,15,18,21}; uint unit = 0;
            foreach (var hour in band) if (date.Hour >= hour) unit++;
            var random = Roll(unchecked(elapsedDays + unit));
            uint weather = 0; var threshold = 0;
            for (uint index = 0; index < 4; index++)
            { threshold += Weather[season,index]; if (random <= threshold) { weather = index; break; } }
            var wind = Roll(unchecked((uint)(date.Day + date.Year * 365 + date.Month * 30) + unit)) < Wind[season] ? 1u : 0u;
            state.NativeWeather.ChangeWeather(weather); state.NativeWeather.ChangeWind(wind);
        }
        private static uint Roll(uint seed)
        {
            unchecked
            {
                var y=seed*0x6c078965u+1;var z=y*0x6c078965u+1;var w=z*0x6c078965u+1;var t=seed^(seed<<11);
                return (w^(w>>19)^t^(t>>8))%100u;
            }
        }
    }
}
