using System;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverCalendarSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_calendar_native.json")));
            var profile = new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 2, 29);
            var calendars = new LovePlusLoverCalendar[3];
            for (var girl = 0; girl < 3; girl++)
                calendars[girl] = new LovePlusLoverCalendar(profile, new DateTime(2012, 2, 29), girl);
            foreach (var row in proof["rows"])
            {
                var date = DateTime.ParseExact((string)row["date"], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (calendars[(int)row["girl"]].ForcedSunny(date) != (bool)row["forced_sunny"])
                    throw new InvalidOperationException("Original weather calendar differs: " + row);
            }
            var upcomingProof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_upcoming_calendar_native.json")));
            foreach (var row in upcomingProof["rows"])
            {
                var date = DateTime.Parse((string)row["date"], CultureInfo.InvariantCulture);
                if (!calendars[0].TryEvaluateUpcoming(date, (uint)row["argument"], (uint)row["days"],
                    (short)row["operand"], out var actual, useFiveAmBoundary: (int?)row["selector"] != 39) || actual != (bool)row["result"])
                    throw new InvalidOperationException("Original upcoming calendar differs: " + row);
            }
            var extra = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_calendar_extra_native.json")));
            foreach (var row in extra["rows"])
            {
                var year = (int)row["year"];
                var matches = new System.Collections.Generic.HashSet<int>(row["days"].ToObject<int[]>());
                for (var date = new DateTime(year, 1, 1); date.Year == year; date = date.AddDays(1))
                    if (!calendars[0].TryIsDay(date, (int)row["query"], out var actual) ||
                        actual != matches.Contains(date.Month * 100 + date.Day))
                        throw new InvalidOperationException("Original calendar window differs: " + date + " query=" + row["query"]);
            }
            var unknown = new LovePlusLoverCalendar(null, null, -1);
            if (unknown.ForcedSunny(new DateTime(2026, 10, 16)).HasValue ||
                unknown.ForcedSunny(new DateTime(2026, 12, 24)) != true)
                throw new InvalidOperationException("Unknown profile calendar was replaced by an invented normal day.");
            Debug.Log("LOVEPLUS_LOVER_CALENDAR_OK: 3288 weather dates + 2592 upcoming calendar ARM cases, three girls, leap dates and unknown profile");
        }
    }
}
