using System;
using System.Reflection;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FoodProgressionCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var tests = new[]
            {
                "FoodProgressionNativeSmokeTest", "LoverCookingInitializationSmokeTest",
                "FoodProgressionReplayHostSmokeTest", "LoverFoodPreferenceSmokeTest",
                "LoverFoodRecipeQuerySmokeTest", "LoverFoodCookingOwnerSmokeTest",
                "LoverFoodCookingRecordSmokeTest", "LoverFoodSkillDispatchSmokeTest",
                "LoverFoodRecordSmokeTest", "LoverFoodItemEffectSmokeTest",
                "LoverFoodDateQuerySmokeTest", "LoverCookingExpandedSmokeTest",
                "LoverCookingPreviousSmokeTest", "LoverFoodCollectionSmokeTest",
                "ScheduledFoodSmokeTest", "LoverDateFoodProcessSmokeTest",
                "GiftInventoryReplayIntegrationSmokeTest", "GalleryGiftItemMasterSmokeTest",
                "CapsuleGiftItemMasterSmokeTest", "LoverCallingDatePublicationSmokeTest"
            };
            foreach (var name in tests)
            {
                var type = typeof(FoodProgressionCompletionSmokeTest).Assembly.GetType("LovePlus.Scenario.Editor." + name, true);
                var method = type.GetMethod("RunFromCommandLine", BindingFlags.Public | BindingFlags.Static) ??
                    throw new MissingMethodException(name, "RunFromCommandLine");
                Debug.Log("LOVEPLUS_FOOD_SUITE_START " + name);
                try { method.Invoke(null, null); }
                catch (TargetInvocationException error)
                { throw new InvalidOperationException("Food completion regression failed: " + name, error.InnerException); }
            }
            Debug.Log("LOVEPLUS_FOOD_PROGRESSION_COMPLETION_PASS suites=" + tests.Length +
                " original-contracts/independent-banks/shared-RNG/accepted-coda/save-rollback/real-hosts/replay/private-Master; device=0 UI=existing");
        }
    }
}
