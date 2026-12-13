#if UNITY_EDITOR
using System;
using System.IO;
using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDateFlowCommandCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            DateFlowCommandCompletionSmokeTest.RunAuxiliaryLifetimeFromCommandLine();
            Debug.Log(DateFlowCommandCompletionSmokeTest.RunChecks(root));
            Debug.Log(DateArrivalWeatherOwnerSmokeTest.RunChecks(root));
            var review = Path.Combine(root, "build/date-flow-command-review-20261118/added");
            Debug.Log("LOVEPLUS_DATE_FLOW_ADDED_OK checks=" + LoverDateAddedRelationshipSmokeTest.RunChecks(root,
                Directory.Exists(review) ? review : null));
            LoverDateScriptSmokeTest.RunEntryFromCommandLine();
            LoverDateWaypointSmokeTest.RunFromCommandLine();
            LoverDateDestinationMatchSmokeTest.RunFromCommandLine();
            LoverDateCafeSpotSmokeTest.RunFromCommandLine();
            LoverDateRainyMapSmokeTest.RunFromCommandLine();
            LoverDateReplayHostSmokeTest.RunFromCommandLine();
            RunJourneyRegressions();
            Debug.Log("LOVEPLUS_DATE_FLOW_COMMAND_COMPLETION_OK commands=17; actual Stage/replay, live6/Skip3 controlled journeys; UI=0 device=0");
        }

        private static void RunJourneyRegressions()
        {
            //The full legacy13-case harness was attempted separately. Its
            //extra conversation tails lack later text/touch fixture owners;
            //retain those failures instead of claiming complete qualification.
            const string key = "LOVEPLUS_DATE_SEQUENCE_CASE";
            var previous = Environment.GetEnvironmentVariable(key);
            try
            {
                foreach (var item in new[] { 0, 1, 2, 3, 4, 6 })
                {
                    Environment.SetEnvironmentVariable(key, item.ToString());
                    LoverDateSessionSmokeTest.RunFromCommandLine();
                }
                foreach (var item in new[] { 0, 4, 6 })
                {
                    Environment.SetEnvironmentVariable(key, item.ToString());
                    LoverDateSessionSmokeTest.RunSkipFromCommandLine();
                }
            }
            finally { Environment.SetEnvironmentVariable(key, previous); }
        }
    }
}
#endif
