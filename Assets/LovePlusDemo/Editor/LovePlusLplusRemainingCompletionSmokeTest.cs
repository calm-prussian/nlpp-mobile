using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLplusRemainingCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            LplusAppearanceCacheSmokeTest.RunFromCommandLine();
            LplusRecognitionExclusionSmokeTest.RunFromCommandLine();
            LplusEventClothingMaskSmokeTest.RunFromCommandLine();
            LplusAlternateCoordinateSmokeTest.RunFromCommandLine();
            LovePlusLplusAppearanceCacheUiSmokeTest.RunFromCommandLine();
            LovePlusLplusCameraClipCompletionSmokeTest.RunFromCommandLine();
            LplusNightwearSmokeTest.RunFromCommandLine();
            LoverMeetingCoordinateSmokeTest.RunFromCommandLine();
            LoverOrdinaryAppearanceSmokeTest.RunFromCommandLine();
            LovePlusLplusCompletionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_LPLUS_REMAINING_COMPLETION_PASS: cache/Lover13/enabled-source/camera/native-waits/previous-Lplus; mobileDpad=excluded AbilityView=deferred device=0");
        }
    }
}
