using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testRtmOuting;
        private static bool testRtmElectronics;
        private static bool testRtmOutingMissingHistory;
        private static int rtmElectronicsSelections;
        private static int rtmOutingPrimaryMask, rtmOutingShopSpot;
        private static ulong rtmOutingShoppingToken;
        private static JObject rtmOutingPrimaryBaseline;
        private static readonly DateTime rtmOutingClock = new DateTime(2026, 10, 25, 9, 0, 0);
        private static int rtmOutingActive, rtmOutingCost, rtmOutingExpectedActive, rtmOutingPurchases;
        private static int rtmOutingSlot, rtmOutingSpot, rtmOutingOldCost, rtmOutingCompletedDestinations;
        private static int rtmOutingGirl, rtmOutingArchivedRoots;
        private static DateTime rtmOutingNow;
        private static string rtmOutingPlanBaseline;
        private static byte[] rtmOutingSavedBytes;
        private static long rtmOutingSavedRevision;
        private static string rtmOutingPreview;
        private static bool rtmOutingPreviewEntered, rtmOutingMapDenied;
        private static bool rtmOutingEstimateCovered, rtmOutingEstimateVisible;
        public static void RunRtmOutingFromCommandLine()
        {
            LovePlus.Scenario.Editor.LoverSchedulePlanningSmokeTest.RunFromCommandLine();
            RunRtmOuting(false);
        }
        public static void RunRtmElectronicsFromCommandLine()
        {
            RunRtmOuting(false);
            testRtmElectronics = true;
            rtmOutingSpot = 105;
        }

        private static void RunRtmOuting(bool activities)
        {
            Run(activities);
            testRtmOuting = true;
            testRtmElectronics = false;
            testRtmOutingMissingHistory = Environment.GetEnvironmentVariable("LOVEPLUS_RTM_OUTING_MISSING_HISTORY") == "1";
            rtmElectronicsSelections = 0;
            rtmOutingGirl = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_RTM_OUTING_GIRL"), out var girl) ? girl : 0;
            Require(rtmOutingGirl >= 0 && rtmOutingGirl < 3, "Invalid RTM archive fixture heroine.");
            rtmOutingArchivedRoots = 0;
            ResetRtmDiaryCapacityProof();
            testSkip = false;
            rtmOutingPrimaryMask = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_RTM_OUTING_PRIMARY_MASK"), out var mask) ? mask : 0;
            Require(rtmOutingPrimaryMask >= 0 && rtmOutingPrimaryMask <= 7, "Invalid outing primary inventory mask.");
            rtmOutingPrimaryBaseline = null;
            rtmOutingShopSpot = rtmOutingPrimaryMask == 0 ? 9 : 10; //Actual bookstore vs CD shop map identities.
            rtmOutingShoppingToken = 0;
            rtmOutingPurchases = 0; rtmOutingSlot = 0; rtmOutingSpot = 7; rtmOutingCompletedDestinations = 0; rtmOutingNow = rtmOutingClock;
            rtmOutingEstimateCovered = rtmOutingEstimateVisible = false;
            if (testRtmOutingMissingHistory)
            {
                rtmOutingSlot = 1;
                rtmOutingSpot = rtmOutingShopSpot;
            }
            ReadExtraTicketPurchaseInput();
        }
        private static void InitializeRtmOutingFixture(LovePlusPersistentSession persistent, LovePlusStoryModeSession scheduler)
        {
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(host, (Func<DateTime>)(() => rtmOutingNow));
            scheduler.InitializeLoverHome(enterHome: !testActivities, observedTime: rtmOutingClock);
            var inventory = persistent.Progression.LoverMode.Inventory;
            if ((rtmOutingPrimaryMask & 1) != 0) inventory.owned = null;
            if ((rtmOutingPrimaryMask & 2) != 0) inventory.status = null;
            if ((rtmOutingPrimaryMask & 4) != 0) inventory.purchaseRecord = null;
            rtmOutingPrimaryBaseline = JObject.Parse(JsonConvert.SerializeObject(inventory));
            if (testRtmOutingMissingHistory)
            {
                var snapshot = persistent.ScenarioState.CaptureSnapshot();
                snapshot.native_values = snapshot.native_values.Where(row =>
                    (row.id < 0xa5f60100 || row.id >= 0xa5f60170) &&
                    (row.id < 0xa5f61000 || row.id >= 0xa5f61000 + LovePlusFriendSpotCountTable.Initial.Length) &&
                    row.id != 0xa5f61fff).ToArray();
                persistent.ScenarioState.RestoreSnapshot(snapshot);
            }
            else if (rtmOutingExtraTicket) InitializeExtraTicketPurchaseFixture(persistent);
            else
            {
                for (uint i = 0; i < 112; i++) persistent.ScenarioState.WriteNativeValue(0xa5f60100 + i, 1u | (10u << 8));
                var shrine = LovePlusFriendSpotHistoryTable.SpotIndices[7];
                persistent.ScenarioState.WriteNativeValue(0xa5f60100u + (uint)shrine, 1u | (9u << 8));
            }
        }
        private static void TickRtmOuting(LovePlusPersistentSession persistent)
        {
            if (stage == 155 && ObserveRtmOutingEstimate()) return;
            if (EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = EditorApplication.timeSinceStartup + .12;
            var panel = Get<GameObject>("loverScheduleRoot");
            if (stage == 150)
            {
                rtmOutingActive = persistent.Progression.PlayerActive.Current;
                rtmOutingSavedBytes = File.ReadAllBytes(Path.Combine(output, "saves", persistent.SlotName + ".json"));
                rtmOutingSavedRevision = persistent.Revision;
                rtmOutingPreview = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
                rtmOutingPreviewEntered = false;
                rtmOutingMapDenied = false;
                rtmOutingPlanBaseline = JsonConvert.SerializeObject(persistent.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot());
                rtmOutingOldCost = Enumerable.Range(0, 4).Sum(slot =>
                {
                    var action = persistent.StoryMode.LoverCurrentDay.Plan.Record(slot).Action;
                    return action.Category == 2 ? LovePlusLoverOutingMap.Cost(action).Value : LovePlusLoverSchedulePlanState.OrdinaryCost(action.Category);
                });
                if (!ClickHomeButton("日程")) return;
                stage = 151; return;
            }
            if (stage == 151 || stage == 153)
            {
                var map = Get<GameObject>("loverTownMapRoot");
                if (map != null && map.activeInHierarchy)
                {
                    TickRtmOutingMap(map, persistent);
                    return;
                }
                if (panel == null || !panel.activeInHierarchy || panel.name == "Lover Schedule Loading") return;
                if (stage == 151 && rtmOutingMapDenied)
                {
                    stage = 152;
                    return;
                }
                if (!rtmOutingPreviewEntered)
                {
                    // The planning cancellation boundary starts after the authored Home exit.
                    File.WriteAllText(Path.Combine(output, "outing-before-home-exit.json"), rtmOutingPreview);
                    rtmOutingPreview = JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
                    File.WriteAllText(Path.Combine(output, "outing-after-home-exit.json"), rtmOutingPreview);
                    rtmOutingPreviewEntered = true;
                }
                var row = panel.transform.Find("Lover Plan Action " + rtmOutingSlot);
                Require(row != null, "Original schedule row is missing.");
                var planner = Get<LovePlusLoverSchedulePlanningSession>("loverPlanningSession");
                if (planner.Selection(rtmOutingSlot).Category == 2)
                {
                    Require(planner.NeedsOutingDestination && !Get<Button>("loverPlanConfirm").interactable &&
                        panel.transform.Find("Active preview/Plan Status").GetComponent<Text>().text == "请点击外出图标选择外出地点。" &&
                        int.TryParse(panel.transform.Find("Active preview/AP Projected").GetComponent<Text>().text, out _),
                        "An unresolved outing should quote a numeric preview and block confirmation.");
                    TryClick(row.GetComponentsInChildren<Button>().Single(button => button.name == "Select destination"));
                }
                else
                    TryClickOutingArrow(row.GetComponentsInChildren<LovePlusScheduleArrowButton>().Single(arrow => arrow.name == "Next"));
                return;
            }
            if (stage == 152)
            {
                File.WriteAllText(Path.Combine(output, "outing-before-preview.json"), rtmOutingPreview);
                File.WriteAllText(Path.Combine(output, "outing-after-cancel.json"), JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()));
                Require(persistent.Progression.PlayerActive.Current == rtmOutingActive, "RTM map cancel spent Active.");
                Require(rtmOutingPlanBaseline == JsonConvert.SerializeObject(persistent.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot()), "RTM map cancel changed its saved plan.");
                Require(rtmOutingPreview == JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()), "RTM map cancel changed live state.");
                if (!TryClick(panel.transform.Find("Cancel").GetComponentInChildren<Button>())) return;
                stage = 1521; return;
            }
            if (stage == 1521)
            {
                if (!ClickHomeButton("日程")) return;
                stage = 153; return;
            }
            if (stage == 154)
            {
                var planner = Get<LovePlusLoverSchedulePlanningSession>("loverPlanningSession");
                var selectedRow = panel.transform.Find("Lover Plan Action " + rtmOutingSlot);
                var confirmed = selectedRow.Find("Candidate 2").GetComponent<Image>().sprite;
                Require(confirmed != null && confirmed.texture.name == "Scd_Acticon_L_15_01" &&
                    persistent.Progression.PlayerActive.Current == rtmOutingActive,
                    "Map confirmation did not display 決定 or changed committed Active before schedule confirmation.");
                if (testRtmOutingMissingHistory)
                    Require(!LovePlusFriendSpotHistory.TryReadRecord(persistent.ScenarioState, 0, out _) &&
                        !persistent.ScenarioState.TryReadNativeValue(0xa5f61000, out _),
                        "Confirming just the destination published the legacy map before the plan.");
                var forecast = panel.transform.Find("Active preview/AP Projected").GetComponent<Text>().text;
                Capture("rtm-outing-destination-confirmed");
                Require(!selectedRow.Find("Cost Badge").gameObject.activeSelf, "Returning from the map showed a numeric badge.");
                var next = selectedRow.Find("Next").GetComponent<LovePlusScheduleArrowButton>();
                var previous = selectedRow.Find("Previous").GetComponent<LovePlusScheduleArrowButton>();
                Require(TryClickOutingArrow(next) && planner.Selection(rtmOutingSlot).Category != 2 &&
                    TryClickOutingArrow(previous) &&
                    LovePlusLoverOutingMap.Find(planner.Selection(rtmOutingSlot))?.Spot == rtmOutingSpot,
                    "Cycling away and back lost the selected RTM outing destination.");
                rtmOutingCost = Enumerable.Range(0, 4).Sum(slot => planner.Selection(slot).Category == 2
                    ? LovePlusLoverOutingMap.Cost(planner.Selection(slot)).Value
                    : LovePlusLoverSchedulePlanState.OrdinaryCost(planner.Selection(slot).Category)) - rtmOutingOldCost;
                Require(forecast == Math.Min(persistent.Progression.PlayerActive.Maximum,
                    persistent.Progression.PlayerActive.Effective - rtmOutingCost).ToString(),
                    "Returning from the map did not quote the selected destination's cost.");
                Capture("rtm-outing-confirm");
                if (rtmOutingSlot == 1) rtmOutingNow = rtmOutingClock.Date.AddHours(12);
                // Confirm charges the plan before Home observes the new clock.
                // The second outing crosses six real-time Active recovery ticks.
                var afterConfirm = persistent.Progression.PlayerActive.Copy();
                afterConfirm.Add(-rtmOutingCost);
                var lover = persistent.Progression.LoverMode;
                afterConfirm.RecoverRealtime(persistent.StoryMode.LoverCurrentDay.ObservedAt.Value, rtmOutingNow,
                    (uint)lover.Friendship.Value, LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value));
                rtmOutingExpectedActive = afterConfirm.Current;
                PrepareRtmDiaryCapacityBeforeConfirm(persistent);
                if (!TryClick(Get<Button>("loverPlanConfirm"))) return;
                stage = 155; return;
            }
            Require(persistent.Progression.PlayerActive.Current == rtmOutingExpectedActive,
                "RTM Active differed from one plan charge plus clock recovery.");
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (testRtmElectronics && LovePlusElectronicsOutingMenu.IsChoice(runtime?.PendingTicket))
            {
                var ticket = runtime.PendingTicket;
                var menu = Get<GameObject>("loverDateMenu");
                Require(menu?.activeInHierarchy == true && menu.name == "Electronics Outing",
                    "RTM electronics has no actual menu.");
                var buttons = menu.GetComponentsInChildren<Button>();
                var choice = buttons.SingleOrDefault(button => button.name == "Electronics Choice 7");
                if (choice == null)
                {
                    ClickPanelButton(menu, "下一页");
                    return;
                }
                Capture("rtm-electronics-page-2");
                if (!TryClick(choice)) return;
                Require(!ReferenceEquals(ticket, runtime.PendingTicket),
                    "RTM electronics pointer did not resume the actual ticket.");
                rtmElectronicsSelections++;
                return;
            }
            var shopPanel = Get<GameObject>("loverOutingShopRoot");
            if (shopPanel != null && shopPanel.activeInHierarchy)
            {
                var shop = Get<LovePlusLoverOutingScript>("loverOutingScript").Shop;
                ExerciseShopPagination(shopPanel, "Lover Outing Shop", persistent.ScenarioState);
                shopPanel = Get<GameObject>("loverOutingShopRoot");
                RememberShopInputs(shopPanel);
                rtmOutingShoppingToken = Get<LovePlusStoryModeSession>("storyModeSession").CurrentExecutingEvent.Token;
                if (rtmOutingPrimaryMask != 0)
                    Require(rtmOutingShoppingToken == 0x1003a800440003e8UL && shop.Offers.All(row => row.Category == 1),
                        "Selected CD destination did not enter its original media shop parent.");
                var product = shopPanel.GetComponentsInChildren<Button>().FirstOrDefault(button =>
                    button.name.StartsWith("Lover Outing Shop Product ") &&
                    shop.Price(int.Parse(button.name.Substring("Lover Outing Shop Product ".Length))) <= persistent.Progression.LoverMode.Wallet.balance &&
                    (!rtmOutingExtraTicket || IsExtraTicketProduct(shop, button)));
                if (product == null && rtmOutingExtraTicket && shop.Offers.Any(row => row.Category == 2 && row.ItemId == 2))
                {
                    TryClick(shopPanel.GetComponentsInChildren<Button>().Single(b => b.name == "Lover Outing Shop Next")); return;
                }
                Require(product != null, "RTM test shop has no affordable actual product.");
                var before = persistent.Progression.LoverMode.Wallet.balance;
                var price = shop.Price(int.Parse(product.name.Substring("Lover Outing Shop Product ".Length)));
                var purchaseState = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime.GameState;
                Capture("rtm-outing-shop");
                if (!TryPurchaseShopProduct(product, "Lover Outing Shop")) return;
                VerifyRetiredShopInputs("loverOutingShopRoot", persistent.ScenarioState);
                Require(persistent.Progression.LoverMode.Wallet.balance == before - price, "RTM purchase did not deduct its actual price.");
                if (rtmOutingExtraTicket)
                    rtmOutingTicketRecord = new LovePlusLoverSharedStock(purchaseState, shop.Inventory).ReadRecord(2, 2);
                rtmOutingPurchases++; return;
            }
            var home = Get<GameObject>("loverHomeRoot");
            if (stage == 155 && home != null && home.activeInHierarchy && persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome)
            {
                Require(rtmOutingSpot != rtmOutingShopSpot || rtmOutingPurchases > 0, "RTM home returned without actual shop purchase.");
                var disk = Path.Combine(output, "saves", persistent.SlotName + ".json");
                Require(persistent.Revision == rtmOutingSavedRevision &&
                    File.ReadAllBytes(disk).SequenceEqual(rtmOutingSavedBytes),
                    "RTM planning, action or Home return wrote before manual save.");
                Call("SaveFromUi");
                Require(persistent.Revision == rtmOutingSavedRevision + 1, "RTM manual save did not commit.");
                Debug.Log("LOVEPLUS_RTM_PLAN_MANUAL_SAVE_OK slot=" + rtmOutingSlot);
                var stored = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output, "saves")), persistent.SlotName);
                Require(stored.TryLoad() && stored.Progression.PlayerActive.Current == rtmOutingExpectedActive &&
                    stored.Progression.LoverMode.Wallet.balance == persistent.Progression.LoverMode.Wallet.balance &&
                    JsonConvert.SerializeObject(stored.Progression.LoverMode.Inventory) == JsonConvert.SerializeObject(persistent.Progression.LoverMode.Inventory) &&
                    LovePlusLoverOutingMap.Find(stored.StoryMode.LoverCurrentDay.Plan.Record(rtmOutingSlot).Action)?.Spot == rtmOutingSpot &&
                    stored.StoryMode.LoverCurrentDay.Plan.Record(rtmOutingSlot).EventProcessed != 0,
                    "RTM outing result failed actual disk reload.");
                if (rtmOutingSpot == 7)
                    Require(LovePlusFriendSpotHistory.ReadLevel(stored.ScenarioState, 7) >= 1,
                        "An actual visit did not persist the original Lv.0 to Lv.1 threshold crossing.");
                var currentInventory = JObject.Parse(JsonConvert.SerializeObject(stored.Progression.LoverMode.Inventory));
                foreach (var field in rtmOutingPrimaryMask != 0 ? new[] { "owned", "status", "purchaseRecord" } : Array.Empty<string>())
                    Require(JToken.DeepEquals(rtmOutingPrimaryBaseline[field], currentInventory[field]),
                        "Unrelated primary inventory changed during actual outing: " + field);
                Require(stored.ScenarioState.ReadNativeValue(0x534b4950) == 0, "RTM entry used Skip state.");
                if (stored.StoryMode.LoverCurrentDay.Plan.Record(rtmOutingSlot).Event?.Token > 0)
                    Require(rtmOutingEstimateCovered && rtmOutingEstimateVisible,
                        "A visible RTM outing did not reveal its Estimate from black before returning Home.");
                VerifyOrdinaryActionArchive(stored, rtmOutingSlot);
                Capture("rtm-outing-return-" + rtmOutingSpot);
                rtmOutingCompletedDestinations++;
                if (testRtmOutingMissingHistory)
                {
                    Require(LovePlusFriendSpotHistory.ReadLevel(stored.ScenarioState, 1) == 1 &&
                        LovePlusFriendSpotHistory.ReadLevel(stored.ScenarioState, 7) == -1 &&
                        LovePlusTownMapPresentationRules.ProgressPercent(stored.ScenarioState, rtmOutingSpot) > 0 &&
                        LovePlusFriendSpotCounts.Read(stored.ScenarioState, 0, rtmOutingSpot) > 0 &&
                        LovePlusFriendSpotCounts.ReadDateCooldown(stored.ScenarioState) == byte.MaxValue,
                        "Legacy map baseline or actual outing growth did not persist across reload.");
                    Debug.Log("LOVEPLUS_RTM_OUTING_MISSING_HISTORY_OK: native Lv.0/1, second tap, cancel, commit, visit growth and disk reload.");
                    Finish(); return;
                }
                if (testRtmElectronics)
                {
                    Require(rtmElectronicsSelections == 1 && rtmOutingArchivedRoots == 1,
                        "RTM electronics did not publish one actual selection and its ordinary diary.");
                    Debug.Log("LOVEPLUS_RTM_ELECTRONICS_CAPTURE_OK option=7");
                    Finish(); return;
                }
                if (rtmOutingExtraTicket)
                {
                    VerifyExtraTicketPurchase(stored);
                    Finish(); return;
                }
                if (rtmOutingSlot == 0)
                {
                    rtmOutingEstimateCovered = rtmOutingEstimateVisible = false;
                    rtmOutingSlot = 1; rtmOutingSpot = rtmOutingShopSpot; stage = 150; return;
                }
                Require(rtmOutingCompletedDestinations == 2, "RTM did not complete ordinary location and shop.");
                if (rtmDiaryCapacityKind == null)
                    Require(rtmOutingArchivedRoots > 0, "The actual ordinary actions produced no completed archive root.");
                else Require(rtmDiaryCapacityCompleted == 2 && rtmDiaryCapacitySourceIndependent,
                    "Capacity proof did not complete and reload both actual ordinary actions independently of replay publication.");
                Finish(); return;
            }
            if (DriveExtraTicketPurchaseChoice()) return;
            nextInput = 0;
            TickActivities(persistent, home);
        }

        private static bool ObserveRtmOutingEstimate()
        {
            var transition = Get<Canvas>("canvas").GetComponent<LovePlusScreenTransition>();
            if (rtmOutingEstimateVisible)
                Require(transition?.IsRunning != true, "RTM Estimate must return Home without a second cover.");
            if (!Get<GameObject>("normalResultRoot").activeInHierarchy) return false;
            var result = Get<LovePlusNormalActionResultPresenter>("normalResultPresenter");
            if (transition?.Opacity == 1f && !rtmOutingEstimateCovered)
            {
                Require(transition.CurrentColor == LovePlusScreenTransition.TransitionColor.Black &&
                    result.CurrentNativeFrame == 0, "RTM Estimate must prepare under a black cover without ticking the model.");
                rtmOutingEstimateCovered = true;
                Capture("rtm-estimate-black-" + rtmOutingSlot);
            }
            if (transition?.IsRunning != true && result.IsReadyToReveal && !rtmOutingEstimateVisible)
            {
                rtmOutingEstimateVisible = true;
                Capture("rtm-estimate-visible-" + rtmOutingSlot);
                Debug.Log("LOVEPLUS_RTM_ESTIMATE_TRANSITION_OK slot=" + rtmOutingSlot);
            }
            return true;
        }

        private static void TickRtmOutingMap(GameObject map, LovePlusPersistentSession persistent)
        {
            var region = Get<int>("townMapSelectedArea");
            var buttons = map.GetComponentsInChildren<Button>();
            if (rtmOutingMapDenied && stage == 151)
            {
                var back = map.transform.Find("Map Safe Controls/Town Map Back");
                TryClick(back.GetComponentInChildren<Button>());
                return;
            }
            if (region < 0)
            {
                TryClick(buttons.Single(button => button.name == "Town Map Area " + rtmOutingSpot / 100));
                return;
            }
            var dialog = map.GetComponentInChildren<LovePlusInformationDialog>();
            if (dialog != null)
            {
                var planner = Get<LovePlusLoverSchedulePlanningSession>("loverPlanningSession");
                Require(planner.NeedsOutingDestination && persistent.Progression.PlayerActive.Current == rtmOutingActive,
                    "Opening the map dialog changed the draft or spent Active.");
                Require(dialog.GetComponentsInChildren<Text>().Any(text => text.text == "选择此地点，\n确定吗？"),
                    "The outing confirmation did not use the original map text.");
                var reply = dialog.GetComponentsInChildren<LovePlusStandardButton>().Single(button =>
                    button.name == (stage == 151 ? "Information Cancel" : "Information Confirm"));
                CaptureRtmOutingMap(map, "rtm-outing-map-dialog");
                if (!TryClick(reply)) return;
                if (stage == 151) rtmOutingMapDenied = true; else stage = 154;
                return;
            }
            var marker = buttons.FirstOrDefault(button => button.name == "Lover Outing Choice " + rtmOutingSpot);
            var view = map.GetComponent<LovePlusTownMapView>();
            if (view.HasInformation && view.SelectedLabel != null && view.SelectedLabel.name == "Lover Outing Choice " + rtmOutingSpot)
            {
                if (view.Presentation.IsFocusing) return;
                var cost = map.GetComponentsInChildren<Text>().Single(text => text.name == "Outing Active Cost");
                var choice = LovePlusLoverOutingMap.Catalogue.Single(row => row.Spot == rtmOutingSpot);
                Require(cost.text == $"{-choice.Cost:+0;-0;0}", "Selected map label showed the wrong signed cost.");
                if (rtmOutingSpot == 7 || testRtmOutingMissingHistory)
                {
                    var expectedProgress = testRtmOutingMissingHistory ? 0f : .9f;
                    Require(map.GetComponentsInChildren<LovePlusTownMapStatusGraphic>().Any(graphic => graphic.name == "Original Level Zero") &&
                        map.GetComponentsInChildren<RectTransform>().Any(rect => rect.name == "Level Progress" && Mathf.Approximately(rect.anchorMax.x, expectedProgress)),
                        "The original Lv.0 gauge did not show the correct experience progress.");
                }
                CaptureRtmOutingMap(map, stage == 151 ? "rtm-outing-map-cancel" : "rtm-outing-map-select");
                Require(marker != null, "The selected map label must remain available for the second tap.");
                TryClick(marker);
                return;
            }
            if (marker != null && TryClick(marker)) return;
            var list = map.GetComponentInChildren<ScrollRect>();
            if (list == null)
            {
                TryClick(buttons.Single(button => button.name == "Town Map List"));
                return;
            }
            Require(LovePlusLoverDateTextScope.TryMapResource(rtmOutingSpot, out var category, out var indexInBank),
                "Outing choice has no original map name.");
            var name = LovePlusFriendMailTextCatalog.LoadFromResources().Resolve(category, indexInBank);
            var rowButton = list.GetComponentsInChildren<Button>().Single(button =>
                button.GetComponentInChildren<Text>().text == name);
            var index = rowButton.transform.GetSiblingIndex();
            list.verticalNormalizedPosition = 1f - index / (float)Math.Max(1, list.content.childCount - 1);
            TryClick(rowButton);
        }

        private static void CaptureRtmOutingMap(GameObject map, string name)
        {
            foreach (var height in new[] { 1280, 1592 })
                LovePlusScenarioCapture.Capture(host, output, name + "-" + height, 720, height,
                    verify: () => VerifyTownMapRender(map));
        }

        private static bool TryClickOutingArrow(LovePlusScheduleArrowButton arrow)
        {
            if (!arrow.Interactable) return false;
            Canvas.ForceUpdateCanvases();
            var canvas = Get<Canvas>("canvas");
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (camera != null) camera.Render();
            var rect = (RectTransform)arrow.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center))
            };
            var hits = new System.Collections.Generic.List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            if (hits.Count == 0 || hits[0].gameObject.GetComponentInParent<LovePlusScheduleArrowButton>() != arrow) return false;
            pointer.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(arrow.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(arrow.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(arrow.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            return true;
        }
    }
}
