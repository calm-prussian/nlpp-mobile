using System;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusScenarioSeasonControlSmokeTest
    {
        [MenuItem("LovePlus/Verify Scenario Season Debug Control")]
        public static void RunFromMenu()
        {
            Run();
            EditorUtility.DisplayDialog(
                "LovePlus",
                "Scenario season debug control passed.",
                "OK");
        }

        public static void RunFromCommandLine()
        {
            Run();
            Debug.Log("LOVEPLUS_SCENARIO_SEASON_DEBUG_CONTROL_OK");
        }

        private static void Run()
        {
            var control = new LovePlusScenarioSeasonControl();
            Require(!control.HasDebugOverride, "new control was not automatic");
            Require(
                control.Resolve(Date(2026, 3, 1)) == 0 &&
                control.Resolve(Date(2026, 6, 1)) == 1 &&
                control.Resolve(Date(2026, 9, 1)) == 2 &&
                control.Resolve(Date(2026, 12, 1)) == 3,
                "automatic mode did not follow the original calendar month");

            control.SetDebugOverride(3);
            Require(
                control.HasDebugOverride &&
                control.DebugOverride == 3 &&
                control.Resolve(Date(2026, 4, 1)) == 3 &&
                control.Resolve(null) == 3,
                "winter override did not replace calendar resolution");

            control.UseGameCalendar();
            Require(
                !control.HasDebugOverride &&
                control.Resolve(Date(2026, 8, 31)) == 1 &&
                control.Resolve(Date(2026, 12, 31)) == 3,
                "automatic mode did not restore calendar resolution");

            var rejected = false;
            try
            {
                control.SetDebugOverride(4);
            }
            catch (ArgumentOutOfRangeException)
            {
                rejected = true;
            }
            Require(rejected, "out-of-range override was accepted");
        }

        private static LovePlus.Scenario.LovePlusOriginalCalendarDate Date(
            int year,
            int month,
            int day) =>
            new LovePlus.Scenario.LovePlusOriginalCalendarDate(
                year,
                month,
                day,
                "scenario-season-smoke");

        private static void Require(bool condition, string detail)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Scenario season debug control smoke failed: " + detail);
            }
        }
    }
}
