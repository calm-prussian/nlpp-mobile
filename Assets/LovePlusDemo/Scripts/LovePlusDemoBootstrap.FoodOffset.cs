using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private readonly LovePlusFoodTableOffsetCommands.Scene foodOffsetScene = new();

        //Call after the actual host has configured its FoodDraw, not before
        //constructing it and not with a persistent player's guessed girl.
        private void ConfigureFoodOffsetCommands(NativeCommandRegistry commands, ScenarioRuntime runtime, LovePlusLoverModeState lover, Action validateOwner)
        {
            if (runtime == null || lover == null) throw new ArgumentNullException();
            var manager = ResolveScriptFoodDraw();
            foodOffsetScene.ObserveFoodDraw(manager);
            LovePlusFoodTableOffsetCommands.Configure(commands, runtime, new LovePlusFoodTableOffsetCommands.Inputs
            {
                FoodDraw = () => foodOffsetScene.FoodDraw,
                CurrentGirl = () => ResolveScriptDisplayedGirl(runtime, lover),
                PublishCurrentGirl = foodOffsetScene.PublishCurrentGirl,
                Validate = () =>
                {
                    validateOwner?.Invoke();
                    if (!ReferenceEquals(scenarioDriver?.Runtime, runtime) ||
                        !ReferenceEquals(activeScenarioState, runtime.GameState) ||
                        !ReferenceEquals(manager, ResolveScriptFoodDraw()) || manager?.HasFoodOwner == false)
                        throw new InvalidOperationException("Scene83 belongs to a retired FoodDraw/ScriptProcess.");
                }
            });
        }

        private LovePlusLoverFoodManagerState ResolveScriptFoodDraw()
        {
            if (eventGalleryReplay) return null;
            if (activePlayMode == DemoPlayMode.LoverArchiveReplay) return loverArchiveEvent?.FoodManager;
            if (activePlayMode == DemoPlayMode.LoverTravel) return loverTravelSession?.FoodManager;
            if (activePlayMode == DemoPlayMode.LoverDate) return loverDateSession?.FoodManager;
            if (activePlayMode == DemoPlayMode.CallingDate) return callingDateFoodManager;
            if (activePlayMode == DemoPlayMode.DokodemoDate) return dokodemoDateFoodManager;
            if (activePlayMode == DemoPlayMode.LplusHome) return lplusPendingScript?.FoodManager;
            if (loverQuizActivity != null) return loverQuizActivity.FoodManager;
            return IsScheduledLoverScene ? scheduledInteraction?.FoodManager : null;
        }
    }
}
