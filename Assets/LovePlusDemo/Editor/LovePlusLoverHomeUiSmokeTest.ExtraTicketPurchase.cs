using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool rtmOutingExtraTicket;
        private static uint rtmOutingTicketRecord;
        private static readonly List<object> rtmOutingTicketChoices = new List<object>();
        private static object ExtraTicketPurchaseReport => !rtmOutingExtraTicket ? null : new
        {
            ticket = 2, rtmOutingTicketRecord, rtmOutingTicketChoices,
            scope = "Actual new SharedMap, Sunday09:00 Home plan/map spot1 and unfiltered refine/STAT, p936->p939/1 choice2, actual shop20 product2/price35, leave/END and disk reload. Relationship/Feeling240/ability255 are explicit initial fixtures; no ticket, selected token, map unlock or outcome injection."
        };
        private static void ReadExtraTicketPurchaseInput()
        {
            rtmOutingExtraTicket = Environment.GetEnvironmentVariable("LOVEPLUS_RTM_OUTING_EXTRA_TICKET") == "1";
            rtmOutingTicketRecord = 0; rtmOutingTicketChoices.Clear();
            if (!rtmOutingExtraTicket) return;
            Require(rtmOutingPrimaryMask == 0 && rtmDiaryCapacityKind == null, "Ticket purchase requires the real complete inventory/map path.");
            rtmOutingSpot = rtmOutingShopSpot = 1;
        }
        private static void InitializeExtraTicketPurchaseFixture(LovePlusPersistentSession persistent)
        {
            var abilities = new LovePlusPlayerAbilityState(persistent.ScenarioState);
            for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 255);
            persistent.Progression.LoverMode.ApplyClockFeeling(240);
            var stock = new LovePlusLoverSharedStock(persistent.ScenarioState, persistent.Progression.LoverMode.Inventory);
            Require(!stock.IsOwned(2, 2) && stock.TryReadEventSecondaryDate(2, out var raw) && raw == 0,
                "Actual fresh player did not start without the ticket and with constructor-zero secondary date.");
        }
        private static bool IsExtraTicketProduct(LovePlusLoverShopSession shop, Button button)
        {
            var index = int.Parse(button.name.Substring("Lover Outing Shop Product ".Length));
            return shop.Offers[index].Category == 2 && shop.Offers[index].ItemId == 2;
        }
        private static bool DriveExtraTicketPurchaseChoice()
        {
            if (!rtmOutingExtraTicket) return false;
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            var ticket = runtime?.PendingTicket;
            if (ticket?.Kind != ScenarioTicketKind.Choice) return false;
            // p939 calls p084's real menu script, not just its SceneData.
            // Inspect both that active object and its actual p939 call frame.
            var stack = runtime.CaptureDebugSnapshot().callStack;
            Require(runtime.CurrentScenarioObject?.route?.Key == 0x1000540191000000UL &&
                stack.Any(frame => frame.objectIndex == 1 &&
                    (frame.dispatchSourceOffset == 0x242 || frame.dispatchSourceOffset == 0x2da || frame.dispatchSourceOffset == 0x38a)),
                "Unexpected ticket merchant choice: " + ticket.Label + " route=" + runtime.CurrentScenarioObject?.route?.Key.ToString("X16"));
            var buttons = Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                .Where(button => button.name.StartsWith("Scenario Choice ") && button.IsActive() && button.IsInteractable())
                .OrderBy(button => int.Parse(button.name.Substring("Scenario Choice ".Length))).ToArray();
            Require(buttons.Length >= 2, "Original merchant menu has no ticket/leave choices.");
            var selected = rtmOutingPurchases == 0 ? buttons.Single(button => button.name == "Scenario Choice 2") : buttons.Last();
            Capture(rtmOutingPurchases == 0 ? "extra-ticket-merchant" : "extra-ticket-leave");
            if (TryClick(selected)) rtmOutingTicketChoices.Add(new
                { ticket.Label, selected = selected.name, visibleChoices = buttons.Select(button => button.GetComponentInChildren<Text>()?.text).ToArray() });
            return true;
        }
        private static void VerifyExtraTicketPurchase(LovePlusPersistentSession stored)
        {
            var stock = new LovePlusLoverSharedStock(stored.ScenarioState, stored.Progression.LoverMode.Inventory);
            Require(rtmOutingPurchases == 1 && rtmOutingShoppingToken == 0x1003a80032000007UL &&
                stock.IsOwned(2, 2) && stock.ReadRecord(2, 2) == rtmOutingTicketRecord &&
                stock.TryReadEventSecondaryDate(2, out var raw) && raw == 0 && rtmOutingTicketChoices.Count >= 2,
                "Actual map/merchant/purchase/leave did not commit the ticket exactly once.");
            Capture("extra-ticket-purchased-reloaded");
        }
    }
}
