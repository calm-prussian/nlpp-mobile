using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SpotChoiceMoveCafeCommandCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            LoverDateSpotSelectionSmokeTest.RunCompletionFromCommandLine();
            LoverDateRainyMapSmokeTest.RunFromCommandLine();
            LovePlusSpotMoodCommandSmokeTest.Verify();
            LoverSceneTalkCommandSmokeTest.RunFromCommandLine();
            LoverEventReplaySmokeTest.RunFromCommandLine();
            LoverEventReplaySmokeTest.VerifyHomeMapCommands();
            ScheduledSkinshipSessionSmokeTest.RunFromCommandLine();
            LoverDateReplayHostSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_SPOT_CHOICE_MOVE_CAFE_COMMAND_COMPLETION_OK");
        }
    }
}
