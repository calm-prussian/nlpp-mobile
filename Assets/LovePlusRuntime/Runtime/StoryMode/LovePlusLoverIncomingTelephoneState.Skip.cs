using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverIncomingTelephoneState
    {
        //4d28bc calls5d9158(manager,0,1) BEFORE rotating the simulated
        //weekday. Byte79 is a transient Skip manager field, supplied by that
        //actual owner; the shared telephone flags remain in this state.
        public byte AdvanceSkipDay(uint days, byte weekday, byte managerByte79)
        {
            if (weekday > 6) throw new ArgumentOutOfRangeException(nameof(weekday));
            if (!TryReadDailyCounters(out var invitation, out var alternative, out var counts))
                throw new UnavailableRecordException("Original telephone daily counters are unavailable.");
            var record = new LovePlusLoverDateParentReturn(state);
            record.ObserveTimeBand(7);
            invitation = days < invitation ? (byte)(invitation - days) : (byte)0;
            alternative = days < alternative ? (byte)(alternative - days) : (byte)0;
            for (var i = 0; i < 5; i++)
            {
                if (counts[i] == 0) record.SetFlag(32 + i, 0);
                else counts[i] = 0;
            }
            //mode0 preserves0/18/37/42/39 and does no RTC appointment-date
            //comparison. In particular it must not clear pending return calls.
            foreach (var bit in new[] { 21, 22, 23, 24, 41 }) record.SetFlag(bit, 0);
            ObserveDailyCounters(invitation, alternative, counts);
            return weekday == 0 ? (byte)0 : managerByte79;
        }
    }
}
