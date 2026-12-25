using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusSkipMailEventSources
    {
        private readonly DateTime realtimeClock;
        private readonly LovePlusLoverCalendar realtimeCalendar;
        private readonly LovePlusLoverSchedulePlanState realtimeSchedule;
        private readonly uint? realtimeRelationshipDaysOverride;
        private readonly Action markChanged;

        internal LovePlusSkipMailEventSources(ScenarioGameState state, LovePlusProgressionState progression,
            DateTime clock, LovePlusLoverCalendar calendar, LovePlusLoverSchedulePlanState schedule,
            Func<int, int, bool, LovePlusFriendMail> deliver,
            Func<int, int, int> select, Action<int, int> submitRequest, Action markChanged,
            uint? relationshipDaysOverride = null)
        {
            stateOverride = state;
            progressionOverride = progression;
            realtimeClock = clock;
            realtimeCalendar = calendar;
            realtimeSchedule = schedule;
            realtimeRelationshipDaysOverride = relationshipDaysOverride;
            this.deliver = deliver;
            this.select = select;
            this.submitRequest = submitRequest;
            this.markChanged = markChanged;
        }

        internal void ProduceRealtimePersonalityNotice()
        {
            if (!ProducePersonalityNotice()) return;
            State.WriteU8Flag(0x0400021f, 0);
            markChanged();
        }

        internal void ProduceRealtimeFlagNotices() => ProduceFlagNotices();

        private bool HasDownloadedReceiptSnapshot()
        {
            for (uint word = 0; word < LovePlusDownloadedSpotEventState.SourceSize / 4; word++)
                if (!State.TryReadNativeValue(LovePlusDownloadedSpotEventState.KnownKey + 1 + word, out _)) return false;
            for (var offset = 0x425c; offset < 0x426e; offset++)
                if (!TryReadMailByte(offset, out _)) return false;
            return true;
        }

        internal void ProduceRealtimeBandNotices()
        {
            ProduceRealtimeAppointmentReminders();
            if (TryReadMailByte(0x4123, out _)) ProduceRequest();
            if (KnownPrivate(0x3a) == true) { submitRequest(15, Girl); Flags.ObservePrivateFlag(0x3a, false); markChanged(); }
            if (KnownPrivate(0x3b) == true) { submitRequest(16, Girl); Flags.ObservePrivateFlag(0x3b, false); markChanged(); }
            ProduceRelationshipNotices(realtimeClock);
            ProducePeriodicNotices();
        }

        internal void ProduceRealtimeRelationshipFollowups()
        {
            var appointments = Lover.Appointments;
            var first = appointments?.Record(0);
            var second = appointments?.Record(1);
            var hasDate = IsKnownActive(first) || IsKnownActive(second);
            var appearance = Lover.Appearance;

            if (KnownHistory(0x1f0, Girl) == true && KnownHistory(0x1f2, Girl) == false)
                Send(0x1f2, Girl);
            else if (hasDate && KnownHistory(0x1f4, Girl) == true &&
                appearance?.clothing_260 != null && appearance.clothing_261.HasValue && appearance.clothing_262.HasValue &&
                appearance.clothing_25d.HasValue && appearance.clothing_25e.HasValue && appearance.clothing_25f.HasValue &&
                ClothingChanged() && Send(0x1f5, Girl)) Set(0x1f4, Girl, false);

            if (hasDate && KnownHistory(0x206, Girl) == false &&
                new LovePlusLoverStatisticsState(State).TryReadRawDateStartCurrent(0, out var starts) && starts != 0)
                Send(0x206, Girl);
            if (KnownPrivate(0x1b) == false && Rank >= 3 && Send(0x210, Girl))
                Flags.ObservePrivateFlag(0x1b, true);
            var visitFlag = KnownPrivate(0x1c);
            if (visitFlag == false && hasDate && KnownPrivate(0x3d) == true && Send(0x214, Girl))
                Flags.ObservePrivateFlag(0x1c, true);
            if (visitFlag == true && TryReadMailByte(0x4124, out var visits) && visits >= 10 && Send(0x217, Girl))
                ObserveMailByte(0x4124, 0);

            if (appearance != null)
            {
                var fashion = Lover.FashionRelationship;
                if (fashion?.flags_84?.Length == 20 && fashion.flags_84[11] != 0 &&
                    (appearance.cooldown_26d != 0 || Send(0x21a, Girl)))
                {
                    if (appearance.cooldown_26d == 0) Set(0x21d, Girl, true);
                    fashion.flags_84[11] = 0;
                    markChanged();
                }
                if (appearance.cooldown_26d is >= 1 and <= 15) Once(0x21d, Girl);
                if (fashion?.flags_84?.Length == 20 && fashion.flags_84[18] != 0 &&
                    (appearance.cooldown_2b8 != 0 || Send(0x632, Girl)))
                {
                    fashion.flags_84[18] = 0;
                    markChanged();
                }
            }

            var seen = KnownHistory(0x2a0, Girl);
            if (seen == false && (appearance?.flags_20c & 0x400) == 0x400 && Send(0x2a0, Girl))
                ObserveMailByte(0x417c, 30);
            else if (seen == true && TryReadMailByte(0x417c, out var retry) && retry == 0 &&
                KnownHistory(0x2a5, Girl) is bool followed && Send(followed ? 0x2a1 : 0x2a0, Girl))
                ObserveMailByte(0x417c, 30);

            if (IsKnownActive(first) && Rank >= 5)
            {
                if (first.Spot == 0xca || first.Spot == 0x131 && first.Date is DateTime date &&
                    realtimeCalendar?.TryIsDay(date, 129, out var eligible) == true && eligible)
                    Once(0x2a8, Girl);
            }
            if ((appearance?.flags_20c & 0x200) == 0x200) Once(0x654, Girl);
        }

        private void ProduceRealtimeAppointmentReminders()
        {
            var appointments = Lover.Appointments;
            if (appointments == null) return;
            var first = appointments.Record(0);
            if (IsKnownActive(first) && first.Date is DateTime date && (date.Date - realtimeClock.Date).Days == 1)
            {
                if (first.Spot is 1 or 2 or 0xcc or 0x12e or 0x12f or 0x191 && date.Hour is > 10 and < 17 &&
                    Once(0x49a, Girl)) Flags.ObservePrivateFlag(0x3c, true);
                if (LovePlusLoverWeatherResolver.TryResolve(date, realtimeCalendar?.ForcedSunny(date), out var weather, out _) &&
                    weather.Weather <= 2) Once(0x49f - (int)weather.Weather, Girl);
                if (Band > 4 && KnownPrivate(0x12) == false && select(Girl, 19) != 0)
                    Flags.ObservePrivateFlag(0x12, true);
            }

            var second = appointments.Record(1);
            if (!IsKnownActive(second) || second.Date is not DateTime extra) return;
            // 27f318: any already received member blocks its whole bucket;
            // 6ebc5c consumes a draw even for the one-row bucket.
            var pool = (extra.Date - realtimeClock.Date).Days switch
            {
                >= 20 => new[] { 0x4bd, 0x4be },
                >= 10 => new[] { 0x4bf, 0x4c0 },
                >= 7 => new[] { 0x4c1, 0x4c2 },
                >= 5 => new[] { 0x4c3 },
                >= 3 => new[] { 0x4c6, 0x4c7 },
                2 => new[] { 0x4c8, 0x4c9 },
                1 => new[] { 0x4ca, 0x4cb },
                0 when Band == 2 => new[] { 0x4cc, 0x4cd },
                0 when Band == 3 => new[] { 0x4ce, 0x4cf },
                _ => Array.Empty<int>()
            };
            if (pool.Length != 0 && pool.All(id => KnownHistory(id, Girl) == false))
            {
                markChanged();
                Send(pool[State.NextRandom((uint)pool.Length)], Girl);
            }
        }

        private static bool IsKnownActive(LovePlusLoverAppointmentRecord appointment) =>
            appointment != null && appointment.TryReadNativeStatus(out var status) && status is >= 1 and <= 3;

        internal static void AdvanceRealtimeCooldowns(ScenarioGameState state, int days)
        {
            if (days <= 0) return;
            // 27e470 advances only known ordinary Mail counters.
            if (state.TryReadNativeValue(Base + 1, out var raw) && raw is > 0 and < 128)
                state.WriteNativeValue(Base + 1, (uint)Math.Max(0, (int)raw - days));
            if (state.TryReadNativeValue(Base + 2, out var retry) && retry is > 0 and <= byte.MaxValue)
                state.WriteNativeValue(Base + 2, (uint)Math.Max(0, (int)retry - days));
        }
    }
}
