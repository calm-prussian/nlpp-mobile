using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class TouchFreeTimeInterruptCommandCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            ScenarioTouchSmokeTest.RunFromCommandLine();
            ScenarioTouchProcessSmokeTest.RunFromCommandLine();
            ScriptProcessInterruptCommandSmokeTest.RunFromCommandLine();
            LoverScriptProcessSmokeTest.RunFromCommandLine();
            SceneCameraSituationSmokeTest.RunFromCommandLine();
            CameraSmokeTest.RunFromCommandLine();
            FreeTimeQueryCommandSmokeTest.RunFromCommandLine();
            FreeTimeAcknowledgementScriptFlowSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_TOUCH_FREETIME_INTERRUPT_COMMAND_COMPLETION_OK");
        }
    }
}
