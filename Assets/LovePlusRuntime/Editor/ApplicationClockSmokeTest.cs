using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ApplicationClockSmokeTest
    {
        public static int Verify(string root)
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/application_clock_native.json")));
            var checks = 0;
            foreach (var row in doc["rows"])
            {
                var state = new ScenarioGameState();
                var statistics = new LovePlusLoverStatisticsState(state);
                statistics.InitializeNewSave();
                var app = new LovePlusApplicationClockState();
                if (!(bool)row["first"]) app.ApplyPrelude(state, (int)row["prior_app"]);
                state.WriteNativeValue(LovePlusLoverStatisticsState.AbsentDaysKey, 37);
                state.WriteNativeValue(LovePlusLoverStatisticsState.MaximumAbsentDaysKey, 17);
                var days = (int)row["days"];
                app.ApplyPrelude(state, days);
                statistics.AdvanceRtcAttendance(days);
                app.ObserveDailyUpdate(days);
                if (state.ReadNativeValue(LovePlusLoverStatisticsState.AbsentDaysKey) != (uint)row["absent"] ||
                    state.ReadNativeValue(LovePlusLoverStatisticsState.MaximumAbsentDaysKey) != (uint)row["maximum"] ||
                    app.AbsentDays != (int)row["application"] || app.FirstObservation != ((int)row["first_after"] != 0))
                    throw new InvalidOperationException("Application clock differs from actual4c3b84: " + row);
                var copied = app.Copy();
                copied.ApplyPrelude(state, 0);
                var fresh = new LovePlusApplicationClockState();
                if (!fresh.FirstObservation || fresh.AbsentDays.HasValue) throw new InvalidOperationException("New application read a previous save's transient clock.");
                checks++;
            }
            return checks;
        }
        public static void RunFromCommandLine() => Debug.Log("APPLICATION_CLOCK_PASS checks=" + Verify(Directory.GetCurrentDirectory()));
    }
}
