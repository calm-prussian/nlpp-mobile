using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDreamP2SmokeTest
    {
        public static void RunFromCommandLine()
        {
            LovePlusDreamP1SmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.DreamTextInputSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.DreamInteractionSmokeTest.RunFromCommandLine();
            LovePlusDreamP2PresentationSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_DREAM_P2_CONTRACTS_OK");
        }
    }
}
