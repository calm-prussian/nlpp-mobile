using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCallingNameCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Debug.Log("HER_NAME_COMMANDS_PASS checks=" + HerNameCommandSmokeTest.RunChecks());
            Debug.Log(PlayerNameCommandCompletionSmokeTest.RunChecks());
            Debug.Log(CallingNameCommandsSmokeTest.RunChecks());
            Debug.Log(CallingNameHostCompletionSmokeTest.RunChecks());
            LoverHerNameSmokeTest.RunFromCommandLine();
            LoverPlayerNameSmokeTest.RunFromCommandLine();
            NativeNameVoiceSmokeTest.RunFromCommandLine();
            LoverDateTextSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_CALLING_NAME_COMPLETION_OK");
        }
    }
}
