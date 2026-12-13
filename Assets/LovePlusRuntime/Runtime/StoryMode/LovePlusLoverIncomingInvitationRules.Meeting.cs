using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverIncomingInvitationRules
    {
        //5d9b74, real-time mode. Calling-date record2 is a separate execution
        //task0x74, so this predicate alone must not enable a normal Date host.
        public static bool CanInviteMeeting(ScenarioGameState state, LovePlusLoverModeState lover, DateTime now)
        {
            if (state == null || lover?.Appointments == null) throw new ArgumentNullException();
            var main = lover.Appointments.MainDate;
            if (main?.Date != null && main.Date.Value.Date <= now.Date || lover.Appointments.Record(2).IsActive) return false;
            if (!new LovePlusLoverMailNotificationState(state).TryReadPrivateFlag(10, out var pending))
                throw new NotSupportedException("Meeting invitation mail owner is unavailable.");
            if (pending) return false;
            if (!new LovePlusLoverStatisticsState(state).TryReadCallingDateClock(out var days))
                throw new NotSupportedException("Meeting invitation Clock+90 is unavailable.");
            if (days < 2) return false;
            if (!new LovePlusLoverIncomingTelephoneState(state).TryReadDailyCounters(out var cooldown, out _, out _))
                throw new LovePlusLoverIncomingTelephoneState.UnavailableRecordException("Meeting invitation cooldown is unavailable.");
            if (cooldown != 0) return false;
            if (!lover.CharacterType.HasValue || !lover.Feeling.HasValue || !lover.Friendship.HasValue)
                throw new NotSupportedException("Meeting invitation relationship owner is unavailable.");
            return HasRequiredAbility(state,
                LovePlusLoverTelephoneRules.FeelingCategory(lover.CharacterType.Value, lover.Feeling.Value),
                (uint)lover.Friendship.Value, false);
        }
    }
}
