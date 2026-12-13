using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusCoordinateAppearance CaptureInteractionQueryAppearance(uint girl) =>
            IsExternalFashionSurfaceActive() && scenarioFashionSession?.IsActive == true
                ? fashionPresentation.CaptureScriptQueryAppearance(girl,
                    LovePlusReviewedStateQueryCommands.BackgroundOverride(scenarioDriver.Runtime)) : null;

        private void ShowLoverAccessoryConversation(LovePlusLoverAccessoryConversation menu)
        {
            HideLoverDateMenu();
            var runtime = scenarioDriver.Runtime;
            var ticket = menu.PendingTicket;
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            loverDateMenu = CreateSolidPanel("Date Accessory Conversation", safeAreaRoot, Color.clear);
            LovePlusUiOverlayLayer.Apply(loverDateMenu, canvas);
            var page = loverDateMenu;
            bool OwnsPage() => page != null && page.activeInHierarchy && ReferenceEquals(page, loverDateMenu) &&
                ReferenceEquals(scenarioDriver?.Runtime, runtime) && runtime.Status == ScenarioRuntimeStatus.Suspended &&
                ReferenceEquals(runtime.PendingTicket, ticket);
            CreateSelectionRows(page, menu.Categories.Count, choice => text.Resolve(0x20a, menu.Categories[choice - 1]),
                0, 6, "想聊哪件饰品？", "Date Accessory Choice ", choice =>
                {
                    if (!OwnsPage() || !menu.CompleteMenu(ticket, choice)) return;
                    HideLoverDateMenu(); scenarioDriver.ResumePending((uint)choice);
                }, null, null);
            loverDateExit?.transform.SetAsLastSibling();
        }
    }
}
