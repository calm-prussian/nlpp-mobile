using System;

namespace LovePlus.Scenario
{
    /// <summary>5d9e78: profile biorhythm calls24..28 and private per-band RNG.</summary>
    public static class LovePlusLoverIncomingBiorhythmRules
    {
        public static byte Select(ScenarioGameState state, LovePlusLoverModeState lover,
            LovePlusPlayerProfile profile, DateTime? confessionDate, DateTime now,
            Func<byte> previousMorningProcessed)
        {
            var record = new LovePlusLoverDateParentReturn(state);
            if (LovePlusLoverIncomingTelephoneState.Read(record, 18)) return 0;
            if (profile == null || !confessionDate.HasValue)
                throw new NotSupportedException("Incoming biorhythm profile clock is unavailable.");
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour);
            var appointment = lover.Appointments.MainDate;
            if (appointment?.IsActive == true)
            {
                var difference = appointment.Date.Value - now;
                if (difference.TotalHours < 2) return 0;
                if (difference.TotalDays < 1 && LovePlusLoverTelephoneRules.TimeBandForHour(appointment.Date.Value.Hour) == band) return 0;
            }
            if (!lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                throw new NotSupportedException("Incoming biorhythm relationship owner is unavailable.");
            var feeling = LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value);
            var grades = LovePlusLoverBiorhythm.Grades(profile.BirthMonth, profile.BirthDay, confessionDate.Value, now);
            var roll = DailyRoll((uint)(now.Year + now.Month + now.Day + (int)now.DayOfWeek + band));
            var axes = new[] { 0, 0, 1, 3, 2 };
            for (var index = 0; index < 5; index++)
            {
                var kind = (byte)(24 + index);
                if (LovePlusLoverIncomingTelephoneState.Read(record, 32 + index) ||
                    !LovePlusLoverTelephoneRules.IsIncomingTimeAllowed(kind, band)) continue;
                if (kind == 26 ? feeling != 4 : feeling < 3) continue;
                if (kind == 28 && (previousMorningProcessed == null || previousMorningProcessed() != 0)) continue;
                if (roll >= grades[axes[index]] * 5) continue;
                //Original5d59b0/59e8 compare the unadjusted24..28 against5.
                //They therefore write no counter and return0, never hitting
                //the positive grade cap. Preserve that shipped behavior.
                return kind;
            }
            return 0;
        }

        private static uint DailyRoll(uint seed)
        {
            unchecked
            {
                var x = seed; var y = x * 0x6c078965u + 1;
                var z = y * 0x6c078965u + 1; var w = z * 0x6c078965u + 1;
                var t = x ^ (x << 11);
                return (w ^ (w >> 19) ^ t ^ (t >> 8)) % 100;
            }
        }
    }
}
