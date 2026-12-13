using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>
    /// RtmRealTimeModeMenu (822060 + 58 -> 4d9b18) requests the mode-1
    /// Home music table with dayKind 7 and its actual observed clock.
    /// </summary>
    public static class LovePlusLoverHomeBgmResolver
    {
        public const uint NewYearSelector = 0x01000231u;
        public const uint SchoolHolidayDaytimeSelector = 0x0100029bu;
        public const uint SchoolHolidayNightSelector = 0x010002a3u;

        private static readonly uint[] requiredSelectors = BuildRequiredSelectors();

        public static IReadOnlyList<uint> RequiredSelectors => requiredSelectors;

        public static uint ResolveSelector(DateTime observedAt)
        {
            if (observedAt.Month == 1 && observedAt.Day <= 7)
            {
                return NewYearSelector;
            }

            var season = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(observedAt.Month);
            var night = LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(
                season, observedAt.Hour) == 2;
            if (LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(observedAt))
            {
                return night
                    ? SchoolHolidayNightSelector
                    : SchoolHolidayDaytimeSelector;
            }

            // Original 7d5fa0 / 7d6000: monthly daytime tracks and paired-month
            // nighttime tracks. Evening (time index 1) still uses daytime music.
            return night
                ? 0x0100029du + (uint)((observedAt.Month - 1) / 2)
                : 0x0100028fu + (uint)(observedAt.Month - 1);
        }

        private static uint[] BuildRequiredSelectors()
        {
            var result = new List<uint>
            {
                NewYearSelector,
                SchoolHolidayDaytimeSelector,
                SchoolHolidayNightSelector
            };
            for (var month = 0u; month < 12u; month++)
                result.Add(0x0100028fu + month);
            for (var pair = 0u; pair < 6u; pair++)
                result.Add(0x0100029du + pair);
            return result.ToArray();
        }
    }
}
