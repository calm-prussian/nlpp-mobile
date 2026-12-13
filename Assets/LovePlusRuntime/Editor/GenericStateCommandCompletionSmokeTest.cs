using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class GenericStateCommandCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var noops = RetailGenericNoopSmokeTest.Verify();
            ReviewedStateQuerySmokeTest.Verify();
            var interaction = GenericInteractionStateSmokeTest.Verify();
            var lplus = LplusCommandStateSmokeTest.Verify();
            var travel = GenericTravelPresentationStateSmokeTest.Verify();
            Debug.Log($"LOVEPLUS_GENERIC_STATE_CORE_PASS noops={noops} interaction={interaction} lplus={lplus} travel={travel}; queries logged separately.");
            var content = LovePlus.Content.LovePlusExternalContentScanner.Scan(System.IO.Path.GetFullPath(
                System.Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT") ?? "build/LovePlusContent/v1"));
            var legacy = LegacySkinshipSessionSmokeTest.Verify(content);
            FinalRomSmokeTest.Verify();
            TravelAppointmentSmokeTest.RunFromCommandLine();
            Debug.Log($"LOVEPLUS_GENERIC_STATE_COMPONENTS_PASS noops={noops} interaction={interaction} lplus={lplus} travel={travel} legacy={legacy}; " +
                "query matrices and retained original inputs; see the scope ledger for producer/platform coverage.");
        }
    }
}
