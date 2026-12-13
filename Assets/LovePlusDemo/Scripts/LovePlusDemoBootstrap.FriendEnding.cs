using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ConfigureFriendEndingRuntime(NativeCommandRegistry commands)
        {
            if (activePlayMode != DemoPlayMode.ScheduledEvent || persistentSession == null ||
                persistentSession.Progression.LoverMode.IsActive) return;
            var progression = persistentSession.Progression;
            var ending = new LovePlusFriendEndingContext(progression);
            ending.Configure(commands);
            ending.ConfigureEnding(commands);
        }
    }
}
