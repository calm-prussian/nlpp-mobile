using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverAppointmentCatalog
    {
        public sealed partial class Entry
        {
            public int Area { get; }
            public int Spot { get; }
            public int Background { get; }
            public int Cost { get; }
            public int AbilityAxis { get; }
            private readonly int[] preferences;
            private readonly byte[][] mood;
            internal Entry(int area, int spot, int background, int cost, int axis,
                int manaka, int rinko, int nene, byte[][] mood)
            {
                Area = area; Spot = spot; Background = background; Cost = cost; AbilityAxis = axis;
                preferences = new[] { manaka, rinko, nene }; this.mood = mood;
            }
            public bool HasStaticAbilityAxis => Spot != 101 && Spot != 301;
            public int AbilityAxisAt(DateTime date) => HasStaticAbilityAxis ? AbilityAxis :
                LovePlusLoverSpotProgrammes.AbilityAxis(Spot, date);
            public int Preference(int girl, int character)
            {
                if (girl < 0 || girl > 2 || character < 0 || character > 3) throw new ArgumentOutOfRangeException();
                var bits = preferences[girl];
                return (bits & (1 << (character + 4))) != 0 ? 0 : (bits & (1 << character)) != 0 ? 2 : 1;
            }
            // 363ce0/361f9c with the actual absent downloadable reputation owner:
            // 36285c defaults to grade3; 362928 defaults to category-1.
            // Programme destinations use the actual execution/appointment week.
            public int RequiredGradeWithoutReputation(DateTime date, Func<int, bool> calendar, bool holiday)
            {
                if (AbilityAxisAt(date) < 0) return -1;
                return IsSpecialWithoutReputation(date, calendar, holiday) ? 0 : 2;
            }
            public bool IsSpecialWithoutReputation(DateTime date, Func<int, bool> calendar, bool holiday)
            {
                TryReadMood(date, calendar, holiday, out _, out var special);
                return special;
            }
            public bool TryReadMood(DateTime date, Func<int, bool> calendar, bool holiday, out int grade, out bool special)
            {
                if (calendar == null) throw new ArgumentNullException(nameof(calendar));
                grade = 3; special = false; var found = false;
                foreach (var row in mood)
                {
                    if (!MatchesProgramme(row, date)) continue;
                    var band = LovePlusLoverTelephoneRules.TimeBandForHour(date.Hour);
                    var timeBit = band == 1 || band == 2 ? 2 : band == 3 ? 4 : band == 4 ? 8 : 16;
                    if ((row[4] & timeBit) == 0) continue;
                    var season = date.Month >= 3 && date.Month <= 5 ? 0 : date.Month <= 8 && date.Month >= 6 ? 1 :
                        date.Month >= 9 && date.Month <= 11 ? 2 : 3;
                    var months = row[0] | (row[1] << 8);
                    var matches = (months & (1 << (date.Month - 1))) != 0 || (months & (1 << (season + 12))) != 0 ||
                        (row[2] & 128) != 0 && date.DayOfWeek == DayOfWeek.Sunday || (row[3] & 1) != 0 && holiday;
                    if ((row[3] & 6) != 0)
                    {
                        // Original 362ea4 adds 0x48190800 ms (14 days) to check programme rollover.
                        var same = LovePlusLoverSpotProgrammes.Category(date, 2) ==
                            LovePlusLoverSpotProgrammes.Category(date.AddDays(14), 2);
                        matches |= (row[3] & 2) != 0 && same || (row[3] & 4) != 0 && !same;
                    }
                    var queries = new[] { 115, 121, 127, 117, 112, 128, 3 };
                    for (var bit = 0; bit < queries.Length; bit++)
                        if ((row[2] & (1 << bit)) != 0 && calendar(queries[bit])) matches = true;
                    if (matches) { grade = row[7]; special = row[8] != 0; found = true; } // native last matching row wins.
                }
                return found;
            }

            private static bool MatchesProgramme(byte[] row, DateTime date)
            {
                var cinema = LovePlusLoverSpotProgrammes.Category(date, 2);
                var show = LovePlusLoverSpotProgrammes.Category(date, 0);
                var gallery = LovePlusLoverSpotProgrammes.Category(date, 1);
                for (var index = 0; index < 6; index++)
                {
                    var flag = index < 5 ? (row[3] & (8 << index)) != 0 : (row[4] & 1) != 0;
                    if (flag && cinema != index) return false;
                    flag = index < 3 ? (row[4] & (32 << index)) != 0 : (row[5] & (1 << (index - 3))) != 0;
                    if (flag && show != index) return false;
                }
                for (var index = 0; index < 7; index++)
                {
                    var flag = index < 5 ? (row[5] & (8 << index)) != 0 : (row[6] & (1 << (index - 5))) != 0;
                    if (flag && gallery != index) return false;
                }
                if ((row[6] & 0xfc) != 0) throw new NotSupportedException("Unrecognized original spot mood mask.");
                return true;
            }
        }
        public static Entry Find(int spot) => Entries.FirstOrDefault(row => row.Spot == spot) ??
            throw new ArgumentOutOfRangeException(nameof(spot));
        //DatePlay reads362310 directly. Its input is not limited to the
        //mode3 telephone picker (e.g. a carried meeting-mail appointment).
        public static Entry FindOriginalMap(int spot) => OriginalMapEntries.FirstOrDefault(row=>row.Spot==spot) ??
            throw new NotSupportedException("DatePlay map is outside the original MapParam records: "+spot);
        public static int AbilityGrade(int value)
        {
            // Original728eb0 +4 signed ability; 7c6cd6 thresholds42..252.
            return Math.Max(0, Math.Min(6, value / 42));
        }
    }
}
