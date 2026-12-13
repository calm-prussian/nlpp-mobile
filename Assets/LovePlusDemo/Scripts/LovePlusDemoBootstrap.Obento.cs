using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        //One fresh SystemRoot lifetime; never reset on save/Title/Home/Apply.
        private readonly LovePlusScriptGlobalInputs scriptGlobalInputs = new LovePlusScriptGlobalInputs();
        private IDisposable loverDateGlobalLease, loverReplayDateGlobalLease;

        private uint? CurrentFoodElapsedDay()
        {
            var day = storyModeSession?.LoverCurrentDay;
            return day?.HasClockOwner == true ? (uint?)day.ElapsedDays : null;
        }

        private void ObserveUnsupportedStandbyEntry()
        {
            if (activePlayMode != DemoPlayMode.ScheduledEvent || storyModeSession == null ||
                !storyModeSession.IsExecutingLoverAction && !storyModeSession.IsExecutingLoverHomeInterrupt) return;
            var entry = storyModeSession?.CurrentExecutingEvent;
            //Original4b6658 routes these to task6b, whose phase9/12 owner
            //is not supplied by generic Scheduled. Type7 is not Standby.
            if (entry?.Type == 8 && (entry.Subtype == 46 || entry.Subtype == 47))
                scriptGlobalInputs.InvalidateStandbyPhotography();
        }

        private void ConfigureLoverObentoRuntime(NativeCommandRegistry commands)
        {
            var runtime = scenarioDriver.Runtime;
            //Actual flag/relationship owners are installed by the enclosing
            //scene, including Friend, hidden and private replay processes.
            //Do not replace them with the non-hidden Lover component adapter.
            LovePlusLoverObentoCommands.ConfigureDefault(commands);
            LovePlusLoverObentoCommands.Bind(runtime, scriptGlobalInputs, () =>
            {
                if (!ReferenceEquals(runtime, scenarioDriver?.Runtime))
                    throw new InvalidOperationException("Obento callback belongs to a retired scene VM.");
            });
            // ScheduledEvent also hosts Friend actions, which have no Lover
            // interaction owner. Keep the shared binding; guard only a real
            // Lover interaction, as the other scheduled command adapters do.
            if (IsScheduledLoverScene && scheduledInteraction != null)
                scheduledInteraction.GuardSceneCommands(commands, 660);
        }
    }
}
