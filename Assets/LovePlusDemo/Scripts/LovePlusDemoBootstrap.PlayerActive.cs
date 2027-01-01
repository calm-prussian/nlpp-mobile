using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusPlayerActiveSession playerActiveSession;

        private void ConfigurePlayerActiveRuntime(NativeCommandRegistry commands)
        {
            playerActiveSession = null;
            // SkipModeHome 4c150c leaves Context+88 (PlayerActive) NULL so Skip never charges RTM Active.
            if (IsSkipActionScene ||
                activePlayMode != DemoPlayMode.Story && activePlayMode != DemoPlayMode.StoryOpening &&
                !IsScheduledLoverScene && activePlayMode != DemoPlayMode.PostActionReaction) return;
            //This owner is only for actual gameplay Active costs (including
            //the scheduled interaction). Missing legacy Active cannot block
            //native100's independent Player personality axis.
            if (ScheduledLoverProgression.PlayerActive == null) return;
            playerActiveSession = new LovePlusPlayerActiveSession(ScheduledLoverProgression);
            playerActiveSession.Configure(commands);
        }

        private void CommitPlayerActiveRuntime()
        {
            if (playerActiveSession != null && !playerActiveSession.IsCommitted)
                playerActiveSession.Commit(scenarioDriver.Runtime);
        }
    }
}
