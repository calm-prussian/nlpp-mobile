using System;

namespace LovePlus.Scenario
{
    /// <summary>Title 3c9d7c, ordered (variant, Today query) table at 7cd314.</summary>
    public static class LovePlusTitleBackgroundRules
    {
        private static readonly int[] Variants = { 12, 12, 12, 12, 5, 12, 12, 2, 10, 11 };
        private static readonly int[] Queries = { 74, 0, 1, 2, 112, 190, 191, 121, 193, 128 };

        public static int Select(DateTime now, int loverGirl, Func<int, bool> isDay)
        {
            if (loverGirl < 0 || loverGirl >= 3) return 0; // 729034.
            if (isDay == null) throw new ArgumentNullException(nameof(isDay));
            for (var index = 0; index < Queries.Length; index++)
            {
                var query = Queries[index];
                if (query <= 2 && query != loverGirl) continue;
                if (isDay(query)) return Variants[index];
            }
            return LovePlusTitleNativeFlow.SelectBackgroundVariant(now);
        }

        public static int Select(DateTime now, LovePlusPlayerProfile profile, DateTime? anniversary, int loverGirl)
        {
            if (loverGirl < 0 || loverGirl >= 3) return 0;
            var calendar = new LovePlusLoverCalendar(profile, anniversary, loverGirl);
            var native = LovePlusTitleNativeDocument.Load();
            return Select(now, loverGirl, query =>
            {
                // 3ca8ec queries BE/BF/C1: seven days ending on event 10/13/30.
                if (query == 190 || query == 191 || query == 193)
                {
                    var eventQuery = query == 190 ? 10 : query == 191 ? 13 : 30;
                    var day = native.Date(now.Year, eventQuery).days[0];
                    var end = new DateTime(now.Year, day / 100, day % 100);
                    return now.Date >= end.AddDays(-6) && now.Date <= end;
                }
                return calendar.TryIsDay(now, query, out var result) && result;
            });
        }
    }
}
