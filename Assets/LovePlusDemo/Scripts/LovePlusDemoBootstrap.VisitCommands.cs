using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private ScenarioRuntime visitCommandRuntime;

        private void ConfigureVisitCommandOwners(ScenarioRuntime runtime, LovePlusProgressionState progression,
            LovePlusEventGalleryPlaybackContext gallery, LovePlusReviewedStateQueryCommands.Inputs scene,
            byte replay, Action validate)
        {
            if (!ReferenceEquals(visitCommandRuntime, runtime)) RetireVisitCommandOwners();
            visitCommandRuntime = runtime;
            if (LovePlusFriendSpotVisitCommands.HasBinding(runtime))
            {
                LovePlusFriendSpotVisitCommands.AddValidation(runtime, validate);
                return;
            }

            var home = IsScheduledLoverScene ||
                activePlayMode is DemoPlayMode.PostActionReaction or DemoPlayMode.StoryOpening or DemoPlayMode.LplusHome;
            var workingMap = home || LovePlusGirlsRoomQueryCommands.ObserveProcessMapPresence(runtime) == true;
            var globalMap = workingMap && gallery == null ? runtime.GameState : callingNameGlobalMapSource;
            var owner = callingNameGlobalMapOwner;
            var observedMap = workingMap && gallery == null || callingNameGlobalMapObserved;
            LovePlusFriendSpotVisitCommands.Bind(runtime, new LovePlusFriendSpotVisitCommands.Inputs
            {
                Replay = replay,
                C0Present = gallery != null ? false : home ? true :
                    LovePlusGirlsRoomQueryCommands.ObserveProcessMapPresence(runtime),
                MapPresent = observedMap ? globalMap != null : (bool?)null,
                Map = globalMap,
                Background = scene.EffectiveBackground,
                Clock = scene.Clock,
                Grade = () => progression?.LoverMode.IsActive == true
                    ? scheduledActionGrade : runtime.SpotVisitContext?.Grade,
                Extra = () => scene.CalendarMode.HasValue ? scene.CalendarMode.Value != 0 : (bool?)null,
                DatePresent = () => scriptGlobalInputs.DatePresent,
                DateTheaterSelection = () => (loverDateSession?.Date ?? loverArchiveDate?.Date)?.CinemaSelection,
                Validate = () =>
                {
                    validate();
                    if (!workingMap && (!ReferenceEquals(owner, callingNameGlobalMapOwner) ||
                        !ReferenceEquals(globalMap, callingNameGlobalMapSource)))
                        throw new InvalidOperationException("The visit command's global Map owner was replaced.");
                }
            });
        }

        private void RetireVisitCommandOwners()
        {
            if (visitCommandRuntime == null) return;
            LovePlusFriendSpotVisitCommands.Retire(visitCommandRuntime);
            visitCommandRuntime = null;
        }
    }
}
