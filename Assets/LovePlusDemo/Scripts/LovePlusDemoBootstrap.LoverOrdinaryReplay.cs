using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ConfigureLoverOrdinaryArchiveRuntime(NativeCommandRegistry commands)
        {
            var owner = loverArchiveEvent ?? throw new InvalidOperationException("The ordinary archive owner is unavailable.");
            ConfigureScenarioItemSprite(commands, 1);
            owner.Bind(commands, scenarioDriver.Runtime,
                (girl, appearance) => fashionPresentation.ApplyArchivedDateAppearance(girl, appearance),
                lighting => backgroundPresentation.ConfigureNativeLightingEnvironment(unchecked((int)lighting)),
                loadFood: manager => PresentArchiveFood(manager, true), showFood: manager => PresentArchiveFood(manager, false),
                foodInputClock: () => unchecked((ulong)(System.Diagnostics.Stopwatch.GetTimestamp() *
                    (1000000000.0 / System.Diagnostics.Stopwatch.Frequency))),
                foodInputSound: selector => audioPresentation?.PlayFrameSynchronizedEffect(selector),
                recipeMenuBank: EnsureLoverHomeRecipeMenu(), globalInputs: scriptGlobalInputs);
            owner.FoodKvs.BindRegisteredWait(CreateRegisteredFoodKvsWait);
            owner.FoodManager.BindRegisteredLoadWait(CreateRegisteredFoodLoadWait);
            owner.FoodInput.BindReadinessPhase(loverFoodReadinessPhase);
            owner.FoodInput.BindRegisteredWait(CreateRegisteredFoodInputWait);
            loverArchiveText = CreateLoverHomeTextScope();
            var recipeText = loverArchiveText;
            owner.FoodManager.BindRecipeMenuTextSlots(recipeText.SetNativeSlot);
            BindLoverCallingNameText(loverArchiveText, owner.State, owner.Progression.LoverMode, owner.Profile, true);
            loverArchiveText.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(owner.Clock));
            BindSceneCallingNameVoice(ref loverArchiveVoiceNames, loverArchiveText, owner.State,
                owner.Progression.LoverMode, owner.Profile);
            commands.CompatibilityFallbackApplied += (_, fallback) =>
                throw new NotSupportedException("回放尚缺原指令的宿主：" + fallback.FunctionId);
            SetScenarioHud("事件回放", "日记");
        }
    }
}
