using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverResultMailDelivery
    {
        private const uint TravelKindFlag = 0x04000885;
        private const uint TravelNoticeFlag = 0x0400069b;
        private const uint TravelReturnDaysFlag = 0x0400088e;
        private static readonly int[,] TravelBookingMail =
        {
            { 0x406, 0x407 }, { 0x4a0, 0x4a1 }, { 0x635, 0x636 }
        };
        private static readonly int[] TravelReminderDays = { 1, 2, 5, 7 };
        private static readonly int[,] TravelReminderMail =
        {
            { 0x414, 0x410, 0x40d, 0x40a },
            { 0x4ae, 0x4aa, 0x4a7, 0x4a4 },
            { 0x643, 0x63f, 0x63c, 0x639 }
        };
        private static readonly int[,] TravelReturnMail =
        {
            { 0x417, 0x418 }, { 0x4b1, 0x4b2 }, { 0x646, 0x647 }
        };
        private static readonly int[] TravelFollowupDays = { 7, 5, 3, 2, 1 };
        private static readonly int[,] TravelFollowupMail =
        {
            { 0x424, 0x423, 0x422, 0x421, 0x420 },
            { 0x4ba, 0x4b9, 0x4b8, 0x4b7, 0x4b6 },
            { 0x64f, 0x64e, 0x64d, 0x64c, 0x64b }
        };

        // 28171c runs after 27e744, before the ordinary category draw.
        private void DeliverRealtimeTravelMail(DateTime now, Func<int, bool, bool, bool> deliver)
        {
            var kind = (int)state.ReadU8Flag(TravelKindFlag);
            if (kind < 1 || kind > 3) return;
            var index = kind - 1;
            var trips = state.ReadU8Flag(TravelKindFlag + (uint)kind); // 7bd978
            var trip = progression.LoverMode.Appointments?.Record(3);
            var flags = new LovePlusLoverMailNotificationState(state);
            var girl = progression.LoverMode.GirlId;

            if (state.ReadBitFlag(TravelNoticeFlag) != 0)
                deliver(TravelBookingMail[index, trips == 0 ? 0 : 1], true, true);

            if (trip == null || !trip.TryReadNativeStatus(out _)) return;
            if (trip.IsActive)
            {
                if (!trip.Date.HasValue) return;
                var daysUntil = (trip.Date.Value.AddHours(-5).Date - now.AddHours(-5).Date).Days; // 70d024
                if (daysUntil <= 0 || kind == 1 && trips > 0 && deliver(0x403, true, true)) return;
                for (var slot = 0; slot < TravelReminderDays.Length; slot++)
                {
                    if (daysUntil > TravelReminderDays[slot]) continue;
                    if (deliver(TravelReminderMail[index, slot], true, true))
                        for (var later = slot + 1; later < TravelReminderDays.Length; later++)
                            flags.ObserveReceived(TravelReminderMail[index, later], girl, true);
                    return;
                }
                return;
            }

            if (!flags.TryReadPrivateFlag(62, out var specialNotice)) return;
            if (specialNotice)
            {
                // 002818e8 delivers 0x41f (missed travel appointment), not 0x403.
                if (!deliver(0x41f, false, false)) return;
                flags.ObservePrivateFlag(62, false);
            }
            else
            {
                var remaining = (int)state.ReadU8Flag(TravelReturnDaysFlag);
                if (remaining == 8)
                {
                    deliver(TravelReturnMail[index, trips > 1 ? 1 : 0], true, true);
                    return;
                }
                if (remaining != 0)
                {
                    var elapsed = 8 - remaining;
                    for (var slot = 0; slot < TravelFollowupDays.Length; slot++)
                    {
                        if (TravelFollowupDays[slot] > elapsed) continue;
                        if (deliver(TravelFollowupMail[index, slot], true, true))
                            for (var later = slot + 1; later < TravelFollowupDays.Length; later++)
                                flags.ObserveReceived(TravelFollowupMail[index, later], girl, true);
                        return;
                    }
                    return;
                }
            }

            // 281a24 clears 0x403 receipt history and the current trip fields.
            flags.ObserveReceived(0x403, girl, false);
            state.WriteU8Flag(TravelKindFlag, 0);
            state.WriteBitFlag(TravelNoticeFlag, 0);
            state.WriteU8Flag(TravelReturnDaysFlag, 0);
            LastPollChangedDelivery = true;
        }

        internal static void ObserveTravelReturnClock(ScenarioGameState state, DateTime clock)
        {
            if (state.ReadNativeValue(ClockKey) != 1) return;
            // 288968 writes the return deadline to the normal Mail+10 clock.
            WriteTime(state, ClockKey + 1, clock);
            WriteTime(state, ClockKey + 3, clock);
        }

        private void SettleMissedTravelAppointment(DateTime now)
        {
            var lover = progression.LoverMode;
            var appointments = lover.Appointments;
            var trip = appointments?.Record(3);
            if (trip == null || !trip.TryReadNativeStatus(out _) || !trip.IsActive ||
                !trip.Date.HasValue || now.Date <= trip.Date.Value.Date || !lover.Feeling.HasValue) return;

            // 4da78c-4da8b0: a day-late trip gets status 4, a notice and -192.
            // The Mail+10 baseline is the booked day at 23:59:59.999.
            var mailClock = trip.Date.Value.Date.AddDays(1).AddMilliseconds(-1);
            appointments.MarkMissed(3);
            new LovePlusLoverMailNotificationState(state).ObservePrivateFlag(62, true);
            ObserveTravelReturnClock(state, mailClock);
            lover.ApplyDateFeelingDelta(-192);
            LastPollChangedDelivery = true;
        }
    }
}
