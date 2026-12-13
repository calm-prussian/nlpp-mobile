using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RetailProgressCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RetailProgressCommandSmokeTest.RunFromCommandLine();
            LoverEventReplaySmokeTest.RunRetailProgressFromCommandLine();
            RetailProgressScriptFlowSmokeTest.RunFromCommandLine();
            LoverDateFailureCommandSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_RETAIL_PROGRESS_COMPLETION_PASS 403/488=arity,404/405=0; original formal branches and actual ordinary replay; UI=existing pixels=0 natural_entry=0 device=0");
        }
    }
}
