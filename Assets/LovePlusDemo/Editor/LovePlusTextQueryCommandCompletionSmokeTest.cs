using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTextQueryCommandCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Debug.Log(LovePlusTextQueryAutoSmokeTest.RunChecks());
            Debug.Log(LovePlusTextQueryOwnersHostSmokeTest.RunChecks());
            Debug.Log("LIGHTWEIGHT_QUERY_COMMANDS_PASS checks=" + LightweightQueryCommandsSmokeTest.RunChecks());
            Debug.Log(ScriptTextCommandCompletionSmokeTest.RunChecks());
            Debug.Log(ProcessSelectionLogCommandSmokeTest.RunChecks());
            LoverEmptyScriptTextSmokeTest.RunFromCommandLine();
            LoverSharedScriptTextSmokeTest.RunFromCommandLine();
            Debug.Log(FoodAuxiliaryTextCommandSmokeTest.RunChecks());
            LoverFoodCookingTextSmokeTest.RunFromCommandLine();
            LoverDateClockQueriesSmokeTest.RunFromCommandLine();
            VisibleFashionQueriesSmokeTest.RunFromCommandLine();
            LoverEventArchiveSmokeTest.RunArchiveRegressionsFromCommandLine();
            Debug.Log(LoverEventReplaySmokeTest.RunChecks());
            Debug.Log("LOVEPLUS_TEXT_QUERY_COMMAND_COMPLETION_PASS 17 commands; original fixtures and existing text/calendar/fashion/archive/replay regressions");
        }
    }
}
