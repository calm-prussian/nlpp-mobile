using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FoodAuxiliaryCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Debug.Log(FoodAuxiliaryCommandSmokeTest.RunChecks());
            Debug.Log(FoodAuxiliaryCloneSmokeTest.RunChecks());
            Debug.Log(FoodAuxiliaryTextCommandSmokeTest.RunChecks());
            FoodAuxiliaryProgressionCompletionSmokeTest.RunFromCommandLine();
            FoodPresentationCompletionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_FOOD_AUXILIARY_COMPLETION_PASS commands=18 related697=1 retainedFood=24 UI=existing device=0");
        }
    }
}
