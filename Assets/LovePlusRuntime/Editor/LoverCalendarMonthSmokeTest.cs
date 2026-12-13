using System;
using System.Linq;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverCalendarMonthSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var month = new LovePlusLoverCalendarMonth(new DateTime(2024, 1, 31, 23, 59, 0));
            Require(month.MoveMonth(1) && month.SelectedDate == new DateTime(2024, 2, 29), "Leap month selection");
            var cells = month.Cells();
            Require(cells.Count == 42 && cells.Count(value => value.HasValue) == 29, "Complete month grid");
            Require(cells[4] == new DateTime(2024, 2, 1) && !cells[3].HasValue, "Sunday-first weekday alignment");
            month.SelectDate(new DateTime(2025, 1, 31));
            month.MoveMonth(1);
            Require(month.SelectedDate == new DateTime(2025, 2, 28), "Common year selection");
            month.SelectDate(new DateTime(1900, 1, 1));
            Require(!month.MoveMonth(-1) && month.SelectedDate == new DateTime(1900, 1, 1), "Lower contract boundary");
            month.SelectDate(new DateTime(2189, 12, 31));
            Require(!month.MoveMonth(1) && month.SelectedDate == new DateTime(2189, 12, 31), "Upper contract boundary");
            try { month.SelectDate(new DateTime(2190, 1, 1)); throw new Exception("Unsupported calendar accepted"); }
            catch (ArgumentOutOfRangeException) { }
            Require(month.SelectedDate == new DateTime(2189, 12, 31), "Rejected navigation mutated selection");
            var calendar = new LovePlusLoverCalendar(LovePlusPlayerProfile.CreateDefault(), null, 0);
            var fixture = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_calendar_descriptor_native.json")));
            foreach (var row in fixture["rows"])
                Require(calendar.TryMatches(DateTime.Parse((string)row["date"]), 26, out var match) &&
                    match == (bool)row["result"], "Original descriptor26 differs on " + row["date"]);
            var schedule = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_schedule_calendar_native.json")));
            var calendars = Enumerable.Range(0, 3).Select(girl =>
                new LovePlusLoverCalendar(LovePlusPlayerProfile.CreateDefault(), null, girl)).ToArray();
            foreach (var row in schedule["rows"])
            {
                var date = DateTime.Parse((string)row["date"]);
                var selected = calendars[(int)row["girl"]];
                Require(selected.SchoolCalendarClass(date) == (int)row["school"],
                    "School class differs: " + row);
                Require(selected.ScheduleDayKind(date) == (int)row["kind"],
                    "RTM action day kind differs: " + row);
            }
            Debug.Log("LOVEPLUS_LOVER_CALENDAR_MONTH_OK navigation + original date/school/action calendar cases");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
