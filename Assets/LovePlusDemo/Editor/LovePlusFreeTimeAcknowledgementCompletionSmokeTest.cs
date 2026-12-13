using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFreeTimeAcknowledgementCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            FreeTimeAcknowledgementCommandSmokeTest.RunFromCommandLine();
            FreeTimeAcknowledgementScriptFlowSmokeTest.RunFromCommandLine();
            LovePlusFreeTimeAcknowledgementHostSmokeTest.RunFromCommandLine();
            LoverFreeTimeSmokeTest.RunFromCommandLine();
            CallingDateFreeTimeSmokeTest.RunFromCommandLine();
            SpecialDateFreeTimeSmokeTest.RunFromCommandLine();
            LoverGirlRoomFreeTimeSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_FREE_TIME_ACKNOWLEDGEMENT_COMPLETION_PASS core/formal/actual-host/existing-modes; pixels=0 device=0");
        }
    }
}
