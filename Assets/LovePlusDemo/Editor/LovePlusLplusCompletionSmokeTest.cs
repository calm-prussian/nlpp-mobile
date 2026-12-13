using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLplusCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            LplusAuxiliaryCompletionSmokeTest.RunFromCommandLine();
            LplusActivityPropsSmokeTest.RunFromCommandLine();
            LplusTimeToolsCompletionSmokeTest.RunFromCommandLine();
            LplusSharedCompletionSmokeTest.RunFromCommandLine();
            LplusFeatureConditionsSmokeTest.RunFromCommandLine();
            LplusBodyConditionsSmokeTest.RunFromCommandLine();
            LplusKeywordCompletionSmokeTest.RunFromCommandLine();
            LplusKeywordQualificationSmokeTest.RunFromCommandLine();
            LplusConversationIntegrationSmokeTest.RunFromCommandLine();
            LovePlusLplusAuxiliaryUiSmokeTest.RunFromCommandLine();
            LovePlusLplusToolPanelSmokeTest.RunFromCommandLine();
            LovePlusLplusAstrologyCompletionSmokeTest.RunFromCommandLine();
            NativeStateCommandSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_LPLUS_COMPLETION_PASS actual-components/VM/menus/save; full-PlayMode-route-and-device-separate");
        }
    }
}
