using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class TravelCalendarSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var calendar = new LovePlusLoverCalendar(null, null, -1);
            var count = 0;
            foreach (var row in JObject.Parse(File.ReadAllText("tools/data/travel_calendar_reads_native.json"))["rows"])
            {
                var date = DateTime.Parse((string)row["date"]);
                if (!calendar.TryIsDay(date, (int)row["query"], out var value) || value != (bool)row["result"])
                    throw new InvalidOperationException("Original travel calendar day differs: " + row);
                count++;
            }
            var points = 0;
            foreach (var row in JObject.Parse(File.ReadAllText("tools/data/travel_calendar_points_native.json"))["rows"])
            {
                var year = (int)row[0]; var query = (int)row[1]; var encoded = (int)row[2];
                if (year > 2189) continue; //Internal following-year points serve December2189.
                if (encoded != 0 && (!calendar.TryIsDay(new DateTime(year, encoded / 100, encoded % 100), query, out var value) || !value))
                    throw new InvalidOperationException("Original travel point differs: " + row);
                points++;
            }
            LoverCalendarSmokeTest.RunFromCommandLine();
            LoverHomeRtcSmokeTest.RunFromCommandLine();
            Debug.Log("TRAVEL_CALENDAR_OK reads=" + count + " points=" + points + " + weather/upcoming/RTC/tutorial regressions");
        }
    }
}
