using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDreamP4SmokeTest
    {
        public static void RunCompletionFromCommandLine()
        {
            LovePlus.Scenario.Editor.LoverDreamIntegrationSmokeTest.RunFromCommandLine();
            RunFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            LovePlus.Scenario.Editor.DreamSessionSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.DreamWeddingPlaybackSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.DreamTextInputSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.DreamInteractionSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.DreamAllSessionSmokeTest.RunAll();
            LovePlus.Scenario.Editor.DreamAllPlaybackSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.NaturalDreamSmokeTest.RunFromCommandLine();
            LovePlusDreamP3PresentationSmokeTest.Run();
            LovePlusDreamGalleryUiSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_DREAM_P4_CONTRACTS_OK");
        }
    }
}
