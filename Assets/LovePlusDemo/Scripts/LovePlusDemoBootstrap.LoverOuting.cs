using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverOutingScript loverOutingScript;
        private LovePlusLoverDateTextScope loverOutingText;
        private void ConfigureLoverOutingRuntime(NativeCommandRegistry commands)
        {
            if (IsDeferredScene)
            {
                if (loverDeferred.ActionCategory != 2) return;
            }
            else
            {
                if (activePlayMode != DemoPlayMode.ScheduledEvent || storyModeSession?.IsExecutingLoverAction != true) return;
                var plan = storyModeSession.LoverCurrentDay.Plan;
                if (plan.Record(plan.ActiveSlot).Category != 2) return;
            }
            // The scheduled-event checkpoint owns rollback/save. An inventory
            // clone created by the general story host must not overwrite purchases.
            if (!IsDeferredScene) loverItemSession = null;
            loverOutingScript = new LovePlusLoverOutingScript();
            if (IsDeferredScene) loverOutingScript.ConfigureDeferred(commands, scenarioDriver.Runtime, loverDeferred, ShowLoverOutingShop);
            else loverOutingScript.Configure(commands, scenarioDriver.Runtime, persistentSession.Progression,
                persistentSession.StoryMode, storyModeSession.LoverActionTime.Value, ShowLoverOutingShop);
            LovePlusElectronicsOutingMenu.ConfigureLive(commands, scenarioDriver.Runtime, ShowElectronicsOutingMenu);
            loverOutingScript.Shop.BindRegisteredWait(CreateRegisteredShopWait);
            scheduledInteraction?.GuardSceneCommands(commands, 84, 85, 87, 88, 89, 91, 92, 100, 101);
            loverOutingText?.Dispose();
            loverOutingText = null;
            if (IsDeferredScene) LovePlusLoverFoodTextCommands.Configure(commands, scheduledItemText.SetNativeSlot, runtime: scenarioDriver.Runtime);
            else
            {
                loverOutingText = new LovePlusLoverDateTextScope(dialogueTextResolver, LovePlusFriendMailTextCatalog.LoadFromResources());
                LovePlusLoverFoodTextCommands.Configure(commands, loverOutingText.SetNativeSlot, runtime: scenarioDriver.Runtime);
            }
            scenarioDriver.Runtime.RejectGenericPortableCommands = true;
            commands.CompatibilityFallbackApplied += (_, fallback) => throw new NotSupportedException(
                "RTM outing requires original command owner: " + fallback.FunctionId);
        }

        private void ShowElectronicsOutingMenu(ScenarioAsyncTicket ticket)
        {
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            scenarioAdvanceRequested = false;
            ShowLoverNativeSelectionPage(scenarioDriver.Runtime, ticket, LovePlusElectronicsOutingMenu.OptionCount,
                choice => text.Resolve(LovePlusElectronicsOutingMenu.TextGroup, choice - 1), 0,
                "选择地点", "Electronics Choice ", "Electronics Outing", 5);
            EndScenarioLoadingPresentation();
        }

        private void StopLoverOutingUi()
        {
            loverOutingScript?.Dispose();
            HideLoverOutingShop();
            loverOutingText?.Dispose();
            loverOutingText = null;
            loverOutingScript = null;
        }
    }
}
