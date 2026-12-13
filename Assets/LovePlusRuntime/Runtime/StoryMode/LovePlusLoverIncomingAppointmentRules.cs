using System;

namespace LovePlus.Scenario
{
    /// <summary>Original5d7928, including higher-priority5d7134 late calls.</summary>
    public static class LovePlusLoverIncomingAppointmentRules
    {
        public static byte Select(ScenarioGameState state, LovePlusLoverModeState lover, DateTime now,
            Func<LovePlusLoverAppointmentRecord, int> patienceMinutes, Func<uint> forecast)
        {
            if (state == null || lover?.Appointments == null || patienceMinutes == null || forecast == null)
                throw new ArgumentNullException();
            var record = new LovePlusLoverDateParentReturn(state);
            bool Flag(int bit) => LovePlusLoverIncomingTelephoneState.Read(record, bit);
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            var ordinary = lover.Appointments.Record(0);
            var urgent = SelectLate(state, lover, now, patienceMinutes);
            if (urgent != 0) return urgent;
            if (Flag(39)) return 0;
            if (!lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                throw new NotSupportedException("Original incoming relationship owner is unavailable.");
            var feeling = LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value);
            var special = lover.Appointments.Record(1);
            if (special.IsActive)
            {
                var days = (special.Date.Value.Date - now.Date).Days;
                if (days <= 0) return 0;
                if (!Flag(2)) return 6;
                if (!Flag(3) && days >= 2) return 7;
                if (!Flag(4))
                {
                    var abilities = new LovePlusPlayerAbilityState(state);
                    var grades = 0;
                    for (var axis = 0; axis < 4; axis++)
                        grades += LovePlusLoverAppointmentCatalog.AbilityGrade(abilities.Get(axis));
                    if (grades > 19 && feeling == 4 && forecast() > 0) return 8;
                }
                if (!Flag(5) && days == 1) return 9;
                return 0;
            }
            if (!ordinary.IsActive) return 0;
            var until = (ordinary.Date.Value.Date - now.Date).Days;
            if (!Flag(6) && until == 1 && feeling == 4) return 10;
            if (!Flag(7) && until == 0 && feeling == 4 && band < 5) return 11;
            if (!Flag(8) && until >= 5 && feeling == 4) return 12;
            return 0;
        }

        public static byte SelectLate(ScenarioGameState state, LovePlusLoverModeState lover, DateTime now,
            Func<LovePlusLoverAppointmentRecord, int> patienceMinutes)
        {
            var record = new LovePlusLoverDateParentReturn(state);
            bool Flag(int bit) => LovePlusLoverIncomingTelephoneState.Read(record, bit);
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            var ordinary = lover.Appointments.Record(0);
            if (band >= 2 && band < 6)
            {
                if (ordinary.Status == 4 && ordinary.Date.Value.Date >= now.Date && !Flag(10)) return 16;
                if (ordinary.IsActive)
                {
                    var late = (int)(now - ordinary.Date.Value).TotalMinutes; //Signed division truncates toward0.
                    if (late > 0 && !Flag(9))
                    {
                        var patience = patienceMinutes(ordinary);
                        // Original VFP multiplies in binary32. Mono can retain an
                        // extended intermediate (20 * 1.2f becomes >24), so force
                        // the same rounding before comparing integer minutes.
                        if (late < RoundSingle(patience * 1.2f))
                        {
                            if (late >= patience) return 14;
                            if (late >= RoundSingle(patience * 0.7f)) return 13;
                        }
                    }
                }
            }
            return 0;
        }

        private static float RoundSingle(float value) => BitConverter.ToSingle(BitConverter.GetBytes(value), 0);

        //5d9224 before5d7928: current/previous Action category27..33 and
        //finished appointments in current/previous native band suppress calls.
        public static bool IsSuppressed(LovePlusLoverAppointmentState appointments,
            LovePlusLoverDayState day, DateTime now)
        {
            if (appointments == null || day == null || day.Date != now.Date)
                throw new NotSupportedException("Current native telephone action records are unavailable.");
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            foreach (var candidate in new[] { band, band - 1 })
            {
                var slot = candidate - 2;
                if (slot >= 0 && slot < 4)
                {
                    var category = day.Category(slot);
                    if (category >= 27 && category <= 33) return true;
                }
            }
            for (var slot = 0; slot < 4; slot++)
            {
                var appointment = appointments.Record(slot);
                if (appointment.Status == 6 &&
                    unchecked((uint)(band - LovePlusLoverTelephoneRules.TimeBandForHour(appointment.Date.Value.Hour))) < 2) return true;
            }
            return false;
        }
    }
}
