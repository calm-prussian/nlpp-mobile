using System;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LovePlusSpotMoodCommandSmokeTest
    {
        public static void Verify()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var untouched = new ScenarioRuntime(new ScenarioGameState(), commands);
            Need(Read(untouched, 0, uint.MaxValue) == 0, "Absent Process did not clear 859's result.");

            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(2), ScriptBackground = 483 };
            var clock = new DateTime(2026, 9, 13, 12, 59, 31);
            runtime.BindScriptClock(clock);
            var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1);
            var calendar = new LovePlusLoverCalendar(profile, null, 0);
            var root = -1;
            var rootReads = 0;
            var date = new LovePlusLoverDateScriptState();
            var datePresent = false;
            LovePlusSpotMoodCommands.BindApp(runtime, calendar, () => { rootReads++; return root; }, () => datePresent, () => date);
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 483, -1);
            Need(Read(runtime) == 0 && rootReads == 0, "859 substituted the rendered +25c when +25e was -1.");
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 489, 65536 + 483);
            Need(Read(runtime, 99) == 1, "859 ignored the signed +25e or treated replay as a suppression gate.");
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 483, 489);
            Need(Read(runtime) == 0, "859 used 483's mood in place of 489.");
            root = 5;
            Need(Read(runtime) == 1, "859 ignored the matching downloaded root for background 489.");
            root = 6;
            Need(Read(runtime) == 0, "859 read an unrelated downloaded root.");

            datePresent = true;
            date.SetPart(13);
            var readsBeforeSkills = rootReads;
            date.SetSelectedSkills(new[] { 20, 19, -1 });
            Need(Read(runtime, 99, 127) == 0 && rootReads == readsBeforeSkills, "859 read the scene before the earlier skill19.");
            date.SetSelectedSkills(new[] { 20, -1, -1 });
            Need(Read(runtime) == 1 && rootReads == readsBeforeSkills, "859 missed the Date skill20 override.");
            date.SetPart(19);
            Need(Read(runtime) == 0 && rootReads == readsBeforeSkills + 1, "859 applied Date effects outside stages10..18.");

            datePresent = false;
            root = -1;
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 489, 157);
            Need(Read(runtime) == 1, "859 lost the original Sunday sports-day mood.");
            runtime.BindScriptClock(clock.AddDays(1));
            Need(Read(runtime) == 0, "859 used RTC instead of the captured Monday script date.");
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 489, 20);
            Need(Read(runtime) == 0, "859 did not admit the original cinema-programme calculation.");

            LovePlusSpotMoodCommands.BindApp(runtime, calendar, null, () => false, null);
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 489, 489);
            NeedFault(runtime, "859 filled an unobserved current Map root.");
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(2);
            NeedFault(runtime, "859 reused the retired binding after Process replacement.");
            Debug.Log("LOVEPLUS_SPOT_MOOD_COMMAND_OK captured-clock/raw-override/root/Date/replay/lifetime");
        }

        private static uint Read(ScenarioRuntime runtime, params uint[] arguments) =>
            LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(859, arguments));

        private static void NeedFault(ScenarioRuntime runtime, string error)
        {
            try { Read(runtime); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException(error);
        }

        private static void Need(bool value, string error)
        {
            if (!value) throw new InvalidOperationException(error);
        }
    }
}
