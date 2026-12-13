using System;

namespace LovePlus.Scenario
{
    /// <summary>360e84, inverted by date native142. Calendar callback129 must
    /// use execution YMD; hour is the appointment hour. Null means absent owner.</summary>
    public static partial class LovePlusLoverDateDestinationRules
    {
        //175 ->3ae850 ->362d90. Neutral counts as true; only explicit dislike
        //returns false. The caller supplies268d84's actual character owner.
        public static bool LikesSpotWithoutMapOverrides(int spot, uint girl, int character)
        {
            if (girl >= 3 || character < 0 || character > 3) return false;
            if (!MapPreferences.TryGetValue(spot, out var packed)) return true;
            var bits = (packed >> ((int)girl * 8)) & 255u;
            return (bits & (1u << (character + 4))) == 0;
        }

        public static bool NeedsChangeWithoutMapOverrides(uint weather, int mainMap, int month, int scheduledHour,
            Func<bool> calendar129)
        {
            if ((weather != 2 && weather != 3) || mainMap >= 10000) return false;
            if (mainMap == 404)
                return weather == 2 || (month != 12 && month != 1 && month != 2);
            if (mainMap == 305) return calendar129 != null && calendar129();
            if (mainMap == 303)
            {
                var time = scheduledHour >= 8 && scheduledHour < 12 || scheduledHour >= 15 && scheduledHour < 18;
                var season = month == 3 || month == 4 || month == 5 || month == 10 || month == 11 || month == 12;
                return !(time && season);
            }
            // Native also calls calendar vtable+1c here; its pure date-query
            // result is discarded and cannot affect the destination predicate.
            if (mainMap == 201) return scheduledHour >= 18 && scheduledHour < 21;
            // Original362310's not-found sentinel equals the requested -1.
            // Its default local row has byte15=0, so this edge returns true.
            return mainMap == -1 || MapWeather.TryGetValue(mainMap, out var allowed) && allowed == 0;
        }
    }
}
