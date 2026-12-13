using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDreamIntegrationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var checks = new Action[]
            {
                LoverRtcLifecycleSmokeTest.RunAll,
                LoverSkinshipHostSmokeTest.RunAll,
                LoverShopOriginalScriptSmokeTest.RunFromCommandLine,
                LoverQuizSmokeTest.RunFromCommandLine,
                LoverFeelingTickSmokeTest.RunAll,
                LoverFoodRecordSmokeTest.RunFromCommandLine,
                LoverUmbrellaOriginalScriptSmokeTest.RunFromCommandLine,
                LoverHomeLifecycleSmokeTest.RunAll,
                LoverShopSmokeTest.RunFromCommandLine,
                LoverLiveSleepSmokeTest.RunFromCommandLine,
                LoverCalendarSmokeTest.RunFromCommandLine,
                LoverWeatherSmokeTest.RunFromCommandLine,
                LoverAppearanceSmokeTest.RunFromCommandLine,
                LoverActivityStatisticsSmokeTest.RunFromCommandLine,
                LoverStatisticsSmokeTest.RunFromCommandLine,
                LoverModeStateSmokeTest.RunFromCommandLine,
                LoginDayCounterSmokeTest.RunFromCommandLine,
                LoverDateOwnerHostSmokeTest.RunFromCommandLine,
                LoverSleepSessionSmokeTest.RunFromCommandLine,
                LoverSleepHostSmokeTest.RunFromCommandLine,
                LoverDreamConditionSmokeTest.RunFromCommandLine,
                LoverSleepEventResolverSmokeTest.RunFromCommandLine,
                LoverConfessionHostSmokeTest.RunFromCommandLine,
                TitleGirlSelectionSmokeTest.RunAll,
                NaturalDreamSmokeTest.RunFromCommandLine,
            };
            var failures = new List<Exception>();
            foreach (var check in checks)
            {
                var name = check.Method.DeclaringType.Name;
                Debug.Log("LOVEPLUS_INTEGRATION_BEGIN: " + name);
                try { check(); }
                catch (Exception exception)
                {
                    failures.Add(new InvalidOperationException(name + " failed", exception));
                    Debug.LogException(exception);
                }
            }
            if (failures.Count != 0) throw new AggregateException("Lover integration failures", failures);
            Debug.Log("LOVEPLUS_LOVER_DREAM_INTEGRATION_OK");
        }
    }
}
