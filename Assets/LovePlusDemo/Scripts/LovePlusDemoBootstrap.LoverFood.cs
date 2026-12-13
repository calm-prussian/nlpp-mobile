using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ConfigureLoverFoodRuntime(NativeCommandRegistry commands)
        {
            // Gallery/replay processes intentionally have no persistent meal owner.
            if (activePlayMode != DemoPlayMode.ScheduledEvent &&
                activePlayMode != DemoPlayMode.PostActionReaction &&
                activePlayMode != DemoPlayMode.StoryOpening &&
                activePlayMode != DemoPlayMode.LoverShop) return;
            LovePlusLoverFoodSession.Register(commands);
            var runtime = scenarioDriver.Runtime;
            var progression = persistentSession.Progression;
            DateTime date; uint day;
            if (progression.LoverMode.IsActive)
            {
                var current = storyModeSession.LoverCurrentDay;
                if (current == null || !current.HasClockOwner) return;
                date = current.Date; day = current.ElapsedDays;
            }
            else
            {
                var current = progression.Calendar.OriginalDate;
                date = new DateTime(current.Year, current.Month, current.Day);
                day = checked((uint)progression.Calendar.Day);
            }
            var food = new LovePlusLoverFoodSession(date, day,
                () => runtime.ScriptBackground >= 0 ? runtime.ScriptBackground :
                    runtime.SpotVisitContext?.CurrentBackground ?? -1);
            if (progression.LoverMode.IsActive)
                food.BindCookingOwners(() => (uint)progression.LoverMode.GirlId,
                    loverItemSession?.Inventory ?? progression.LoverMode.Inventory);
            LovePlusLoverFoodSession.Attach(runtime, food);
        }
    }
}
