using System.IO;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Shared-process integration after merging develop. Individual native
    // oracles remain separate; this exercises actual travel ownership too.
    public static class TravelCommandCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            TravelPreparationCommandSmokeTest.RunFromCommandLine();
            var travel = LoverTravelSessionSmokeTest.Verify(Directory.GetCurrentDirectory());
            var interaction = GenericInteractionStateSmokeTest.Verify();
            Debug.Log("LOVEPLUS_TRAVEL_COMMAND_COMPLETION_PASS travel=" + travel +
                " interaction=" + interaction + " private memorial selection/gift/save/retirement; device=0");
        }
    }
}
