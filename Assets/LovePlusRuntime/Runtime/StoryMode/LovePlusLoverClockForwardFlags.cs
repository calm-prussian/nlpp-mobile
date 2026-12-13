using System;

namespace LovePlus.Scenario
{
    /// <summary>4d10b8 positive-day calendar flags, including explicit+210.
    /// Birthday and anniversary are the actual ProfileRecord+20/+38 months.</summary>
    public static partial class LovePlusLoverClockForwardFlags
    {
        public static bool Apply(ScenarioGameState state, DateTime previous, DateTime target,
            int birthdayMonth, int anniversaryMonth, int girl)
            => ApplyObserved(state, previous, target, birthdayMonth, anniversaryMonth, girl);

        //Ordinary4d10b8 and explicit synchronization use the same flag block.
        //Only the April/June/December branches read Profile birthday/anniversary.
        //Keep unknown historical dates unavailable without blocking unrelated days.
        public static bool ApplyObserved(ScenarioGameState state, DateTime previous, DateTime target,
            int? birthdayMonth, int? anniversaryMonth, int girl, int? effectiveDays = null)
        {
            var days = effectiveDays ?? (target.Date - previous.Date).Days;
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (days <= 0 || girl < 0 || girl > 2 || birthdayMonth.HasValue && (birthdayMonth < 1 || birthdayMonth > 12) ||
                anniversaryMonth.HasValue && (anniversaryMonth < 1 || anniversaryMonth > 12))
                throw new ArgumentOutOfRangeException();
            var needsProfileMonths = Crossed(previous,target,4,1) || Crossed(previous,target,6,1) || Crossed(previous,target,12,1);
            if (needsProfileMonths && (!birthdayMonth.HasValue || !anniversaryMonth.HasValue))
                throw new NotSupportedException("The original seasonal flag reset needs its actual Profile months.");
            Action<uint> reset = address => ApplyReset(state, address.ToString("x"));
            reset(0x25c578); reset(0x2546f8);
            var march = Crossed(previous, target, 3, 1);
            var april = Crossed(previous, target, 4, 1);
            var june = Crossed(previous, target, 6, 1);
            var september = Crossed(previous, target, 9, 1);
            var december = Crossed(previous, target, 12, 1);
            var january = Crossed(previous, target, 1, 1);
            if (march) reset(0x252acc);
            if (april) reset(0x254740);
            if (june) reset(0x252cb4);
            if (september) { reset(0x257cbc); reset(0x252a4c); }
            if (december) reset(0x252f14);
            if (january) { reset(0x253498); reset(0x25672c); }
            if (january || april || september) reset(0x25b1cc);
            if (march || june || september || december) reset(0x257c48);
            if (april && birthdayMonth >= 9 || june && birthdayMonth <= 4 || december && birthdayMonth >= 5 && birthdayMonth <= 8)
                reset(0x25b350);
            if (april && anniversaryMonth >= 9 || june && anniversaryMonth <= 4 || december && anniversaryMonth >= 5 && anniversaryMonth <= 8)
                reset(0x259894);
            var crossedMonth = previous.Year != target.Year || previous.Month != target.Month;
            if (crossedMonth)
            {
                var count = Math.Min(12, (target.Year - previous.Year) * 12 + target.Month - previous.Month);
                for (var index = 1; index <= count; ++index) ApplyReset(state, "month" + ((previous.Month - 1 + index) % 12 + 1));
            }
            if ((target - previous).TotalDays >= 7 || target.DayOfWeek < previous.DayOfWeek)
            { reset(0x257ca0); ApplyReset(state, "weekly" + girl); }
            //4d0a3c: first Sunday in Jan/Apr/Sep/Nov; June's second Sunday.
            var boundary = new DateTime(target.Year - 1, 11, 1);
            foreach (var year in new[] { target.Year - 1, target.Year })
                foreach (var month in new[] { 1, 4, 6, 9, 11 })
                {
                    var date = new DateTime(year, month, 1);
                    date = date.AddDays((7 - (int)date.DayOfWeek) % 7 + (month == 6 ? 7 : 0));
                    if (date <= target && date > boundary) boundary = date;
                }
            if (Crossed(previous, target, boundary.Month, boundary.Day)) reset(0x259c0c);
            var pending = state.ReadU8Flag(0x0400088f);
            if (pending != 0) state.WriteU8Flag(0x0400088f, (byte)Math.Max(0, pending - days));
            return crossedMonth;
        }

        private static bool Crossed(DateTime previous, DateTime target, int month, int day)
        {
            var boundary = new DateTime(target.Year, month, day);
            if (boundary > target) boundary = boundary.AddYears(-1);
            return boundary > previous;
        }
        private static void ApplyReset(ScenarioGameState state, string id)
        {
            if (id == "253498") state.WriteU8Flag(0x040001f3, (byte)state.NextRandom(3)); //253498
            var clearShared = id == "254740" && state.ReadBitFlag(0x01000016) != 0 ||
                id == "257cbc" && state.ReadBitFlag(0x03000016) != 0 ||
                id == "25672c" && state.ReadBitFlag(0x02000016) != 0;
            var remembered = id == "254740" && (state.ReadBitFlag(0x01000014) != 0 || state.ReadBitFlag(0x02000014) != 0 ||
                state.ReadBitFlag(0x03000014) != 0 || state.ReadBitFlag(0x94001eb2) != 0 || state.ReadBitFlag(0x8b001eca) != 0 || state.ReadBitFlag(0x81001eb2) != 0);
            var ranges = Ranges(id);
            for (var i = 0; i < ranges.Length; i += 2)
                for (var flag = ranges[i]; flag <= ranges[i + 1]; ++flag) state.WriteBitFlag(flag, 0);
            foreach (var flag in Bytes(id)) state.WriteU8Flag(flag, 0);
            if (clearShared) state.WriteBitFlag(0x04000607, 0);
            if (id == "254740") state.WriteBitFlag(0x040000e9, remembered ? 1u : 0u);
        }
    }
}
