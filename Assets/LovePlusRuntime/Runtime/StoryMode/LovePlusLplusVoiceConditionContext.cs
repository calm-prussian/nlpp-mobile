using System;

namespace LovePlus.Scenario
{
    /// <summary>40628c and1fb380 predicates reachable from the three original
    /// condition_040*_love_plus queries. The shared nibble is a separate owner.</summary>
    public sealed class LovePlusLplusVoiceConditionContext
    {
        private readonly ScenarioGameState state;
        private readonly LovePlusProgressionState progression;
        private readonly DateTime clock;
        private readonly LovePlusLoverCalendar calendar;
        private readonly LovePlusLoverDreamConditionContext common;
        private readonly Func<int> sharedLevel;
        private readonly bool liveCalendarContext;

        public LovePlusLplusVoiceConditionContext(ScenarioGameState state,
            LovePlusProgressionState progression, LovePlusPlayerProfile profile,
            LovePlusLoverDayState currentDay, DateTime clock, byte currentAction,
            Func<int> sharedLevel, bool liveCalendarContext = false)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.progression = progression ?? throw new ArgumentNullException(nameof(progression));
            this.clock = clock;
            this.sharedLevel = sharedLevel ?? throw new ArgumentNullException(nameof(sharedLevel));
            this.liveCalendarContext = liveCalendarContext;
            calendar = new LovePlusLoverCalendar(profile, progression.ProfileConfessionDate, progression.LoverMode.GirlId);
            var input = new LovePlusLoverDreamProgressionInput(progression, clock,
                bitFlagsAvailable: true, byteFlagsAvailable: true, scenarioState: state,
                playerProfile: profile, currentDay: currentDay, calendarEnabled: true)
            {
                CurrentActionCategory = currentAction, NativeClockTime = clock,
                IsFriendContext = false, IgnoreFixedStudySessionCapacity = liveCalendarContext
            };
            common = new LovePlusLoverDreamConditionContext(state, input);
        }

        public bool Evaluate(LovePlusFriendConditionPredicate predicate) =>
            Evaluate(predicate.Selector, predicate.Argument, predicate.AuxiliaryArgument, predicate.Operand);

        public bool Evaluate(short selector, uint argument, uint auxiliary, short operand)
        {
            switch (selector)
            {
                case 7: case 8:
                    if (!new LovePlusLoverStatisticsState(state).TryRead((uint)selector, 0, out var counter))
                        throw new NotSupportedException("Original attendance counter is unavailable.");
                    return Compare(counter, argument, operand);
                //1f5f58 binds the same hardware time to the context before querying.
                case 46: return common.Evaluate(35, argument, auxiliary, operand);
                case 50:
                    if (liveCalendarContext) return common.Evaluate(44, argument, auxiliary, operand);
                    var weekday = (uint)clock.DayOfWeek;
                    var holiday = weekday == 0;
                    var matchesDay = argument < 7 ? weekday == (argument == 6 ? 0 : argument + 1) :
                        argument == 7 ? !holiday && weekday != 6 : argument == 8 ? !holiday :
                        argument == 9 ? holiday || weekday != 6 : argument == 10 && holiday;
                    return matchesDay != (operand != 0);
                case 143:
                    switch (argument)
                    {
                        case 0:
                            var appointment = progression.LoverMode.Appointments.MainDate;
                            return appointment?.Date.HasValue == true && (appointment.Date.Value.Date - clock.Date).Days == 1;
                        case 1:
                            if (!new LovePlusLoverStatisticsState(state).TryRead(160, 0, out var days))
                                throw new NotSupportedException("Original clock+B8 is unavailable.");
                            return days == 1;
                        case 3: return common.Evaluate(38, 38, 2, operand);
                        case 4: return common.Evaluate(38, 38, 1, operand);
                        case 5:
                            if (!new LovePlusLoverGlobalEventHistory(state).TryAge(0, clock, out var age))
                                throw new NotSupportedException("Original global event history is unavailable.");
                            return age == 1;
                        case 6:
                            //7336a0 divides a day span by1e6;0x12 is a shift,
                            //not a count of days. The original queries tomorrow.
                            for (uint query = 0; query < 59; query++)
                            {
                                if (!calendar.TryIsDay(clock.Date.AddDays(1), (int)query, out var matches))
                                    throw new NotSupportedException("Original tomorrow calendar query is unavailable: " + query);
                                if (matches) return true;
                            }
                            return false;
                        case 7:
                            if (!new LovePlusLoverScriptDateHistory(state).TryMatchesAge(clock, auxiliary, out var matched))
                                throw new NotSupportedException("Original script date FIFO is unavailable.");
                            return matched;
                        default: throw new NotSupportedException("L+ predicate143 branch is outside the verified voice closure: " + argument);
                    }
                case 144:
                    var level = sharedLevel();
                    if (level < 0 || level > 15) throw new NotSupportedException("Original shared L+ level is unavailable.");
                    return (uint)level >= argument; //1fb380 ignores operand.
                default: return common.Evaluate(selector, argument, auxiliary, operand);
            }
        }

        private static bool Compare(uint actual, uint expected, short operand)
        {
            switch (operand)
            {
                case 0: return actual == expected;
                case 1: return actual != expected;
                case 2: return actual >= expected;
                case 3: return actual <= expected;
                case 4: return actual > expected;
                case 5: return actual < expected;
                default: return false;
            }
        }
    }
}
