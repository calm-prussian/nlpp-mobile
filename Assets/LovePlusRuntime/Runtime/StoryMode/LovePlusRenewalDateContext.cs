using System;

namespace LovePlus.Scenario
{
    public static class LovePlusRenewalDateContext
    {
        public static DateTime Clock(LovePlusLoverDateSession session)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            var clock = session.CurrentStage?.Clock ?? LovePlusLoverDateStageRules.Clock.FromDateTime(session.Entry.ExecutedAt);
            return new DateTime((int)clock.year, clock.month, clock.day, clock.hour, clock.minute, clock.second);
        }
        public static LovePlusRenewalOrdinaryContext Capture(LovePlusLoverDateSession session, LovePlusCoordinateAppearance visibleAppearance) =>
            Capture(session, LovePlusRenewalVoiceConditions.Capture(session.Date.CurrentBackground, Clock(session), visibleAppearance));

        // The caller supplies model/weather condition bits from the active
        // presentation (56d5e0 calls35f40c/35c4e0/7250e0/7252b0). They cannot be
        // inferred from a girl's identity or replaced by a synthetic zero.
        public static LovePlusRenewalOrdinaryContext Capture(LovePlusLoverDateSession session, uint touchConditionFlags)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));
            var date = Clock(session);
            var background = session.Date.CurrentBackground;
            var environment = LovePlusRenewalEnvironment.ResolveWithoutReputation(background, date, query =>
            {
                if (!session.Calendar.TryIsDay(date, query, out var value))
                    throw new NotSupportedException("Ordinary renewal calendar query is unavailable: " + query);
                return value;
            }, LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(date));
            var special = session.Date.CheckDateEffect(19) ? false :
                session.Date.CheckDateEffect(20) ? true : environment.SpecialSpot;
            var abilities = new LovePlusPlayerAbilityState(session.State);
            var total = 0;
            for (var axis = 0; axis < 4; axis++) total += LovePlusLoverDatePowerRules.Grade(abilities.Get(axis));
            return new LovePlusRenewalOrdinaryContext(environment.PersonEyeLevel, special,
                LovePlusRenewalAccidentBackground.Contains(background), date, total,
                session.Progression.LoverMode.Feeling.Value, touchConditionFlags);
        }
    }
}
