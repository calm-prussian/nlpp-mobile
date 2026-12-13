using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>873 ->3ad878: automatic replacement in the current native region.
    /// Uses Date selected weather, entry YMD/scheduled hour and four visit slots.</summary>
    public static class LovePlusLoverDateAutomaticMap
    {
        //Original7a2f94, separate from the player-visible TownMapSpot catalogue.
        private static readonly short[][] Regions =
        {
            new short[]{1,2,3,4},new short[]{101,102,103,104,105},
            new short[]{201,202,203,204,205},new short[]{301,302,303,304,305,306},
            new short[]{401,402,403,404,405,406},Array.Empty<short>(),
            new short[]{602,603,604},Array.Empty<short>()
        };
        public static IReadOnlyList<short> Candidates(ScenarioGameState game, short mainMap,
            IReadOnlyList<short> excluded, uint selectedWeather, DateTime conditionClock, LovePlusLoverCalendar calendar)
        {
            if(game==null)throw new ArgumentNullException(nameof(game));
            if(excluded==null||excluded.Count!=4)throw new ArgumentException("Original Date+10 requires four visit slots.",nameof(excluded));
            var area=LovePlusMapAreaRules.Area(unchecked((uint)(int)mainMap));
            if(area<0||area>=Regions.Length)return Array.Empty<short>();
            Func<bool> summer=calendar==null?null:()=>Query(calendar,conditionClock,129);
            return Array.AsReadOnly(Regions[area].Where(spot=>spot!=mainMap&&!excluded.Contains(spot)&&
                LovePlusFriendSpotHistory.ReadLevel(game,spot)>0 &&
                !LovePlusLoverDateDestinationRules.NeedsChangeWithoutMapOverrides(selectedWeather,spot,
                    conditionClock.Month,conditionClock.Hour,summer) && IsOpen(spot,conditionClock,calendar)).ToArray());
        }
        public static short Select(ScenarioGameState game, short mainMap, IReadOnlyList<short> excluded,
            uint selectedWeather, DateTime conditionClock, LovePlusLoverCalendar calendar, Func<uint,uint> random)
        {
            var candidates=Candidates(game,mainMap,excluded,selectedWeather,conditionClock,calendar);
            if(candidates.Count==0)return mainMap;
            if(candidates.Count==1)return candidates[0];
            if(random==null)throw new ArgumentNullException(nameof(random));
            return candidates[(int)random((uint)candidates.Count)];
        }
        private static bool Query(LovePlusLoverCalendar calendar,DateTime clock,int query)
        {
            if(!calendar.TryIsDay(clock,query,out var value))throw new InvalidOperationException("Automatic destination calendar is unavailable.");
            return value;
        }
        private static bool IsOpen(int map,DateTime clock,LovePlusLoverCalendar calendar)
        {
            //360cd4 only closes in native70d47c band5,18:00..20:59.
            if(clock.Hour<18||clock.Hour>=21)return true;
            switch(map)
            {
                case 2:case 7:case 8:case 204:case 208:case 209:case 210:case 213:
                case 403:case 404:case 405:case 416:return false;
                case 201:return calendar!=null&&new[]{115,117,121}.Any(query=>Query(calendar,clock,query));
                default:return true;
            }
        }
        internal static ScenarioCommandResult Read(ScenarioGameState map, LovePlusLoverDateScriptState date,
            LovePlusLoverDateEntryContext entry, LovePlusLoverCalendar calendar)
        {
            if (entry == null || map == null) return ScenarioCommandResult.Completed(unchecked((uint)date.MainMap));
            var weather = map.NativeWeather.date ?? throw new InvalidOperationException("Automatic destination has no Date weather owner.");
            var selected = Select(map, (short)date.MainMap, date.CaptureLocationVisits().CaptureSnapshot().roots,
                weather.selected, entry.RequirementClock, calendar, map.NextRandom);
            return ScenarioCommandResult.Completed(unchecked((uint)(int)selected));
        }

        public static void Configure(NativeCommandRegistry commands,ScenarioGameState game,
            LovePlusLoverDateScriptState date,LovePlusLoverDateEntryContext entry,LovePlusLoverCalendar calendar)
        {
            if(commands==null||game==null||date==null||entry==null)throw new ArgumentNullException();
            commands.Register(873,c=>
            {
                return Read(game, date, entry, calendar);
            },replace:true);
            commands.Register(874, c => LovePlusLoverDateStateCommands.WriteMap(c, date), replace: true);
        }
    }
}
