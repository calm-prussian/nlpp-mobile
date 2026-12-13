using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusReplaySelectSkipCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            ReplaySelectSkipCommandSmokeTest.RunFromCommandLine();
            ReplaySelectSkipCommandSmokeTest.RunDateHostAbsenceFromCommandLine();
            LovePlusReplaySelectSkipHostSmokeTest.RunFromCommandLine();
            ReplaySelectSkipScriptFlowSmokeTest.RunFromCommandLine();
            LovePlusExamCorrectCompletionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_REPLAY_SELECT_SKIP_COMPLETION_PASS original1082 and real Quiz capture/replay alignment; existing exam/Quiz/ordinary regressions; natural_scene=0 pixels=0 device=0");
        }
    }
}
