using System;

namespace LovePlus.Scenario
{
    /// <summary>Common3f1700 completion. Its history owner is shared with
    /// DatePlay, but neither its player writes nor archive require a date.</summary>
    public static class LovePlusRenewalKissCompletion
    {
        public static void Record(ScenarioGameState state, LovePlusPlayerActiveState playerActive,
            int capturedBackground, byte kind, DateTime clock, bool replay)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (playerActive != null)
            {
                LovePlusLegacyKissPlayerState.RecordAttempt(state);
                playerActive.RecordDailyEvent(0);
                LovePlusCallingNameKissCounters.Record(state, capturedBackground, kind);
                var spot = unchecked((int)LovePlusMapBackgroundRules.MainMap(unchecked((uint)capturedBackground)));
                new LovePlusLoverStatisticsState(state).TryRecordContactAtSpot(spot);
            }
            if (!replay)
                new LovePlusLoverDateArchiveHistory(state).Append(1,
                    LovePlusLoverDateStageRules.Clock.FromDateTime(clock), false);
        }
    }
}
