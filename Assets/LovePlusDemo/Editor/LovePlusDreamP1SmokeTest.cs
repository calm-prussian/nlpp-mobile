using UnityEngine;
namespace LovePlus.Demo.Editor
{
    public static class LovePlusDreamP1SmokeTest
    {
        public static void RunFromCommandLine()
        {
            LovePlus.Scenario.Editor.DreamSessionSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.DreamWeddingPlaybackSmokeTest.RunFromCommandLine();
            LovePlusDreamPresentationSmokeTest.RunFromCommandLine();
            LovePlusDreamGalleryUiSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_DREAM_P1_CONTRACTS_OK");
        }
    }
}
