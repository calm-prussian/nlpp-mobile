using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLplusAstrologyCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            LplusAstrologyCommandSmokeTest.RunFromCommandLine();
            LovePlusLplusAstrologyHostSmokeTest.RunFromCommandLine();
            LplusAstrologyScriptFlowSmokeTest.RunFromCommandLine();
            LplusCommandStateSmokeTest.RunFromCommandLine();
            LplusHomeSessionSmokeTest.RunFromCommandLine();
            LplusScriptClockSmokeTest.RunFromCommandLine();
            LovePlusLplusLifetimeSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_LPLUS_ASTROLOGY_COMPLETION_PASS original478/479/480, actual L+ host and formal script logic; existing state/clock/lifetime regressions; natural_scene=0 pixels=0 device=0");
        }
    }
}
