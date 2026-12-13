using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativePresentationRegression
    {
        public static void RunStoryModelFromCommandLine()
        {
            LovePlus.Scenario.Editor.ScenarioRuntimeSmokeTest.RunCameraFromCommandLine();
            LovePlusNativePhysicsSmokeTest.RunFromCommandLine();
            LovePlusNativePhysicsMatrixSmokeTest.RunFromCommandLine();
            LovePlusNativeSkirtSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_STORY_MODEL_REGRESSION_OK");
        }

        public static void RunFromCommandLine()
        {
            LovePlus.Content.Editor.ExternalContentSmokeTest.RunFromCommandLine();
            LovePlusNativeTevSmokeTest.RunFromCommandLine();
            LovePlusComplexTevSmokeTest.RunFromCommandLine();
            LovePlusNativeRenderStateSmokeTest.RunFromCommandLine();
            LovePlusNativeSamplerSmokeTest.RunFromCommandLine();
            LovePlusNativeManmSmokeTest.RunFromCommandLine();
            LovePlusNativeLightingSmokeTest.RunFromCommandLine();
            LovePlusNativeVertexLightingSmokeTest.RunFromCommandLine();
            LovePlusNativeNonHeadManmSmokeTest.RunFromCommandLine();
            LovePlusNativeMotionTimingSmokeTest.RunFromCommandLine();
            LovePlusNativeMotionRegionSmokeTest.RunFromCommandLine();
            LovePlusNativeAutoUpperSmokeTest.RunFromCommandLine();
            LovePlusNativeSkirtSmokeTest.RunFromCommandLine();
            LovePlusNativeGazeSmokeTest.RunFromCommandLine();
            LovePlusNativeFaceColorSmokeTest.RunFromCommandLine();
            LovePlusNativeFaceCommandSmokeTest.RunFromCommandLine();
            LovePlusNativeFaceBlendSmokeTest.RunFromCommandLine();
            LovePlusNativeMotionOwnerSmokeTest.RunFromCommandLine();
            LovePlusEmbeddedMotionSmokeTest.RunFromCommandLine();
            LovePlusNativeLipSyncSmokeTest.RunFromCommandLine();
            LovePlusSavedAppearanceSmokeTest.RunFromCommandLine();
            LovePlusSuntanMaterialSmokeTest.Run();
            LovePlus.Scenario.Editor.ScenarioRuntimeSmokeTest.RunCameraFromCommandLine();
            LovePlusNativePhysicsSmokeTest.RunFromCommandLine();
            LovePlusNativePhysicsMatrixSmokeTest.RunFromCommandLine();
            LovePlusNativeWindSmokeTest.RunFromCommandLine();
            LovePlusNativeWeatherSmokeTest.RunFromCommandLine();
            LovePlusEmbeddedNativeMaterialSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_NATIVE_PRESENTATION_REGRESSION_OK");
        }
    }
}
