using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class GirlsRoomQueryCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            GirlsRoomQueryCommandSmokeTest.RunFromCommandLine();
            GirlsRoomQueryScriptFlowSmokeTest.RunFromCommandLine();
            LoverEventReplaySmokeTest.RunGirlsRoomQueriesFromCommandLine();
            LoverDeferredLiveSmokeTest.RunGirlsRoomQueriesFromCommandLine();
            GirlsRoomQuerySkipHostSmokeTest.RunFromCommandLine();
            LoverQuizSmokeTest.RunStudyParentsFromCommandLine();
            LoverQuizSmokeTest.RunSharedContextRegressionFromCommandLine();
            LoverCosplayTimerSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_GIRLS_ROOM_QUERY_COMPLETION_PASS core/formal/replay/deferred/study/previous-callers/costume; pixels=0 device=0");
        }
    }
}
