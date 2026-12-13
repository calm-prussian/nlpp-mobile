using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFashionCinemaCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            FashionSeasonCommandSmokeTest.RunFromCommandLine();
            FashionAccessoryCommandSmokeTest.RunFromCommandLine();
            CinemaDateCommandsSmokeTest.RunFromCommandLine();
            LovePlusFashionDisplaySmokeTest.RunFromCommandLine();
            LoverFashionLifecycleSmokeTest.RunFromCommandLine();
            LoverDateSpotSelectionSmokeTest.RunFromCommandLine();
            TravelKeepSwimwearSmokeTest.RunFromCommandLine();
            TravelCommandCompletionSmokeTest.RunFromCommandLine();
            LoverEventReplaySmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_FASHION_CINEMA_COMPLETION_PASS thirteen natives; original rules and actual per-scene owners; dependent fashion/cinema/travel/replay regressions; device=0");
        }
    }
}
