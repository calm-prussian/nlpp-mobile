using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusTimetableSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/lplus_timetable_native.json"));
            var count = 0;
            foreach (var row in fixture["cases"])
            {
                var pattern = (int)row["weather"]; var slot = 0;
                var date = new DateTime(2026, (int)row["month"], (int)row["day"]);
                var timetable = new LovePlusLplusTimetable((int)row["girl"], date, (int)row["kind"], at =>
                {
                    var weather = pattern == 0 ? 0u : pattern == 1 ? 2u : pattern == 2 ? 3u : slot % 2 == 0 ? 2u : 0u;
                    slot++; return weather;
                });
                Require(slot == 56 && timetable.CaptureActivities().SequenceEqual(row["activities"].Select(v => (byte)v)) &&
                    timetable.CaptureLabels().SequenceEqual(row["labels"].Select(v => (ushort)v)), "Native timetable mismatch " + count);
                Require(timetable.ActivityAt(date) == timetable.CaptureActivities()[0] &&
                    timetable.ActivityAt(date.AddHours(23).AddMinutes(59)) == timetable.CaptureActivities()[55], "Native slot time boundary");
                count++;
            }
            Require(count == 576, "Native timetable fixture count");
            Debug.Log("LOVEPLUS_LPLUS_TIMETABLE_OK: " + count);
        }
        private static void Require(bool value, string detail) { if (!value) throw new InvalidOperationException(detail); }
    }
}
