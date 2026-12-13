using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testClockSynchronization;
        private static long clockRevisionBefore;
        public static void RunClockSynchronizationFromCommandLine() => Run(false, false, true);

        private static void TickClockSynchronization(LovePlusPersistentSession persistent)
        {
            var panel = Get<GameObject>("loverCalendarRoot");
            if (panel == null || !panel.activeInHierarchy) return;
            if (stage == 70)
            {
                var button = panel.GetComponentsInChildren<Button>().FirstOrDefault(value => value.transform.parent.name == "同步系统时间");
                Require(button != null, "Calendar synchronization entry is missing.");
                if (!TryClick(button)) return;
                stage = 71; return;
            }
            if (stage == 71)
            {
                Require(panel.name == "Synchronize Lover Clock", "Calendar did not open clock confirmation.");
                Capture("clock-before");
                clockRevisionBefore = persistent.Revision;
                var button = panel.GetComponentsInChildren<Button>().First(value => value.transform.parent.name == "确认同步");
                if (!TryClick(button)) return;
                stage = 72; return;
            }
            Require(persistent.Revision > clockRevisionBefore, "Clock confirmation did not save.");
            Require(new LovePlusLoverClockSynchronizationState(persistent.ScenarioState).IsCompleteAt(persistent.StoryMode.LoverCurrentDay.ObservedAt.Value),
                "Clock confirmation did not complete the real Profile transaction.");
            Require(persistent.ScenarioState.ReadNativeValue(LovePlusLoverStatisticsState.ClockChangeCooldownKey) == 30, "Clock confirmation lost original cooldown.");
            Capture("clock-synchronized");
            Require(persistent.TryLoad() && new LovePlusLoverClockSynchronizationState(persistent.ScenarioState).IsCompleteAt(persistent.StoryMode.LoverCurrentDay.ObservedAt.Value),
                "Clock confirmation did not survive disk reload.");
            Finish();
        }
    }
}
