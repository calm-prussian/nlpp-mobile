using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool deferredOuting, deferredOutingMedia, deferredOutingCancelledPurchase;
        private static bool deferredElectronics;
        private static bool deferredFleaMarket;
        private static int deferredFleaPurchase, deferredFleaMenuSize;
        private static Button.ButtonClickedEvent deferredElectronicsRetiredChoice;
        private static int deferredElectronicsSelections, deferredElectronicsStaleChecks, deferredElectronicsDispatches;
        private static int deferredElectronicsShopCancels;
        private static uint? deferredHobbyExpected;
        private static int deferredHobbyLiveReads, deferredHobbyReplayReads;
        private static ScenarioRuntime deferredHobbyRuntime;
        private static int? deferredProgrammeSpot;
        private static int deferredCinemaChoice;
        private static ScenarioRuntime deferredProgrammeRuntime;
        private static readonly List<long> deferredProgrammeLive = new List<long>();
        private static readonly List<long> deferredProgrammeReplay = new List<long>();
        private static bool deferredOutingRtmRegression;
        private static int deferredOutingRunPurchases, deferredOutingPurchases, deferredOutingPrice, deferredOutingItem;
        // p939 object 1 selects shops 16, 20, 17, 18, 19 in that order.
        private static int DeferredOutingCategory => deferredFleaPurchase switch
        { 2 => 2, 5 => 0, _ => deferredOutingMedia ? 1 : 6 };
        private static object DeferredOutingReport => new { enabled = deferredOuting, deferredOutingMedia, deferredOutingRtmRegression, deferredOutingRunPurchases,
            deferredOutingPurchases, deferredOutingPrice, deferredOutingItem, deferredOutingCancelledPurchase,
            deferredElectronics, deferredElectronicsSelections, deferredElectronicsStaleChecks, deferredElectronicsDispatches,
            deferredElectronicsShopCancels,
            ordinaryReplayElectronicsChoice,
            ordinaryReplayElectronicsReads, ordinaryReplayElectronicsDispatches,
            deferredProgrammeLive, deferredProgrammeReplay, deferredCinemaChoice, deferredFleaMarket, deferredFleaPurchase,
            deferredFleaMenuSize, deferredHobbyExpected, deferredHobbyLiveReads, deferredHobbyReplayReads };

        private static void ResetDeferredHobby(bool enabled)
        {
            deferredHobbyExpected = null;
            deferredHobbyLiveReads = deferredHobbyReplayReads = 0;
            deferredHobbyRuntime = null;
            if (!enabled) return;
            var value = Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_HOBBY_ITEM") ?? "65535";
            Require(uint.TryParse(value, out var item) && (item <= 70 || item == ushort.MaxValue),
                "The souvenir fixture requires an original item or the absent sentinel.");
            deferredHobbyExpected = item;
        }

        private static void ObserveDeferredHobby(ScenarioRuntime vm)
        {
            if (!deferredHobbyExpected.HasValue || vm == null || ReferenceEquals(vm, deferredHobbyRuntime) ||
                deferredPhase != 8 && deferredPhase != 13) return;
            deferredHobbyRuntime = vm;
            var replay = deferredPhase == 13;
            vm.NativeCommandExecuted += (context, result) =>
            {
                if (context.Operation.function_id != 320) return;
                Require(context.RequireLastArgument() == 308 && result.ReturnValue == deferredHobbyExpected.Value,
                    $"The original sports shop returned souvenir {result.ReturnValue} instead of {deferredHobbyExpected.Value}.");
                if (replay) deferredHobbyReplayReads++;
                else deferredHobbyLiveReads++;
            };
        }

        private static void VerifyDeferredHobbyAward(LovePlusPersistentSession live, LovePlusLoadedSave source)
        {
            if (!deferredHobbyExpected.HasValue) return;
            Require(deferredChoices == 1, "The shopping complex missed the original sports shop choice.");
            const uint parkBook = LovePlusLoverCouponInventory.KnownKey + 0x10;
            const uint sportsSouvenir = parkBook + 40;
            Require(live.ScenarioState.ReadNativeValue(parkBook) == source.ScenarioState.ReadNativeValue(parkBook),
                "The sports shop awarded the unrelated park book.");
            var expected = deferredHobbyExpected == 40
                ? 0x03000000u | (uint)(deferredDate.Year - 2000 | deferredDate.Month << 8 | deferredDate.Day << 16)
                : source.ScenarioState.ReadNativeValue(sportsSouvenir);
            Require(live.ScenarioState.ReadNativeValue(sportsSouvenir) == expected,
                "The sports shop awarded the wrong souvenir or overwrote its acquisition date.");
        }

        private static void ResetDeferredFleaMarket(bool enabled)
        {
            deferredFleaMarket = enabled;
            deferredFleaPurchase = deferredFleaMenuSize = 0;
            if (enabled)
            {
                var choice = Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_FLEA_PURCHASE") ?? "0";
                Require(int.TryParse(choice, out deferredFleaPurchase) && deferredFleaPurchase >= 0 && deferredFleaPurchase <= 5,
                    "The flea-market fixture requires an original choice or leave.");
                var size = Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_FLEA_OPTIONS") ?? "4";
                Require(int.TryParse(size, out deferredFleaMenuSize) && deferredFleaMenuSize is 4 or 5 or 6 &&
                    deferredFleaPurchase < deferredFleaMenuSize, "The flea-market choice is unavailable in this original menu.");
            }
        }

        private static uint DeferredFleaChoice(ScenarioAsyncTicket ticket)
        {
            Require(ticket.Payload == (uint)deferredFleaMenuSize,
                $"Flea-market location level should show {deferredFleaMenuSize} options, saw {ticket.Payload}.");
            return deferredFleaPurchase != 0 && deferredOutingRunPurchases == 0 ? (uint)deferredFleaPurchase : ticket.Payload;
        }

        private static void ResetDeferredProgramme(int? spot)
        {
            deferredProgrammeSpot = spot is 3 or 101 or 301 ? spot : null;
            deferredCinemaChoice = 0;
            if (spot == 3)
            {
                var choice = Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_UI_CINEMA_CHOICE") ?? "1";
                Require(int.TryParse(choice, out deferredCinemaChoice) && deferredCinemaChoice is 1 or 2,
                    "The cinema fixture requires one of its two actual choices.");
            }
            deferredProgrammeRuntime = null;
            deferredProgrammeLive.Clear();
            deferredProgrammeReplay.Clear();
        }

        private static void ObserveDeferredProgramme()
        {
            if (!deferredProgrammeSpot.HasValue || deferredPhase != 8 && deferredPhase != 13) return;
            var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (vm == null || ReferenceEquals(vm, deferredProgrammeRuntime)) return;
            deferredProgrammeRuntime = vm;
            var replay = deferredPhase == 13;
            var observed = replay ? deferredProgrammeReplay : deferredProgrammeLive;
            var film = deferredCinemaChoice == 2 ? 6u : 7u;
            var filmSpot = deferredCinemaChoice == 2 ? 10201 : 10202;
            byte? movieVisitsBefore = null;
            vm.NativeCommandExecuted += (context, result) =>
            {
                var native = context.Operation.function_id;
                if (deferredProgrammeSpot == 3 && native == 73)
                {
                    Require(context.RequireLastArgument() == film, "The cinema played the wrong film.");
                    if (replay)
                        Require(movieVisitsBefore.HasValue && LovePlusFriendSpotCounts.Read(context.GameState, 0, filmSpot) == movieVisitsBefore.Value,
                            "A replay presentation changed the private movie visit counter.");
                    observed.Add(native);
                    return;
                }
                // Locked ARM, 2026-09-19 (the following Home day uses a different week).
                uint? expected = native switch
                {
                    321 when deferredProgrammeSpot == 3 => (uint)context.Arguments.Count,
                    373 when deferredProgrammeSpot == 3 => film,
                    1001 when deferredProgrammeSpot == 3 => film - 6,
                    374 => 3u, 375 => 7u, 1002 => 3u, 1003 => 1u, _ => null,
                };
                if (!expected.HasValue) return;
                Require(result.ReturnValue == expected.Value, $"Original outing native {native} returned {result.ReturnValue} instead of {expected.Value}.");
                if (native == 1001) movieVisitsBefore = LovePlusFriendSpotCounts.Read(context.GameState, 0, filmSpot);
                observed.Add(native);
            };
        }

        private static void VerifyDeferredProgramme()
        {
            var required = deferredProgrammeSpot switch
            {
                3 => new long[] { 321, 373, 1001, 73 },
                101 => new long[] { 374, 1002 },
                301 => new long[] { 375, 1003 },
                _ => null,
            };
            if (required != null)
                Require(required.All(deferredProgrammeLive.Contains) && deferredProgrammeLive.SequenceEqual(deferredProgrammeReplay),
                    "The original selection, programme and type were not reproduced in the diary.");
        }

        private static void ResetDeferredElectronics(bool enabled)
        {
            deferredElectronics = enabled;
            deferredElectronicsRetiredChoice = null;
            deferredElectronicsSelections = deferredElectronicsStaleChecks = deferredElectronicsDispatches = 0;
            deferredElectronicsShopCancels = 0;
            ordinaryReplayElectronicsChoice = null;
            if (enabled)
            {
                var value = Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_ELECTRONICS_CHOICE") ?? "7";
                Require(uint.TryParse(value, out var option) && option >= 1 && option <= LovePlusElectronicsOutingMenu.OptionCount,
                    "The deferred electronics test needs one of the seven original menu choices.");
                ordinaryReplayElectronicsChoice = option;
            }
            ordinaryReplayElectronicsRuntime = null;
            ordinaryReplayElectronicsReads = ordinaryReplayElectronicsDispatches = 0;
        }

        private static bool ReachDeferredElectronicsMenu(ScenarioRuntime vm, bool select)
        {
            var ticket = vm?.PendingTicket;
            if (!LovePlusElectronicsOutingMenu.IsChoice(ticket))
            {
                if (ticket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
                deferredReady = EditorApplication.timeSinceStartup + .12;
                return false;
            }
            var menu = Get<GameObject>("loverDateMenu");
            Require(menu?.activeInHierarchy == true, "Deferred electronics choice has no live menu.");
            var name = "Electronics Choice " + ordinaryReplayElectronicsChoice.Value;
            var choice = menu.GetComponentsInChildren<Button>().SingleOrDefault(button => button.name == name);
            if (choice == null)
            {
                ClickPanelButton(menu, "下一页");
                return false;
            }
            if (!select)
            {
                deferredElectronicsRetiredChoice = choice.onClick;
                return true;
            }
            deferredElectronicsRetiredChoice.Invoke();
            Require(ReferenceEquals(ticket, vm.PendingTicket) && ReferenceEquals(menu, Get<GameObject>("loverDateMenu")),
                "A retired electronics choice advanced the replacement activity.");
            Capture("deferred-electronics-choice");
            void ObserveDestination(ScenarioOperation operation)
            {
                if (vm.CurrentScenarioObject.index != 94 || operation.op != "dispatch_id") return;
                Require(operation.dispatch_id == ElectronicsDestinationDialogue[ordinaryReplayElectronicsChoice.Value - 1],
                    "The live electronics choice dispatched dialogue for a different destination.");
                vm.OperationExecuted -= ObserveDestination;
                deferredElectronicsDispatches++;
            }
            vm.OperationExecuted += ObserveDestination;
            if (!TryClick(choice))
            {
                vm.OperationExecuted -= ObserveDestination;
                return false;
            }
            deferredElectronicsStaleChecks++;
            deferredElectronicsSelections++;
            return true;
        }

        private static bool LeaveDeferredUnpurchasedShop(ScenarioRuntime vm)
        {
            if (!deferredElectronics && !deferredHobbyExpected.HasValue) return false;
            var panel = Get<GameObject>("loverOutingShopRoot");
            if (panel?.activeInHierarchy != true) return false;
            var shop = Get<LovePlusLoverOutingScript>("loverOutingScript")?.Shop;
            Require(shop?.IsPending == true && vm.RegisteredAsyncCommands.Contains(908u),
                "The merchant must belong to the actual registered shop wait.");
            RememberShopInputs(panel);
            Capture(deferredElectronics ? "deferred-electronics-shop-" + deferredElectronicsShopCancels : "deferred-hobby-shop");
            if (TryClick(panel.GetComponentsInChildren<Button>().Single(b => b.name == "Lover Outing Shop Cancel")))
            {
                VerifyRetiredShopInputs("loverOutingShopRoot", vm.GameState);
                if (deferredElectronics) deferredElectronicsShopCancels++;
            }
            return true;
        }

        public static void RunIsolatedRtmOutingRegressionFromCommandLine()
        {
            deferredSettings = System.IO.File.ReadAllBytes("ProjectSettings/ProjectSettings.asset");
            deferredSettingsSha = ArchiveReplayHash(deferredSettings);
            deferredCompany = PlayerSettings.companyName; deferredProduct = PlayerSettings.productName;
            deferredHd = LovePlusHighDefinitionUi.Enabled; deferredEnvironment = true; deferredCopy = null;
            try
            {
                PlayerSettings.companyName = "LovePlusQA";
                PlayerSettings.productName = "Deferred-Outing-RTM-" + Guid.NewGuid().ToString("N");
                deferredOutingRtmRegression = true;
                RunRtmOutingFromCommandLine();
            }
            catch { RestoreDeferredEnvironment(); throw; }
        }

        private static void ResetDeferredOuting(bool enabled, bool media)
        {
            deferredOuting = enabled; deferredOutingMedia = media; deferredOutingCancelledPurchase = false;
            deferredOutingRtmRegression = false;
            deferredOutingRunPurchases = deferredOutingPurchases = deferredOutingPrice = 0; deferredOutingItem = -1;
        }

        private static bool DriveDeferredOutingShop()
        {
            if (!deferredOuting) return false;
            var panel = Get<GameObject>("loverOutingShopRoot");
            if (panel?.activeInHierarchy != true) return false;
            deferredReady = EditorApplication.timeSinceStartup + .25;
            var activity = Get<LovePlusLoverDeferredEventSession>("loverDeferred");
            var script = Get<LovePlusLoverOutingScript>("loverOutingScript");
            Require(activity != null && script?.Shop != null && script.Shop.IsPending, "Deferred shop lost its activity.");
            Require(activity.ActionCategory == 2 && activity.Historical && activity.Story.LoverCurrentDay.Plan.Record(0).Category != 2,
                "Deferred shop borrowed today's outing plan instead of its actual historical category.");
            var lover = activity.Progression.LoverMode; var shop = script.Shop;
            Require(ReferenceEquals(shop.Inventory, lover.Inventory) &&
                ReferenceEquals(Get<LovePlusLoverItemSession>("loverItemSession")?.Inventory, lover.Inventory),
                "Shop, gift and activity inventories are different owners.");
            if (deferredOutingRunPurchases != 0)
            { TryClick(panel.GetComponentsInChildren<Button>().Single(b => b.name == "Lover Outing Shop Cancel")); return true; }
            RememberShopInputs(panel);
            var product = panel.GetComponentsInChildren<Button>().FirstOrDefault(b =>
                b.name.StartsWith("Lover Outing Shop Product ") && b.IsInteractable() &&
                shop.Price(int.Parse(b.name.Substring("Lover Outing Shop Product ".Length))) <= lover.Wallet.balance);
            Require(product != null, "Deferred shop has no affordable real product.");
            var index = int.Parse(product.name.Substring("Lover Outing Shop Product ".Length));
            var offer = shop.Offers[index]; Require(offer.Category == DeferredOutingCategory, "Selected store produced a different inventory category.");
            var before = lover.Wallet.balance; var price = shop.Price(index);
            Capture("deferred-outing-shop-" + deferredPhase);
            if (!TryPurchaseShopProduct(product, "Lover Outing Shop")) return true;
            Require(lover.Wallet.balance == before - price, "Deferred purchase did not deduct its actual private price.");
            VerifyRetiredShopInputs("loverOutingShopRoot", activity.State);
            deferredOutingRunPurchases++; deferredOutingPurchases++;
            deferredOutingPrice = price; deferredOutingItem = offer.ItemId;
            return true;
        }

        private static bool WaitForDeferredOutingCancellation(LovePlusPersistentSession live, ScenarioRuntime vm)
        {
            if (!deferredOuting) return false;
            if (DriveDeferredOutingShop()) return true;
            if (deferredOutingRunPurchases != 0) return vm?.PendingTicket?.Kind != ScenarioTicketKind.Dialogue;
            if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
            else if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
            {
                var name = "Scenario Choice " + (deferredFleaMarket ? DeferredFleaChoice(vm.PendingTicket) : 1u);
                var choice = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == name && b.IsInteractable());
                if (choice != null) TryClick(choice);
            }
            deferredReady = EditorApplication.timeSinceStartup + .2;
            return true;
        }

        private static void VerifyDeferredOutingPurchaseRollback(LovePlusPersistentSession live)
        {
            if (!deferredOuting) return;
            Require(deferredOutingRunPurchases == 1, "The abandoned outing must include one actual private purchase.");
            VerifyRetiredShopInputs("loverOutingShopRoot", live.ScenarioState);
        }

        private static void VerifyCompletedDeferredOuting(LovePlusPersistentSession live, LovePlusLoadedSave source)
        {
            if (deferredFleaMarket && deferredFleaPurchase == 0)
            {
                var after = live.Progression.LoverMode; var before = source.Progression.LoverMode;
                Require(after.Wallet.balance == before.Wallet.balance &&
                    JsonConvert.SerializeObject(after.Inventory) == JsonConvert.SerializeObject(before.Inventory),
                    "Leaving the flea market changed the wallet or gift inventory.");
            }
            if (!deferredOuting) return;
            var expectedPurchases = deferredTestFault ? 3 : 2;
            Require(deferredOutingCancelledPurchase && (!deferredTestFault || deferredFaultRecovered) &&
                deferredOutingPurchases == expectedPurchases && deferredOutingRunPurchases == 1,
                "Expected one actual purchase per attempt, with only the final purchase saved.");
            var lover = live.Progression.LoverMode; var previous = source.Progression.LoverMode;
            Require(live.Progression.PlayerActive.Current == source.Progression.PlayerActive.Current,
                "Deferred execution charged the old plan's Active cost again.");
            Require(lover.Wallet.balance == previous.Wallet.balance - deferredOutingPrice,
                "Inventory clone lost the purchase or save retry charged twice.");
            var category = DeferredOutingCategory;
            if (category != 6)
            {
                var stock = new LovePlusLoverSharedStock(live.ScenarioState, lover.Inventory);
                var oldStock = new LovePlusLoverSharedStock(source.ScenarioState, previous.Inventory);
                var date = (uint)(deferredDate.Year - 2000 | deferredDate.Month << 8 | deferredDate.Day << 16);
                Require(stock.CountOwned(category) == oldStock.CountOwned(category) + 1 &&
                    stock.IsOwned(category, deferredOutingItem) && (stock.ReadRecord(category, deferredOutingItem) & 0xffffff) == date,
                    "Deferred independent stock purchase was lost or dated using today's clock.");
                var inventory = JObject.Parse(JsonConvert.SerializeObject(lover.Inventory));
                var sourceInventory = JObject.Parse(JsonConvert.SerializeObject(previous.Inventory));
                foreach (var key in new[] { "owned", "status", "purchaseRecord" })
                    Require(JToken.DeepEquals(inventory[key], sourceInventory[key]), "Independent shop changed retained primary history: " + key);
            }
            else
            {
                Require(lover.Inventory.CountOwned() == previous.Inventory.CountOwned() + 1,
                    "Deferred primary purchase was lost or duplicated.");
                Require(lover.Inventory.TryReadPurchaseRecord(deferredOutingItem, out var year, out var month, out var day) &&
                    year == unchecked((byte)(deferredDate.Year + 48)) && month == deferredDate.Month && day == deferredDate.Day,
                    "Deferred purchase used today's date instead of the frozen historical script date.");
            }
            Require(JsonConvert.SerializeObject(live.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot()) ==
                JsonConvert.SerializeObject(source.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot()),
                "Deferred outing replaced today's plan with a historical tuple.");
        }
    }
}
