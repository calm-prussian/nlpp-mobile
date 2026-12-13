using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateFailureCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            LoverDateFailureCommandSmokeTest.RunFromCommandLine();
            LoverDateFailureScriptFlowSmokeTest.RunFromCommandLine();
            LoverDateReturnTransactionSmokeTest.RunFromCommandLine();
            LoverDateReturnTransactionSmokeTest.RunDateFailureSkipFromCommandLine();
            LoverDateReplayHostSmokeTest.RunFromCommandLine();
            LoverEventReplaySmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_DATE_FAILURE_COMPLETION_PASS native158/159, formal ending logic and actual Date/Skip/Replay transaction components; pixels=0 natural_trigger=0 device=0");
        }
    }
}
