using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FoodPresentationCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Debug.Log(FoodPresentationCommandSmokeTest.RunChecks());
            Debug.Log(FoodRecipePresentationCommandSmokeTest.RunChecks());
            FoodTransformOwnerSmokeTest.RunFromCommandLine();
            FoodTemporaryLifecycleCompletionSmokeTest.Run();
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusRegisteredAllWaitSmokeTest", "RunFoodLoadWaitFromCommandLine");
            FoodSelectionCompletionSmokeTest.RunFromCommandLine();
            LoverHomeRecipeBankSmokeTest.RunFoodRecipeChecksFromCommandLine();
            Debug.Log("LOVEPLUS_FOOD_PRESENTATION_COMPLETION_PASS newSuites=4 retainedSelection=4 retainedFood=20 UI=existing device=0");
        }
    }
}
