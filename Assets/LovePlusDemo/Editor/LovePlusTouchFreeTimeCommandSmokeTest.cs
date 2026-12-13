using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTouchFreeTimeCommandSmokeTest
    {
        public static void RunFromCommandLine()
        {
            TouchFreeTimeInterruptCommandCompletionSmokeTest.RunFromCommandLine();
            LovePlusRegisteredAllWaitSmokeTest.RunFromCommandLine();
            LovePlusFreeTimeAcknowledgementHostSmokeTest.RunFromCommandLine();
            SpotChoiceMoveCafeCommandCompletionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_TOUCH_FREETIME_COMMAND_HOSTS_OK");
        }
    }
}
