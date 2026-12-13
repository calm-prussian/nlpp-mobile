using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverCalendar
    {
        private static bool TryTravelPoint(int year, int query, out DateTime date)
        {
            date = default;
            if (year < 1900 || year > 2190 || query < 93 || query > 106) return false;
            var encoded = TravelPoints[year - 1900][query - 93];
            if (encoded == 0) return false;
            date = new DateTime(year, encoded / 100, encoded % 100);
            return true;
        }

        private static bool TryTravelDay(DateTime date, int query, out bool result)
        {
            result = false;
            if ((query < 93 || query > 106) && (query < 198 || query > 239)) return false;
            if (date.Year < 1900 || date.Year > 2189) return false;
            result = MatchTravelDay(date.Date, query);
            return true;
        }

        //3ca8ec/3ce628/3ce75c with real3cfb5c points. Calendar query
        //198 rolls December to the following January before subtracting spans.
        private static bool MatchTravelDay(DateTime date, int query)
        {
            if (query >= 93 && query <= 106)
                return TryTravelPoint(date.Year, query, out var point) && date == point;
            if (query >= 198 && query <= 218)
            {
                var group = (query - 198) / 3;
                var kind = (query - 198) % 3;
                var month = new[] { 1, 4, 5, 6, 7, 9, 11 }[group];
                var allowed = kind == 2 ? date.Month == month :
                    group == 0 ? date.Month == 12 || date.Month == 1 :
                    group == 1 ? date.Month == 3 || date.Month == 4 :
                    group == 2 ? date.Month == 4 || date.Month == 5 :
                    group == 3 ? date.Month == 5 || date.Month == 6 :
                    group == 4 ? date.Month == 7 :
                    group == 5 ? date.Month == 8 || date.Month == 9 : date.Month == 10 || date.Month == 11;
                if (!allowed) return false;
                var year = date.Year + (group == 0 && date.Month == 12 ? 1 : 0);
                if (!TryTravelPoint(year, 93 + group * 2, out var start) ||
                    !TryTravelPoint(year, 94 + group * 2, out var end)) return false;
                if (kind != 2) { start = start.AddDays(-7); end = end.AddDays(kind == 0 ? -3 : -1); }
                return date >= start && date <= end;
            }
            if (query >= 219 && query <= 223)
            {
                foreach (var child in TravelQueryGroups[query - 219]) if (MatchTravelDay(date, child)) return true;
                return false;
            }
            if (query >= 224 && query <= 238)
            {
                var pair = (query - 224) / 5;
                var kind = (query - 224) % 5;
                var firstGroup = pair == 0 ? 0 : pair == 1 ? 2 : 3;
                var secondGroup = pair == 0 ? 4 : pair == 1 ? 5 : 6;
                var first = kind < 2 ? 93 + firstGroup * 2 + kind : 198 + firstGroup * 3 + kind - 2;
                var second = kind < 2 ? 93 + secondGroup * 2 + kind : 198 + secondGroup * 3 + kind - 2;
                return MatchTravelDay(date, first) || MatchTravelDay(date, second);
            }
            return query == 239 && (date.Month == 12 || date.Month == 3 || date.Month == 8);
        }
    }
}
