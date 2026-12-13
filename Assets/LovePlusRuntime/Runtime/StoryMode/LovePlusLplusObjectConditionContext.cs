using System;

namespace LovePlus.Scenario
{
    /// <summary>Additional 40628c branches present in condition_954*_program.
    /// The already verified type2 context supplies the shared predicate closure.</summary>
    public sealed class LovePlusLplusObjectConditionContext
    {
        private readonly LovePlusLplusVoiceConditionContext common;
        private readonly LovePlusLoverDreamProgressionInput input;
        private readonly LovePlusLoverAppointmentState appointments;
        private readonly DateTime clock;
        private readonly bool liveCalendar;

        public LovePlusLplusObjectConditionContext(ScenarioGameState state, LovePlusProgressionState progression,
            LovePlusPlayerProfile profile, LovePlusLoverDayState day, DateTime clock, byte action,
            Func<int> sharedLevel, bool liveCalendar)
        {
            this.clock = clock; this.liveCalendar = liveCalendar; appointments = progression.LoverMode.Appointments;
            common = new LovePlusLplusVoiceConditionContext(state, progression, profile, day, clock, action, sharedLevel);
            input = new LovePlusLoverDreamProgressionInput(progression, clock, scenarioState: state);
        }

        public bool Evaluate(LovePlusFriendConditionPredicate predicate)
        {
            var selector = predicate.Selector; var arg = predicate.Argument; var operand = predicate.Operand;
            switch (selector)
            {
                case 45:
                    return Compare((clock.Month + 9) % 12 / 3, arg, operand);
                case 71: case 72: case 73:
                    if (!input.TryRead(LovePlusLoverDreamField.RelationshipFeeling, selector - 71, out var feeling))
                        throw new NotSupportedException("Original L+ relationship feeling unavailable.");
                    return Compare(unchecked((short)feeling), unchecked((short)arg), operand);
                case 89:
                    var sum = 0;
                    for (var i = 0; i < 4; i++)
                    {
                        if (!input.TryRead(LovePlusLoverDreamField.Owner24Stat0Value, i, out var stat))
                            throw new NotSupportedException("Original L+ player ability unavailable.");
                        sum += unchecked((short)stat);
                    }
                    return Compare(unchecked((short)(sum >> 2)), unchecked((short)arg), operand);
                case 143:
                    if (arg != 8) return common.Evaluate(predicate);
                    return AppointmentMatches(0) || AppointmentMatches(1);
                default: return common.Evaluate(predicate);
            }
        }

        private bool AppointmentMatches(int slot)
        {
            var record = appointments.Record(slot);
            if (!record.IsActive || !record.Date.HasValue) return false;
            if (!liveCalendar) return slot == 0 && (record.IsGirlInvited || clock.DayOfWeek == DayOfWeek.Sunday);
            return (long)(clock - record.Date.Value).TotalDays == 0;
        }

        private static bool Compare(long actual, long expected, short operand)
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
