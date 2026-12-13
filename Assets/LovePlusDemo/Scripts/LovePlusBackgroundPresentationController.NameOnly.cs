using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusBackgroundPresentationController
    {
        public int ResolveNameOnly(short selector, bool generated, DateTime? clock)
        {
            if (generated) return selector;
            var contextMask = runtimeContextMask;
            if (clock.HasValue)
            {
                var season = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(clock.Value.Month);
                var period = LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(season, clock.Value.Hour);
                contextMask = (1u << season) | (0x10u << period);
            }
            return database.TryResolve(unchecked((uint)(int)selector), 0, 0, contextMask,
                new LovePlusBackgroundRuntimeState(roomStyle, state0, state1, state2), out var resolved)
                ? checked((int)resolved.Resource.background_id) : -1;
        }
    }
}
