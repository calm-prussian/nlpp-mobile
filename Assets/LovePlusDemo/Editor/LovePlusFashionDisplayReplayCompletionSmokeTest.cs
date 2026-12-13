using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFashionDisplayReplayCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            LovePlusFashionCinemaCompletionSmokeTest.RunFromCommandLine();
            RunReplayHostsFromCommandLine();
        }

        public static void RunReplayHostsFromCommandLine()
        {
            EventGalleryReplayContextSmokeTest.RunFromCommandLine();
            EventGalleryPlaybackContextSmokeTest.RunFromCommandLine();
            LoverEventReplaySmokeTest.RunFashionDisplayFromCommandLine();
            LovePlusFashionDisplayReplayHostSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_FASHION_DISPLAY_REPLAY_COMPLETION_PASS original fashion/cinema/travel/ordinary regressions and actual Gallery/ordinary Bootstrap owners; natural_scene=0 pixels=0 device=0");
        }
    }
}
