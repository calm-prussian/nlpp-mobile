using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testStandaloneShop;
        private static int shopGirl, shopRound, shopBalance, shopPrice, shopItem;
        private static bool shopEntered, shopSelected, shopAbortTested;
        private static LovePlus.Scenario.Editor.NativeNameVoiceSmokeTest.SceneNameBindingProbe shopNameProbe;
        private static readonly DateTime shopClock = new DateTime(2026, 10, 25, 12, 0, 0);
        private static readonly List<object> shopResults = new List<object>();
        private static readonly List<Button.ButtonClickedEvent> retiredShopInputs = new List<Button.ButtonClickedEvent>();
        private static int shopLifetimeChecks, shopPaginationChecks;
        private static LovePlusScriptTextBank shopTextBank;
        private static int shopTextChecks;
        private static bool ShopTextEnabled => Environment.GetEnvironmentVariable("LOVEPLUS_SHOP_TEXT_QA") == "1";

        public static void RunStandaloneShopFromCommandLine()
        {
            Run(false);
            testStandaloneShop = true;
            shopGirl = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_SHOP_UI_GIRL"), out var girl) ? girl : 0;
            Require(shopGirl >= 0 && shopGirl < 3, "Invalid shop heroine.");
            shopRound = shopLifetimeChecks = shopPaginationChecks = 0;
            shopEntered = shopSelected = shopAbortTested = false; shopNameProbe = null;
            shopResults.Clear(); retiredShopInputs.Clear();
            shopTextBank = null; shopTextChecks = 0;
        }

        private static void InitializeShopFixture(LovePlusDemoBootstrap demo, LovePlusStoryModeSession scheduler)
        {
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(demo, (Func<DateTime>)(() => shopClock));
            scheduler.InitializeLoverHome(observedTime: shopClock);
        }

        private static void TickStandaloneShop(LovePlusPersistentSession persistent)
        {
            if (EditorApplicationTime() < nextInput) return;
            nextInput = EditorApplicationTime() + .15;
            var driver = Get<ScenarioRuntimeDriver>("scenarioDriver");
            var runtime = driver?.Runtime;
            var transaction = Get<LovePlusLoverShopTransaction>("loverShopTransaction");
            var home = Get<GameObject>("loverHomeRoot");
            if (!shopEntered && transaction == null && home?.activeInHierarchy == true &&
                persistent.CanSave && persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                !Get<bool>("scenarioSessionActive"))
            {
                shopBalance = persistent.Progression.LoverMode.Wallet.balance;
                shopPrice = 0; shopItem = -1;
                // This retained host has no current Home button. Invoke its real
                // start method explicitly; do not claim a natural map entrance.
                ObserveShopTextBeforeEntry();
                Call("StartLoverGiftShop"); shopEntered = true; return;
            }
            if (transaction != null && runtime != null && shopNameProbe == null &&
                Get<LovePlusLoverPlayerNameSession>("loverShopVoiceNames") != null)
            {
                shopNameProbe = new LovePlus.Scenario.Editor.NativeNameVoiceSmokeTest.SceneNameBindingProbe(
                    Get<UnityScenarioPresentationSink>("scenarioPresentation"), Get<LovePlusDialogueTextResolver>("dialogueTextResolver"),
                    transaction.State, persistent.Progression.LoverMode, persistent.StoryMode.Profile, shopClock,
                    retainedText: Get<LovePlusScriptTextBank>("loverHomeScriptText"));
                Require(!ReferenceEquals(transaction.State, persistent.ScenarioState), "Shop borrowed live state.");
                VerifyShopTextBinding();
                Capture("shop-script-" + shopRound);
            }
            var root = Get<GameObject>("loverShopRoot");
            if (root?.activeInHierarchy == true && !shopSelected)
            {
                Require(shopNameProbe != null, "Shop request appeared without its text/voice binding.");
                var shop = Get<LovePlusLoverShopSession>("loverShopSession");
                if (shopRound == 2 && !shopAbortTested)
                {
                    var live = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
                    var inventory = JsonConvert.SerializeObject(persistent.Progression.LoverMode.Inventory);
                    RememberShopInputs(root);
                    // Explicit host-stop probe, not a lock-screen/background test.
                    Call("StopOriginalScenario", false);
                    shopNameProbe.VerifyReleased(Get<UnityScenarioPresentationSink>("scenarioPresentation"));
                    VerifyRetiredShopInputs("loverShopRoot", transaction.State);
                    VerifyShopTextRetained();
                    Require(JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) == live &&
                        JsonConvert.SerializeObject(persistent.Progression.LoverMode.Inventory) == inventory &&
                        persistent.Progression.LoverMode.Wallet.balance == shopBalance,
                        "Aborted shop published transaction state or inventory.");
                    Call("StartLoverGiftShop");
                    Require(Get<LovePlusLoverShopTransaction>("loverShopTransaction") != null &&
                        !ReferenceEquals(transaction, Get<LovePlusLoverShopTransaction>("loverShopTransaction")),
                        "A stopped shop blocked its next transaction.");
                    shopNameProbe = null; shopAbortTested = true;
                    return;
                }
                ExerciseShopPagination(root, "Lover Gift Shop", transaction.State);
                root = Get<GameObject>("loverShopRoot");
                var buttons = root.GetComponentsInChildren<Button>();
                RememberShopInputs(root);
                Capture("shop-products-" + shopRound);
                if (shopRound == 1)
                {
                    var product = buttons.First(b => b.name.StartsWith("Lover Gift Shop Product ") &&
                        shop.Price(int.Parse(b.name.Substring("Lover Gift Shop Product ".Length))) <= transaction.Wallet.balance);
                    var index = int.Parse(product.name.Substring("Lover Gift Shop Product ".Length));
                    shopPrice = shop.Price(index); shopItem = shop.Offers[index].ItemId;
                    if (!TryPurchaseShopProduct(product, "Lover Gift Shop")) return;
                    Require(persistent.Progression.LoverMode.Wallet.balance == shopBalance,
                        "Pending shop published its payment before original END.");
                }
                else if (!TryClick(buttons.Single(b => b.name == "Lover Gift Shop Cancel"))) return;
                shopSelected = true;
                VerifyRetiredShopInputs("loverShopRoot", transaction.State);
                return;
            }
            if (shopEntered && shopSelected && transaction == null && home?.activeInHierarchy == true)
            {
                shopNameProbe.VerifyReleased(Get<UnityScenarioPresentationSink>("scenarioPresentation"));
                Require(Get<LovePlusLoverPlayerNameSession>("loverShopVoiceNames") == null,
                    "Completed shop retained its name owner.");
                Require(persistent.Progression.LoverMode.Wallet.balance == shopBalance - shopPrice,
                    "Shop payment was lost or applied twice.");
                if (shopItem >= 0) Require(persistent.Progression.LoverMode.Inventory.owned[shopItem], "Purchased gift is absent.");
                var stored = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output, "saves")), persistent.SlotName);
                Require(stored.TryLoad() && JsonConvert.SerializeObject(stored.Progression.LoverMode.Wallet) ==
                    JsonConvert.SerializeObject(persistent.Progression.LoverMode.Wallet) &&
                    JsonConvert.SerializeObject(stored.Progression.LoverMode.Inventory) ==
                    JsonConvert.SerializeObject(persistent.Progression.LoverMode.Inventory), "Shop result did not survive disk reload.");
                VerifyRetiredShopInputs("loverShopRoot", persistent.ScenarioState);
                VerifyShopTextRetained();
                shopResults.Add(new { shopGirl, shopRound, shopBalance, shopPrice, shopItem });
                Capture("shop-returned-" + shopRound);
                Require(persistent.TryLoad(), "Shop reload failed.");
                Call("RecreateStoryModeSession"); Call("ShowLoverHome");
                shopRound++; shopEntered = shopSelected = false; shopNameProbe = null;
                if (shopRound == 3)
                {
                    File.WriteAllText(Path.Combine(output, "shop-report.json"), JsonConvert.SerializeObject(new
                    {
                        passed = true, shopGirl, shopAbortTested, shopLifetimeChecks, shopPaginationChecks, shopTextChecks, shopResults,
                        scope = "Explicit post-confession fixture and direct retained standalone host start, original p939 cancel/buy/re-entry/END, task bindings and disk reload. No current public map entrance, natural unlock or Android proof."
                    }, Formatting.Indented));
                    Finish();
                }
                return;
            }
            if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
            else if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                Call("OnScenarioChoiceSelected", 0);
        }

        private static bool TryPurchaseShopProduct(Button product, string prefix)
        {
            if (!TryClick(product)) return false;
            var confirm = UnityEngine.Object.FindObjectsOfType<Button>().Single(b => b.name == prefix + " Confirm");
            if (!TryClick(confirm)) return false;
            return TryClick(UnityEngine.Object.FindObjectsOfType<Button>().Single(b => b.name == "Information Confirm"));
        }

        private static double EditorApplicationTime() => UnityEditor.EditorApplication.timeSinceStartup;

        // Explicit observed display inputs, separate from the passive natural
        // writer probe. No qualification, game state, transaction or RNG changes.
        private static void ObserveShopTextBeforeEntry()
        {
            if (!ShopTextEnabled) return;
            using var text = (LovePlusLoverDateTextScope)typeof(LovePlusDemoBootstrap)
                .GetMethod("CreateLoverHomeTextScope", Private).Invoke(host, null);
            text.SetNativeSlot(5, "observed shop proposal");
            text.SetNativeSlot(24, "observed first menu");
            text.SetNativeSlot(25, "observed longer menu tail");
            text.SetNativeSlot(43, string.Empty);
            text.SetNativeSlotUnavailable(42);
            shopTextBank = Get<LovePlusScriptTextBank>("loverHomeScriptText");
        }

        private static void VerifyShopTextRetained()
        {
            if (!ShopTextEnabled) return;
            Require(shopTextBank != null && !shopTextBank.IsRetired &&
                ReferenceEquals(shopTextBank, Get<LovePlusScriptTextBank>("loverHomeScriptText")),
                "Shop retired/replaced its actual Home text owner.");
            foreach (var pair in new Dictionary<int, string>
            {
                [5] = "observed shop proposal", [24] = "observed first menu",
                [25] = "observed longer menu tail", [43] = string.Empty
            })
                Require(shopTextBank.TryRead(pair.Key, out var value) && value == pair.Value,
                    "Shop erased an observed candidate/menu/empty slot: " + pair.Key);
            Require(!shopTextBank.TryRead(42, out _), "Shop fabricated an unknown historical slot.");
            shopTextChecks++;
        }

        private static void VerifyShopTextBinding()
        {
            if (!ShopTextEnabled) return;
            VerifyShopTextRetained();
            var text = Get<LovePlusLoverDateTextScope>("loverShopScriptText");
            Require(text?.UsesSharedNativeBank == true && !text.IsDisposed,
                "Shop created a private text owner instead of borrowing Home.");
            var catalog = LovePlusFriendMailTextCatalog.LoadFromResources();
            var resolver = Get<LovePlusDialogueTextResolver>("dialogueTextResolver");
            foreach (var slot in new[] { 5, 24, 25, 43 })
            {
                var token = catalog.Resolve(0x200, slot);
                var display = resolver.Resolve(token, false);
                Require(shopTextBank.TryRead(slot, out var value) && display.IsFullyResolved &&
                    display.Text == (value.Length == 0 ? token : value), "Shop did not bind its retained slot: " + slot);
            }
            Require(!resolver.Resolve(catalog.Resolve(0x200, 42), false).IsFullyResolved,
                "Shop used a fallback for an explicitly unknown slot.");
            shopTextChecks++;
        }

        private static bool ShopLifetimeEnabled => testStandaloneShop || Environment.GetEnvironmentVariable("LOVEPLUS_SHOP_LIFETIME_PROBE") == "1";
        private static void RememberShopInputs(GameObject root)
        {
            if (!ShopLifetimeEnabled) return;
            retiredShopInputs.Clear();
            retiredShopInputs.AddRange(root.GetComponentsInChildren<Button>().Select(b => b.onClick));
        }

        private static void VerifyRetiredShopInputs(string rootField, ScenarioGameState state)
        {
            if (!ShopLifetimeEnabled) return;
            var baseline = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            var ticket = runtime?.PendingTicket;
            var wallet = JsonConvert.SerializeObject(Get<LovePlusPersistentSession>("persistentSession").Progression.LoverMode.Wallet);
            foreach (var input in retiredShopInputs) input.Invoke();
            Require(Get<GameObject>(rootField) == null, "An expired shop input reopened its menu.");
            Require(JsonConvert.SerializeObject(state.CaptureSnapshot()) == baseline &&
                ReferenceEquals(runtime?.PendingTicket, ticket) &&
                JsonConvert.SerializeObject(Get<LovePlusPersistentSession>("persistentSession").Progression.LoverMode.Wallet) == wallet,
                "Expired shop input changed state, payment or another VM wait.");
            shopLifetimeChecks++;
        }

        private static void ExerciseShopPagination(GameObject root, string prefix, ScenarioGameState state)
        {
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime;
            Require(runtime.RegisteredAsyncCommands.Contains(908u) &&
                Get<ScenarioAllPresentationBarrier>("allPresentationBarrier").OwnsScopedWait(runtime, runtime.PendingTicket),
                "A visible shop menu is not attached to its registered script wait.");
            if (!ShopLifetimeEnabled) return;
            var next = root.GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == prefix + " Next" ||
                b.transform.parent.name == "下一页");
            if (next == null) return;
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var oldWallet = JsonConvert.SerializeObject(Get<LovePlusPersistentSession>("persistentSession").Progression.LoverMode.Wallet);
            var oldEvents = root.GetComponentsInChildren<Button>().Select(b => b.onClick).ToArray();
            if (!TryClick(next)) return;
            // Next, Cancel and Product events retained from the previous page
            // must all be inert, even within the same Destroy-deferred frame.
            foreach (var input in oldEvents) input.Invoke();
            Require(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before &&
                JsonConvert.SerializeObject(Get<LovePlusPersistentSession>("persistentSession").Progression.LoverMode.Wallet) == oldWallet,
                "An expired page accepted a purchase/cancel.");
            var menu = Get<LovePlusShopMenuPanel>(prefix == "Lover Gift Shop" ? "loverShopMenu" :
                prefix == "Skip Shop" ? "skipShopMenu" : "loverOutingShopMenu");
            Require(menu?.Page == 1, "An expired page changed pagination or retired the current menu.");
            // Wrap to the first page through current pointer input only.
            var guard = 0;
            while (menu.Page != 0 && guard++ < 128)
            {
                if (!TryClick(menu.Root.GetComponentsInChildren<Button>().Single(b => b.name == prefix + " Next")))
                    throw new InvalidOperationException("Current shop pagination is not clickable.");
            }
            Require(menu.Page == 0 && JsonConvert.SerializeObject(state.CaptureSnapshot()) == before,
                "Pagination consumed game state or failed to wrap.");
            shopPaginationChecks++;
        }
    }
}
