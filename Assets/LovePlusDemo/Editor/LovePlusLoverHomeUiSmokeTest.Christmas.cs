using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEditor;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool rtcChristmas, rtcChristmasHasGift;
        private static string rtcChristmasSource, rtcChristmasSourceSha;
        private static int rtcChristmasPresent;
        private static int rtcChristmasPurchasePrice, rtcChristmasShopId;
        private static bool rtcChristmasPurchaseCompleted;
        private static object ChristmasReport => new { enabled = rtcChristmas, rtcChristmasHasGift,
            rtcChristmasSourceSha, rtcChristmasPresent, rtcChristmasPurchaseCompleted, rtcChristmasPurchasePrice, rtcChristmasShopId };

        public static void RunChristmasFromCommandLine()
        {
            RunHomeRtc(false);
            rtcChristmas = true;
            rtcClock = new DateTime(2026, 12, 24, 21, 30, 0);
            rtcCharacterType = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_SEASONAL_UI_CHARACTER_TYPE"), out var type) ? type : 0;
            Require(rtcCharacterType >= 0 && rtcCharacterType <= 3, "Invalid Christmas personality fixture.");
            rtcChristmasHasGift = Environment.GetEnvironmentVariable("LOVEPLUS_CHRISTMAS_UI_HAS_GIFT") == "1";
            rtcChristmasSource = Environment.GetEnvironmentVariable("LOVEPLUS_CHRISTMAS_UI_SOURCE_SAVE");
            rtcChristmasSourceSha = null; rtcChristmasPresent = -1;
            rtcChristmasPurchaseCompleted = false; rtcChristmasPurchasePrice = 0; rtcChristmasShopId = -1;
        }

        private static void InitializeChristmasSource(LovePlusPersistentSession live)
        {
            var bytes = File.ReadAllBytes(rtcChristmasSource);
            using (var sha = SHA256.Create())
                rtcChristmasSourceSha = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            var document = LovePlusSaveCodec.Deserialize(System.Text.Encoding.UTF8.GetString(bytes));
            var source = LovePlusSaveCodec.Restore(document);
            Require(source.Progression.LoverMode.IsActive && source.Progression.LoverMode.GirlId == rtcGirl &&
                source.Progression.LoverMode.CharacterType == rtcCharacterType &&
                source.StoryMode.LoverCurrentDay.Date < rtcClock.Date &&
                source.ScenarioState.ReadBitFlag(0x01000014u + (uint)rtcGirl * 0x01000000u) == 0,
                "Christmas source does not have the actual earlier relationship/calendar boundary.");
            var candidates = LovePlusLoverGiftSession.GiftCandidates(source.Progression.LoverMode.Inventory);
            Require(rtcChristmasHasGift && candidates.Count > 0 && source.Progression.LoverMode.Inventory.CountStatus(1) > 0,
                "Actual shopping source did not retain an eligible purchased present.");
            rtcChristmasPresent = candidates[0];
            new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(live.SlotName, document);
            Require(live.TryLoad(), "Actual shopping source failed independent disk load.");
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(host, (Func<DateTime>)(() => rtcClock));
            Call("RecreateStoryModeSession"); Call("StartOrContinueStory", true, true);
        }

        private static void InitializeChristmasPurchase(LovePlusPersistentSession live)
        {
            if (!rtcChristmasHasGift) return;
            InitializeRtcPresentPurchase(live);
        }

        private static void InitializeRtcPresentPurchase(LovePlusPersistentSession live)
        {
            //Explicit component fixture through the complete original p939
            //script. No inventory/status/eligibility/result field is injected.
            Require((bool)Call("EnsureScriptBankCatalogLoaded"), "Original shopping scripts are not ready.");
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(Get<LovePlusContentScanResult>("scriptBankScan"),
                Get<LovePlusScenarioPlayerCatalogDocument>("scriptBankCatalog"), 0x1003ab0000000000UL);
            var lover = live.Progression.LoverMode;
            var transaction = new LovePlusLoverShopTransaction(live.ScenarioState, lover.Inventory, lover.Wallet);
            transaction.State.WriteGlobal(10, 102); //Original p936 shop9 caller argument.
            var originalBalance = lover.Wallet.balance;
            using (var player = new LovePlusScenarioPlayerSession(loaded))
            {
                var commands = player.CreateCommandRegistry(); LovePlusLoverShopSession.Register(commands);
                var runtime = new ScenarioRuntime(transaction.State, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, player.Presentation), loaded.Scripts)
                    { RejectGenericPortableCommands = true };
                var shop = new LovePlusLoverShopSession(transaction.Inventory, rtcClock.Date.AddHours(12), rtcGirl,
                    _ => LovePlusFriendSpotHistory.ReadLevel(transaction.State, 302),
                    transaction.State.ReadU8Flag(0x0400081e), 1, transaction.Wallet.TrySpend, _ => { });
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == 908 && context.Arguments.Count > 0)
                        rtcChristmasShopId = (int)(context.RequireLastArgument() & 255);
                };
                LovePlusLoverShopSession.Attach(runtime, shop);
                var status = runtime.Start(loaded.ScenarioObject);
                var purchases = 0;
                for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 2048; step++)
                {
                    var ticket = runtime.PendingTicket;
                    if (ticket.Label == "lover-item-shop")
                    {
                        Require(purchases++ == 0, "Christmas purchase repeated its shop request.");
                        //These are the three original girl-specific products in
                        //p939 selector11's counted family, not arbitrary goods.
                        var desiredItem = new[] { 10, 22, 34 }[rtcGirl];
                        var index = Enumerable.Range(0, shop.Offers.Count).First(i => shop.Offers[i].Category == 6 && shop.Offers[i].ItemId == desiredItem);
                        rtcChristmasPresent = shop.Offers[index].ItemId; rtcChristmasPurchasePrice = shop.Price(index);
                        Require(shop.Purchase(index), "Original Christmas fixture purchase was not affordable.");
                    }
                    status = runtime.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice ? ticket.EncodeChoiceIndex(0) : 0);
                }
                Require(purchases == 1 && status == ScenarioRuntimeStatus.Completed,
                    "Original Christmas purchase failed: " + runtime.Error);
                transaction.Commit(runtime);
            }
            Require(lover.Inventory.owned[rtcChristmasPresent] && lover.Inventory.GetStatus((uint)rtcChristmasPresent) == 1 &&
                lover.Wallet.balance == originalBalance - rtcChristmasPurchasePrice &&
                live.ScenarioState.ReadU8Flag(0x0400081a) == 1,
                "Original p939 did not publish its actual item, status, counter and cost: item=" + rtcChristmasPresent +
                    " owned=" + lover.Inventory.owned[rtcChristmasPresent] + " status=" + lover.Inventory.GetStatus((uint)rtcChristmasPresent) +
                    " balance=" + lover.Wallet.balance + " expected=" + (originalBalance - rtcChristmasPurchasePrice) +
                    " counter=" + live.ScenarioState.ReadU8Flag(0x0400081a));
            rtcChristmasPurchaseCompleted = true;
        }

        private static void VerifyChristmasEntry(LovePlusPersistentSession live)
        {
            var bank = rtcGirl == 0 ? 0x14UL : rtcGirl == 1 ? 0x0bUL : 0x01UL;
            var personality = LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)rtcGirl,
                live.Progression.LoverMode.CharacterType.Value);
            var expected = rtcChristmasHasGift ? bank << 56 | 971UL << 40 | 0x14aUL << 24 | (ulong)(personality + 1) << 16 | 1UL :
                bank << 56 | 118UL << 40 | 0x51eUL << 24 | (ulong)(32 + personality);
            Require(rtcToken == expected, "Christmas did not use its actual inventory/personality RTC branch.");
        }

        private static void VerifyChristmasNotRepeated(LovePlusPersistentSession live)
        {
            var state = ScenarioGameState.FromSnapshot(live.ScenarioState.CaptureSnapshot());
            var calendar = new LovePlusLoverCalendar(live.StoryMode.Profile, live.Progression.ProfileConfessionDate, rtcGirl);
            var weather = LovePlusLoverWeatherResolver.TryApply(state, rtcClock, calendar.ForcedSunny(rtcClock));
            var input = new LovePlusLoverDreamProgressionInput(live.Progression, rtcClock,
                bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                scenarioState: state, playerProfile: live.StoryMode.Profile,
                weatherAvailable: weather, currentDay: live.StoryMode.LoverCurrentDay, calendarEnabled: true)
            { NativeClockTime = rtcClock, IsFriendContext = false, IgnoreFixedStudySessionCapacity = true,
                StorageTaskPresent = true, StorageTaskError = 0 };
            var selected = LovePlusLoverHomeInterruptResolver.Resolve(state, rtcClock, 0x38, 0,
                LovePlusLoverSleepEventResolver.LoadFromResources(), new LovePlusLoverDreamConditionContext(state, input).Evaluate,
                count => (int)state.NextRandom((uint)count));
            Require(selected?.Token != rtcToken, "Christmas re-entered after its actual completion flag.");
        }

        private static bool TryFinishChristmas(LovePlusPersistentSession live, UnityEngine.GameObject home)
        {
            if (home == null || !home.activeInHierarchy || live.HasScheduledEventCheckpoint) return false;
            Require(rtcCancelled, "Christmas omitted checkpoint cancellation/retry.");
            VerifySeasonalDiaryCompleted(live);
            Call("SaveFromUi");
            Require(live.TryLoad(), "Christmas omitted formal disk reload.");
            VerifySeasonalDiaryReloaded(live);
            var inventory = live.Progression.LoverMode.Inventory;
            Require(live.ScenarioState.ReadBitFlag(0x01000014u + (uint)rtcGirl * 0x01000000u) == 1 &&
                live.StoryMode.LoverCurrentDay.Date == rtcClock.Date,
                "Christmas completion or calendar was not saved.");
            if (rtcChristmasHasGift)
            {
                Require(rtcSelectorCaptured && rtcSelectionRead && (rtcCancelGift ? rtcSelectorCancelled : rtcGiftConfirmed),
                    "Christmas bypassed its actual gift selector.");
                if (rtcCancelGift)
                    Require(!rtcSent && !rtcReceived && inventory.owned[rtcChristmasPresent] &&
                        inventory.GetStatus((uint)rtcChristmasPresent) == 1,
                        "Original Christmas selector cancellation consumed or fabricated a gift.");
                else
                {
                    var receipt = new LovePlusLoverReceivedGiftState(live.ScenarioState);
                    Require(rtcSent && rtcReceived && rtcGiftShown && rtcItem == 36u + (uint)rtcGirl &&
                        !inventory.owned[rtcChristmasPresent] && inventory.GetStatus((uint)rtcChristmasPresent) == 7 &&
                        inventory.TryReadSecondaryOwned(rtcChristmasPresent, out var given) && given &&
                        inventory.TryReadGivenDate(rtcChristmasPresent, out var date) && date?.Date == rtcClock.Date &&
                        inventory.ReadDateAccessoryOwnership((int)rtcItem) && receipt.ReadStatus((int)rtcItem) == 18 &&
                        receipt.ReadReceipt((int)rtcItem) == rtcReceipt && rtcReceipt != 0 &&
                        new LovePlusLoverGiftHistory(live.ScenarioState).TryReadFirstGift(out var first) && first == rtcChristmasPresent,
                        "Christmas lost original sending, receipt, dates or status after disk reload.");
                }
            }
            else Require(!rtcReceived && !rtcSent && inventory.CountStatus(1) == 0,
                "No-present Christmas branch invented a gift.");
            Call("RecreateStoryModeSession");
            VerifyChristmasNotRepeated(live);
            if (!string.IsNullOrEmpty(rtcChristmasSource))
                using (var sha = SHA256.Create())
                    Require(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(rtcChristmasSource))).Replace("-", "").ToLowerInvariant() ==
                        rtcChristmasSourceSha, "Source shopping QA save was modified.");
            rtcReturned = true; Capture("christmas-returned-and-reloaded"); Finish(); return true;
        }
    }
}
