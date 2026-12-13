using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>TownMapSpot mode7, 4d5514 +4d62f0. Calling cost is signed
    /// MapParam+6; ordinary-date cost+7 and ability grades are unrelated.</summary>
    public static partial class LovePlusLoverMeetingMap
    {
        public sealed class Entry
        {
            public int Area { get; }
            public int Index { get; }
            public int Spot { get; }
            public int Cost { get; }
            public bool WeatherAllowed { get; }
            internal Entry(int area,int index,int spot,int cost,bool weatherAllowed)
            { Area=area; Index=index; Spot=spot; Cost=cost; WeatherAllowed=weatherAllowed; }
        }

        public static bool IsSelectable(Entry row, int dayKind, int band, uint weather,
            DateTime clock, int historyLevel, Func<int,bool> calendar)
        {
            if (row == null || row.Cost <= 0 || historyLevel <= 0) return false;
            if (dayKind == 0 || dayKind == 1)
            {
                if (band == 0 && row.Spot != 501 && row.Spot != 502) return false;
                if (band == 1 && row.Area != 5) return false;
                if ((band == 3 || dayKind == 0 && band == 2) && row.Area != 0) return false;
            }
            else if (dayKind == 2 && band == 3 && row.Area != 0) return false;
            if ((weather == 2 || weather == 3) && (!row.WeatherAllowed ||
                LovePlusLoverDateDestinationRules.NeedsChangeWithoutMapOverrides(weather,row.Spot,clock.Month,clock.Hour,
                    calendar == null ? (Func<bool>)null : () => calendar(129)))) return false;
            if (band == 3)
            {
                switch (row.Spot)
                {
                    case 2: case 7: case 8: case 204: case 208: case 209:
                    case 210: case 213: case 403: case 404: case 405: case 416: return false;
                    case 201: return calendar != null && (calendar(115) || calendar(117) || calendar(121));
                }
            }
            return true;
        }

        public static IReadOnlyList<Entry> Build(ScenarioGameState state, DateTime clock,
            uint weather, bool holiday, Func<int,bool> calendar)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var dayKind = clock.DayOfWeek == DayOfWeek.Sunday || holiday ? 2 : clock.DayOfWeek == DayOfWeek.Saturday ? 1 : 0;
            var band = Math.Max(2,Math.Min(5,LovePlusLoverTelephoneRules.TimeBandForHour(clock.Hour)))-2;
            return Array.AsReadOnly(Entries.Where(row => IsSelectable(row,dayKind,band,weather,clock,
                LovePlusFriendSpotHistory.ReadLevel(state,row.Spot),calendar)).ToArray());
        }
    }
}
