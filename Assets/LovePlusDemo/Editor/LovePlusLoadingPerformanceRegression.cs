namespace LovePlus.Demo.Editor
{
    public static class LovePlusLoadingPerformanceRegression
    {
        // Keep cold-start timing in a separate fresh editor process.
        public static void RunFromCommandLine()
        {
            LovePlusScenarioCacheWorkingSetSmokeTest.RunFromCommandLine();
            LovePlusEmbeddedNativeMaterialSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.FriendScheduleExecutionOrderSmokeTest.RunFromCommandLine();
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("LOVEPLUS_SCHEDULE_TIMING_OUTPUT")))
                LovePlusScheduleLoadingBenchmark.RunFromCommandLine();
            UnityEngine.Debug.Log("LOVEPLUS_LOADING_PERFORMANCE_REGRESSION_OK");
        }
    }
}
