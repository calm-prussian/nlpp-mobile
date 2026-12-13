using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    /// <summary>
    /// Resolves the Demo host value returned by getSeason(128). Production behavior
    /// follows the portable game calendar; development UI may temporarily override it.
    /// </summary>
    public sealed class LovePlusScenarioSeasonControl
    {
        public const int Automatic = -1;
        public const int FirstSeason = 0;
        public const int LastSeason = 3;

        public int DebugOverride { get; private set; } = Automatic;
        public bool HasDebugOverride => DebugOverride != Automatic;

        public uint Resolve(LovePlusOriginalCalendarDate calendarDate)
        {
            if (HasDebugOverride)
            {
                return checked((uint)DebugOverride);
            }
            if (calendarDate == null)
            {
                throw new ArgumentNullException(nameof(calendarDate));
            }
            return checked((uint)calendarDate.SeasonIndex);
        }

        public void SetDebugOverride(int season)
        {
            if (season < FirstSeason || season > LastSeason)
            {
                throw new ArgumentOutOfRangeException(nameof(season));
            }
            DebugOverride = season;
        }

        public void UseGameCalendar()
        {
            DebugOverride = Automatic;
        }
    }
}
