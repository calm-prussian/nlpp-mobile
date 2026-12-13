using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Friend saved calendar +0x58, copied into schedule owner +0xe0.</summary>
    public static class LovePlusFriendModeDayKindResolver
    {
        public static int Resolve(LovePlusCalendarState calendar)
        {
            if (calendar == null) throw new ArgumentNullException(nameof(calendar));
            return calendar.FriendDayKind;
        }

        public static int ResolveNext(LovePlusCalendarState calendar, ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            // 4cdf24: pending forced date advances to Sunday; subsequent days
            // continue from that saved weekday, not from elapsed days or RTC.
            return LovePlusFriendModeNativeContract.ForcedDateFlags.Any(flag => state.ReadBitFlag(flag) != 0)
                ? 0 : (Resolve(calendar) + 1) % 7;
        }

        public static void AdvanceDay(LovePlusCalendarState calendar, ScenarioGameState state, bool isRetrospect = false)
        {
            var next = ResolveNext(calendar, state);
            calendar.AdvanceDay(next);
            var counter = new LovePlusProgressDayCounterState(state);
            if (counter.ReadNullable().HasValue) counter.Advance(1);
            else if (!isRetrospect) counter.ObserveFriendDay(calendar.Day);
        }
    }
}
