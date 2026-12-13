using System;

namespace LovePlus.Scenario
{
    /// <summary>Original5d96cc ordinary-date invitation qualification.</summary>
    public static partial class LovePlusLoverIncomingInvitationRules
    {
        public static bool CanInviteDate(ScenarioGameState state, LovePlusLoverModeState lover, DateTime now,
            Func<DateTime, bool> holiday, Func<DateTime, int, bool> calendar)
        {
            if (state == null || lover?.Appointments == null || holiday == null || calendar == null)
                throw new ArgumentNullException();
            var appointments = lover.Appointments;
            if (appointments.HasDate || appointments.Record(3).IsActive) return false;
            if (state.ReadNativeValue(LovePlusLoverStatisticsState.ClockCounterB8AvailableKey) != 1)
                throw new NotSupportedException("Incoming invitation requires the original days-since-date clock.");
            if (state.ReadNativeValue(LovePlusLoverStatisticsState.ClockCounterB8Key) < 2) return false;
            if (!new LovePlusLoverIncomingTelephoneState(state).TryReadDailyCounters(out _, out var cooldown, out _))
                throw new LovePlusLoverIncomingTelephoneState.UnavailableRecordException("Incoming invitation cooldown is unavailable.");
            if (cooldown != 0 || appointments.Record(0).Status > 3 || appointments.Record(1).Status > 3) return false;
            if ((now.DayOfWeek == DayOfWeek.Sunday || holiday(now)) &&
                LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour) != 2) return false;
            var schoolGate = state.ReadBitFlag(0x01000012) != 0 || state.ReadBitFlag(0x02000012) != 0 || state.ReadBitFlag(0x03000012) != 0;
            //5d3bb4 param3=1: holidays qualify only at offset0; future Sundays
            //remain eligible. Preserve this original bit-mask distinction.
            var first = 56;
            for (var offset = 0; offset < 56; offset++)
            {
                var day = now.AddDays(offset);
                if (day.DayOfWeek != DayOfWeek.Sunday && !(offset == 0 && holiday(day))) continue;
                var bands = LovePlusLoverAppointmentTime.PermittedBands(now, day, holiday(day),
                    state.ReadBitFlag(0x0400063c) != 0, appointments.Record(2),
                    band => LovePlusLoverTelephoneRules.IsCalendarBusy(band, query => calendar(day, query), false, schoolGate));
                if (bands == 0) continue;
                first = offset; break;
            }
            if (first > 6) return false;
            if (!lover.CharacterType.HasValue || !lover.Feeling.HasValue || !lover.Friendship.HasValue)
                throw new NotSupportedException("Incoming invitation relationship owner is unavailable.");
            var feeling = LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value);
            if (feeling >= 2)
                for (uint flag = 0x0400000e; flag <= 0x04000011; flag++)
                    if (state.ReadBitFlag(flag) != 0) return true;
            if (!HasRequiredAbility(state, feeling, (uint)lover.Friendship.Value, true)) return false;
            var statistics = new LovePlusLoverStatisticsState(state);
            var preferred = 0;
            for (var slot = 0; slot < 5; slot++)
            {
                if (!statistics.TryReadDateLocation(slot, out var spot, out _))
                    throw new NotSupportedException("Incoming invitation requires the original five recent date locations.");
                if (LovePlusLoverActivityStatistics.SpotPreference(spot, lover.GirlId, lover.CharacterType.Value) == 2)
                    preferred++;
            }
            return preferred < 2;
        }

        private static bool HasRequiredAbility(ScenarioGameState state, int feeling, uint friendship, bool date)
        {
            if (feeling < 3) return false;
            var level = LovePlusLoverFeelingTick.FriendshipLevel(friendship);
            var requiredCount = (level < 11 ? 1 : level < 21 ? 2 : 3) + (date ? 1 : 0);
            var grade = level < 5 || level >= 11 && level < 15 || level >= 21 && level < 25 ? 2 :
                level < 9 || level >= 11 && level < 19 || level >= 21 && level < 29 ? 3 : 4;
            if (grade == 2 && feeling < 4) return false;
            var abilities = new LovePlusPlayerAbilityState(state);
            var count = 0;
            for (var axis = 0; axis < 4; axis++)
                if (LovePlusLoverAppointmentCatalog.AbilityGrade(abilities.Get(axis)) >= grade) count++;
            return count >= requiredCount;
        }
    }
}
