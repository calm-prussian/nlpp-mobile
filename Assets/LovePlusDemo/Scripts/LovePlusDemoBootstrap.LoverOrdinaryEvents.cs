using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverOrdinaryEventSession scheduledEventQueries;

        private void ConfigureLoverOrdinaryEventQueries(NativeCommandRegistry commands)
        {
            DisposeLoverOrdinaryEventQueries();
            if (activePlayMode != DemoPlayMode.ScheduledEvent || storyModeSession?.IsExecutingLoverAction != true ||
                !persistentSession.HasScheduledEventCheckpoint || persistentSession.StoryMode.PendingFollowupEvent?.Subtype == 1 ||
                scenarioDriver.Runtime.LoverDateStageContext != null) return;
            var progression = persistentSession.Progression;
            var clock = storyModeSession.LoverActionTime.Value;
            var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                progression.ProfileConfessionDate, progression.LoverMode.GirlId);
            scheduledEventQueries = new LovePlusLoverOrdinaryEventSession(scenarioDriver.Runtime, commands,
                progression, persistentSession.StoryMode.Profile, storyModeSession.LoverCurrentDay, clock,
                (background, time) => LovePlusRenewalEnvironment.ResolveWithoutReputation(background, time,
                    query => calendar.TryIsDay(time, query, out var value) ? value :
                        throw new NotSupportedException("Ordinary event SpotMood calendar is unavailable: " + query),
                    LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(time)).SpecialSpot);
            LovePlusLoverHomeActionGrade.ConfigureQuery(commands, scheduledActionGrade);
            scheduledInteraction?.GuardSceneCommands(commands, 324);
            scheduledInteraction?.GuardSceneCommands(commands, 144, 145, 203, 204, 205, 206, 207, 208, 304, 315, 316);
        }

        private void DisposeLoverOrdinaryEventQueries()
        {
            scheduledEventQueries?.Dispose(); scheduledEventQueries = null;
        }
    }
}
