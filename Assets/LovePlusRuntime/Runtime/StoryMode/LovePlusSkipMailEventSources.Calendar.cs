using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusSkipMailEventSources
    {
        // These flags record the original seasonal event outcomes across all three girls.
        private static readonly uint[] BirthdayOutcomes = { 0x94001ecd, 0x94001ece, 0x94001ecf,
            0x8b001eeb, 0x8b001eec, 0x8b001eed, 0x81001ed3, 0x81001ed4, 0x81001ed5 };
        private static readonly uint[] AnniversaryOutcomes = { 0x94001ec2, 0x94001ec3, 0x94001ec4,
            0x8b001eda, 0x8b001edb, 0x8b001edc, 0x81001ec2, 0x81001ec3, 0x81001ec4 };
        private static readonly uint[] HeroineBirthdayOutcomes = { 0x94001eef, 0x94001ef1, 0x94001ef3,
            0x8b001f0d, 0x8b001f0f, 0x8b001f11, 0x81001ef5, 0x81001ef7, 0x81001ef9 };
        private static readonly uint[] SchoolTripFlags = { 0x01000012, 0x02000012, 0x03000012 };

        internal void ProduceRealtimeCalendarNotices()
        {
            if (realtimeCalendar == null || KnownPrivate(0x1d) != false) return;

            // 27c2a8: the two standalone previews precede the 59a–5d0 scan.
            if (realtimeClock.AddDays(8).Year > realtimeClock.Year) Once(0x518, Girl);
            var tomorrow = realtimeClock.AddDays(1);
            if (IsCalendarDay(tomorrow, 42)) Once(0x519, Girl);

            // The native switch has no producer for its omitted IDs.
            for (var id = 0x59a; id <= 0x5c7; id++)
                if (KnownHistory(id, Girl) == false && IsRealtimeCalendarMailDue(id, tomorrow)) Send(id, Girl);
        }

        private bool IsRealtimeCalendarMailDue(int id, DateTime tomorrow)
        {
            var now = realtimeClock;
            var week = (now.Day - 1) / 7 + 1; // 3cd050
            bool Today(int query) => IsCalendarDay(now, query);
            bool Tomorrow(int query) => IsCalendarDay(tomorrow, query);
            bool Story(params uint[] flags) => flags.Any(Bit);
            bool UnlockedSlot(int slot) => realtimeSchedule == null || realtimeSchedule.Record(slot).ExternalLocked == 0;

            return id switch
            {
                0x59a => Tomorrow(75),
                0x59b => Today(75) && Story(AnniversaryOutcomes),
                0x59c => now.Hour == 0 && Today(74),
                0x59d => Today(74) && Story(BirthdayOutcomes),
                0x59e => Today(Girl) && Story(HeroineBirthdayOutcomes),
                0x59f => Tomorrow(23),
                0x5a0 => Today(23) && UnlockedSlot(3),
                0x5a1 or 0x5a2 => Today(23) && Story(0x94001efd, 0x8b001f1b, 0x81001f03),
                0x5a3 => now.Month == 8 && now.DayOfWeek == DayOfWeek.Sunday && week == 1 &&
                    Story(0x94001eff, 0x8b001f1d, 0x81001f05),
                0x5a4 => now.Month == 8 && week == 3 && Story(0x94001f04, 0x8b001f22, 0x81001f0a),
                0x5a6 => now.Month == 8 && now.DayOfWeek == DayOfWeek.Sunday && week == 4 &&
                    Story(0x94001f05, 0x8b001f23, 0x81001f0b),
                0x5a7 => Tomorrow(91) && Story(0x94001f0a, 0x8b001f28, 0x81001f10),
                0x5a8 => Today(91) && Story(0x94001f0a, 0x8b001f28, 0x81001f10) && UnlockedSlot(2),
                0x5a9 => Today(91) && Story(0x94001f0f, 0x8b001f2d, 0x81001f15, 0x94001f10,
                    0x8b001f2e, 0x81001f16, 0x94001f11, 0x8b001f2f, 0x81001f17),
                0x5aa => Tomorrow(47),
                0x5ab => Today(47) && UnlockedSlot(0),
                0x5ac => Today(47) && Story(0x94001f1e, 0x8b001f3c, 0x81001f24),
                0x5ad => Tomorrow(30),
                0x5ae => Today(30) && UnlockedSlot(3),
                0x5af => Today(30) && Story(0x94001f24, 0x8b001f42, 0x81001f2a),
                0x5b0 => Tomorrow(32),
                0x5b1 => Today(32) && UnlockedSlot(0),
                0x5b2 => Today(32) && Story(0x94001f31, 0x8b001f4f, 0x81001f37),
                0x5b3 => now.Month == 12 && week == 2 && Story(0x94001f3a, 0x8b001f58, 0x81001f39,
                    0x94001f33, 0x94001f34, 0x94001f35, 0x8b001f51, 0x8b001f52, 0x8b001f53, 0x81001f38),
                0x5b4 => now.Month == 12 && week == 3 && Story(0x94001f3b, 0x8b001f59, 0x81001f3a),
                0x5b5 => Tomorrow(40),
                0x5b6 => Today(40) && UnlockedSlot(3),
                0x5b7 => Today(40) && Story(0x94001f60, 0x94001f61, 0x94001f62, 0x8b001f7e,
                    0x8b001f7f, 0x8b001f80, 0x81001f5f, 0x81001f60, 0x81001f61),
                0x5b8 => now.Hour == 0 && Today(41),
                0x5ba => Today(3) && UnlockedSlot(0),
                0x5bb => now.Month == 1 && now.Day < 4 && Story(0x94001f81, 0x8b001f9f, 0x81001f80),
                0x5bc => now.Month == 5 && week == 2,
                0x5bd => Today(46) && UnlockedSlot(0),
                0x5be => Today(46) && Story(0x94001fcb, 0x8b001ff8, 0x81001fc9, 0x94001fcc, 0x8b001ff9, 0x81001fca),
                0x5bf => now.Month == 6 && week == 1,
                0x5c0 => Today(60) && UnlockedSlot(0),
                0x5c1 => Today(60) && Story(0x94001fd4, 0x8b002001, 0x81001fd2),
                0x5c2 => Tomorrow(10),
                0x5c3 => Today(10) && Story(SchoolTripFlags),
                0x5c5 => Tomorrow(13) && Story(SchoolTripFlags),
                0x5c6 => now.Hour > 17 && Today(13) && Story(0x94001fb7, 0x94001fb8, 0x94001fb9,
                    0x8b001fe4, 0x8b001fe5, 0x8b001fe6, 0x81001fb5, 0x81001fb6, 0x81001fb7),
                0x5c7 => Today(14) && Story(0x94001fbb, 0x8b001fe8, 0x81001fb9, 0x94001fbc, 0x8b001fe9, 0x81001fba),
                _ => false
            };
        }

        private bool IsCalendarDay(DateTime date, int query) =>
            realtimeCalendar.TryIsDay(date, query, out var match) && match;
    }
}
