using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SpecialDayQueryCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var failures = new List<Exception>();
            void Run(Action test)
            {
                try { test(); }
                catch (Exception error) { failures.Add(error); Debug.LogException(error); }
            }
            Run(SpecialDayQueryCommandSmokeTest.RunFromCommandLine);
            Run(TelephoneSpecialDayCommandSmokeTest.RunFromCommandLine);
            Run(LoverEventReplaySmokeTest.RunSpecialDayQueriesFromCommandLine);
            Run(SpecialDayQueryScriptFlowSmokeTest.RunFromCommandLine);
            Run(LoverIncomingTelephoneSmokeTest.RunFromCommandLine);
            Run(LoverCancellationSmokeTest.RunFromCommandLine);
            Run(LoverQuizSmokeTest.RunSharedContextRegressionFromCommandLine);
            Run(LplusAstrologyCommandSmokeTest.RunFromCommandLine);
            Run(LplusScriptClockSmokeTest.RunFromCommandLine);
            Run(LplusCommandStateSmokeTest.RunFromCommandLine);
            if (failures.Count != 0) throw new AggregateException("Special-day query verification failed.", failures);
            Debug.Log("LOVEPLUS_SPECIAL_DAY_QUERY_COMPLETION_PASS 109=actual-Telephone-byte,317=arity,388=zero,494=live-RTC; UI=existing outgoing8=remaining pixels=0 device=0");
        }
    }
}
