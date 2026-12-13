using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;
using UnityEditor;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testHomeRtc, rtcCancelled, rtcSelected, rtcReceived, rtcGiftShown, rtcReturned;
        private static bool rtcAnniversary;
        private static DateTime? rtcAnniversaryConfession;
        private static bool rtcPresentQuery, rtcSent;
        private static bool rtcCancelGift, rtcSelectorCancelled, rtcGiftConfirmed, rtcSelectionRead, rtcSelectorCaptured;
        private static int rtcGirl;
        private static DateTime rtcClock = new DateTime(2026, 10, 30, 18, 37, 0);
        private static ulong rtcToken;
        private static uint rtcItem, rtcReceipt;
        private static int rtcDialogues;
        private static string rtcGiftPresentationKind;
        private static ScenarioRuntime rtcObserved;
        private static LovePlusRenewalUiInputDriver rtcInteraction;
        private static readonly List<object> rtcCommands = new List<object>();
        private static object HomeRtcReport => new { enabled = testHomeRtc, anniversary = rtcAnniversary, confessionFixture = rtcAnniversaryConfession, girlBirthday = rtcGirlBirthday, seasonalScheduled = rtcSeasonal, whiteDay = rtcWhiteDay, whiteDaySourceSha256 = rtcWhiteDaySourceSha256, whiteDaySourceReceipt = rtcWhiteDaySourceReceipt, whiteDayEffectiveType = rtcWhiteDayEffectiveType, seasonalPlanPhase = rtcSeasonalPlanPhase, seasonalPlanCancelled = rtcSeasonalPlanCancelled, seasonalSelectionNativeObserved = rtcSeasonalSelectionObserved, seasonalSelectionTrace = rtcSeasonalSelectionTrace, interaction = rtcInteraction == null ? null : new { rtcInteraction.Accepted, rtcInteraction.TouchStages, rtcInteraction.RomanticStages, rtcInteraction.KissStages, rtcInteraction.SuccessfulKissStages, rtcInteraction.GoodCountTotal, rtcInteraction.BadCountTotal, rtcInteraction.KissAttemptsTotal }, characterType = rtcCharacterType, girl = rtcGirl, rtcClock, rtcToken,
            rtcCancelled, rtcSelected, rtcReceived, rtcGiftShown, rtcReturned, rtcPresentQuery, rtcSent,
            rtcCancelGift, rtcSelectorCancelled, rtcGiftConfirmed, rtcSelectorCaptured, rtcSelectionRead, rtcItem, rtcReceipt, rtcDialogues, rtcGiftPresentationKind, rtcCommands,
            archive = HomeEventArchiveReport, girlBirthdayChecks = GirlBirthdayReport, fixedBirthdayChecks = FixedBirthdayReport, seasonalDiary = SeasonalDiaryReport, itemSpriteOutput = ItemSpriteOutputReport };

        public static void RunBirthdayFromCommandLine()
        {
            RunHomeRtc(false);
            rtcCharacterType = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_SEASONAL_UI_CHARACTER_TYPE"), out var type) ? type : 0;
            Require(LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)rtcGirl, rtcCharacterType),
                "Invalid original player-birthday personality.");
        }

        public static void RunAnniversaryFromCommandLine()
        {
            RunHomeRtc(true);
        }

        private static void RunHomeRtc(bool anniversary)
        {
            Run(false); testHomeRtc = true;
            rtcSeasonal = rtcWhiteDay = rtcChristmas = false; rtcCharacterType = 0; rtcClock = new DateTime(2026, 10, 30, 18, 37, 0);
            rtcAnniversary = anniversary;
            rtcGirlBirthday = false;
            rtcAnniversaryConfession = null;
            rtcPresentQuery = rtcSent = false;
            rtcCancelGift = Environment.GetEnvironmentVariable("LOVEPLUS_RTC_UI_CANCEL_GIFT") == "1";
            rtcSelectorCancelled = rtcGiftConfirmed = rtcSelectionRead = rtcSelectorCaptured = false;
            rtcGirl = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_RTC_UI_GIRL"), out var girl) ? girl : 0;
            Require(rtcGirl >= 0 && rtcGirl < 3, "Invalid birthday fixture girl.");
            if (anniversary)
            {
                rtcCharacterType = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_SEASONAL_UI_CHARACTER_TYPE"), out var type) ? type : 0;
                Require(LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)rtcGirl, rtcCharacterType),
                    "Invalid original anniversary personality.");
                var clock = Environment.GetEnvironmentVariable("LOVEPLUS_RTC_UI_DATE");
                if (!string.IsNullOrEmpty(clock)) rtcClock = DateTime.ParseExact(clock, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture).AddHours(18).AddMinutes(37);
                var anchor = Environment.GetEnvironmentVariable("LOVEPLUS_RTC_UI_CONFESSION_DATE");
                rtcAnniversaryConfession = string.IsNullOrEmpty(anchor) ? rtcClock.AddYears(-1) :
                    DateTime.ParseExact(anchor, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                Require(rtcAnniversaryConfession < rtcClock.AddDays(-363), "Annual fixture lacks the real elapsed-year boundary.");
            }
            rtcCancelled = rtcSelected = rtcReceived = rtcGiftShown = rtcReturned = false;
            rtcToken = rtcItem = rtcReceipt = 0; rtcDialogues = 0; rtcObserved = null; rtcCommands.Clear(); rtcInteraction = null; rtcGiftPresentationKind = null;
            ResetHomeEventArchiveChecks(); ResetSeasonalDiaryChecks(); ResetItemSpriteOutputChecks();
        }

        private static void TickBirthday(LovePlusPersistentSession live, GameObject home)
        {
            if (rtcFixedBirthday != 0) { TickFixedBirthday(live, home); return; }
            rtcInteraction?.Tick();
            ObserveVisibleItemSpriteOutput("live-home");
            if (EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = EditorApplication.timeSinceStartup + .12;
            var scheduler = Get<LovePlusStoryModeSession>("storyModeSession");
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (rtcSeasonal && !rtcSelected && !TryEnterSeasonalSchedule(live, home, scheduler, runtime)) return;
            if (!rtcSelected)
            {
                Require((rtcSeasonal ? scheduler.IsExecutingLoverAction && scheduler.CurrentExecutingEvent?.Subtype == 6 :
                    scheduler.IsExecutingLoverHomeInterrupt && scheduler.CurrentExecutingEvent?.Subtype == (rtcChristmas ? 6 : 8)),
                    "Actual Home did not select the original birthday: " + Get<Text>("loverHomeStatus")?.text);
                rtcToken = scheduler.CurrentExecutingEvent.Token; rtcSelected = true;
                ObserveHomeEventArchiveStart(live, scheduler);
                ObserveSeasonalDiaryStart(live, scheduler);
                if (rtcChristmas) VerifyChristmasEntry(live);
                if (rtcGirlBirthday) VerifyGirlBirthdayEntry(live);
                if (rtcAnniversary) VerifyAnnualPersonalityEntry(live);
                rtcInteraction = new LovePlusRenewalUiInputDriver(host, Capture);
            }
            ObserveSeasonalDiaryPrivate(live);
            if (rtcSeasonal && !rtcWhiteDay && runtime != null) ObserveEarlySeasonalSelection(runtime);
            if (rtcWhiteDay && TryFinishWhiteDay(live, home)) return;
            if (rtcChristmas && TryFinishChristmas(live, home)) return;
            if (rtcGirlBirthday && TryFinishGirlBirthday(live, home)) return;
            if (!rtcChristmas && !rtcGirlBirthday && rtcReceived && home != null && home.activeInHierarchy && !live.HasScheduledEventCheckpoint)
            {
                Require(rtcCancelled && rtcGiftShown, "Birthday omitted cancellation or actual gift dialogue.");
                VerifyHomeEventArchiveCompleted(live);
                VerifySeasonalDiaryCompleted(live);
                Call("SaveFromUi");
                Require(live.TryLoad(), "Complete birthday save failed disk reload.");
                VerifySeasonalDiaryReloaded(live);
                var received = new LovePlusLoverReceivedGiftState(live.ScenarioState);
                Require(live.Progression.LoverMode.Inventory.ReadDateAccessoryOwnership((int)rtcItem) &&
                    received.ReadStatus((int)rtcItem) == (rtcSeasonal ? 21 : rtcAnniversary ? 19 : 17) &&
                    received.FirstBirthdayGift == (rtcAnniversary || rtcSeasonal ? 255 : rtcItem) &&
                    received.ReadReceipt((int)rtcItem) == rtcReceipt && rtcReceipt != 0 &&
                    live.ScenarioState.ReadBitFlag((rtcSeasonal ? 0x01000012u : rtcAnniversary ? 0x01000017u : 0x01000015u) + (uint)rtcGirl * 0x01000000u) == 1, "RTC gift ownership/status/date/completion did not survive disk reload.");
                if (rtcAnniversary)
                {
                    var inventory = live.Progression.LoverMode.Inventory;
                    Require(rtcSelectionRead && (rtcCancelGift ? rtcSelectorCancelled : rtcGiftConfirmed) && rtcSent &&
                        inventory.TryReadSecondaryOwned(464, out var given) && given &&
                        inventory.TryReadSecondaryOwned(0, out var wrongGiven) && !wrongGiven &&
                        inventory.TryReadGivenDate(464, out var date) && date?.Date == rtcClock.Date &&
                        new LovePlusLoverGiftHistory(live.ScenarioState).TryReadFirstGift(out var first) && first == 464,
                        "Annual fixed present was lost, duplicated as item0 or omitted from original history.");
                }
                if (rtcSeasonal)
                {
                    Require(rtcSeasonalPlanCancelled && rtcSeasonalSelectionTrace.Exists(value => value.StartsWith("retry:")) && live.StoryMode.LoverCurrentDay.Plan.Record(0).EventProcessed != 0 &&
                        live.StoryMode.LoverCurrentDay.Plan.Record(0).Event.Token == rtcToken,
                        "Seasonal original plan did not persist its completed descriptor.");
                    Call("RecreateStoryModeSession");
                    Require(!Get<LovePlusStoryModeSession>("storyModeSession").TryBeginDueLoverAction(rtcClock,
                        (_, __, ___, ____) => throw new Exception("Completed Valentine event was rerolled."), out _, out _),
                        "Seasonal event repeated after disk reload.");
                }
                VerifyHomeEventArchiveReloaded(live);
                rtcReturned = true; Capture("birthday-returned-and-reloaded"); Finish(); return;
            }
            if (runtime == null) return;
            Require(runtime.Status != ScenarioRuntimeStatus.Faulted, "Birthday VM failed: " + runtime.Error);
            if (!SeasonalDiaryRuntimeIsCurrent(runtime)) return;
            if (!ReferenceEquals(runtime, rtcObserved))
            {
                rtcObserved = runtime;
                ObserveHomeEventArchiveRuntime(runtime);
                ObserveSeasonalDiaryRuntime(runtime);
                if (rtcSeasonal && !rtcWhiteDay && runtime.GameState.ReadGlobal(40) ==
                    39u + (uint)rtcGirl * 3 + Math.Min(2u, runtime.GameState.ReadU8Flag(0x040001f3)))
                    rtcItem = runtime.GameState.ReadGlobal(40); //Read an already executed original output, if present.
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (!ReferenceEquals(Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime, runtime)) return;
                    var id = context.Operation.function_id;
                    ObserveHomeEventArchiveCommand(context);
                    ObserveSeasonalDiaryCommand(context);
                    if (id != 1009 && id != 352 && id != 894 && id != 1000 && id != 351 && id != 968 && id != 1063 && id != 1064) return;
                    rtcCommands.Add(new { id, arguments = context.Arguments, result = result.ReturnValue });
                    if (id == 1000 && (rtcAnniversary || rtcWhiteDay || rtcChristmas))
                    {
                        Require(result.ReturnValue == 464, "Annual live present query must return original item464.");
                        rtcPresentQuery = true;
                    }
                    if (id == 351 && (rtcAnniversary || rtcWhiteDay || rtcChristmas || rtcGirlBirthday))
                    {
                        Require(rtcSelectionRead && context.RequireArgument(context.Arguments.Count - 2) == (rtcChristmas || rtcGirlBirthday ? (uint)rtcChristmasPresent : 464u),
                            "Annual sender did not use the original fixed present.");
                        rtcSent = true;
                        if (rtcWhiteDay) rtcItem = 464;
                    }
                    if (id == 1064 && (rtcAnniversary || rtcWhiteDay || rtcChristmas || rtcGirlBirthday))
                    {
                        Require(result.ReturnValue == (rtcCancelGift ? 513u : rtcChristmas || rtcGirlBirthday ? (uint)rtcChristmasPresent : 464u),
                            "Annual selected-present reader differs from the actual selector result.");
                        rtcSelectionRead = true;
                    }
                    if (id == 1009)
                    {
                        Require((rtcSeasonal || rtcCancelled) && context.RequireArgument(context.Arguments.Count - 2) == (rtcSeasonal ? 2 : rtcAnniversary ? 3 : rtcChristmas ? 0 : 1) &&
                            context.RequireLastArgument() == rtcGirl && result.ReturnValue < 60, "Birthday selected a non-original event gift.");
                        if (rtcAnniversary) Require(result.ReturnValue == 33u + (uint)rtcGirl,
                            "Annual anniversary did not use its original girl-specific item.");
                        if (rtcSeasonal)
                        {
                            Require(result.ReturnValue == 39u + (uint)rtcGirl * 3 + Math.Min(2u, context.GameState.ReadU8Flag(0x040001f3)),
                                "Valentine did not use the original girl/counter gift selection.");
                            rtcSeasonalSelectionObserved = true;
                        }
                        rtcItem = result.ReturnValue;
                    }
                    if (id == 352)
                    {
                        if (rtcSeasonal && rtcItem == 0)
                        {
                            rtcItem = context.GameState.ReadGlobal(40);
                            Require(rtcItem == 39u + (uint)rtcGirl * 3 + Math.Min(2u, context.GameState.ReadU8Flag(0x040001f3)),
                                "Actual seasonal global40 output does not match the original selector.");
                        }
                        Require(context.RequireArgument(context.Arguments.Count - 2) == rtcItem && context.RequireLastArgument() == rtcGirl,
                            "Birthday receipt did not use the selected item/girl.");
                        rtcReceived = true;
                        rtcReceipt = new LovePlusLoverReceivedGiftState(context.GameState).ReadReceipt((int)rtcItem);
                    }
                };
            }
            var ticket = runtime.PendingTicket;
            if ((rtcAnniversary || rtcWhiteDay || rtcChristmas || rtcGirlBirthday) && OwnsRtcGiftSelector(runtime))
            {
                if (!rtcSelectorCaptured) { Capture(rtcChristmas ? "christmas-gift-selector" : rtcWhiteDay ? "white-day-gift-selector" : "annual-gift-selector"); rtcSelectorCaptured = true; }
                var buttons = UnityEngine.Object.FindObjectsOfType<Button>();
                var button = Array.Find(buttons, value => value.name == (rtcCancelGift ? "Gift Cancel" : "Gift Confirm") && value.IsInteractable());
                if (button != null && TryClick(button))
                {
                    if (rtcCancelGift) rtcSelectorCancelled = true; else rtcGiftConfirmed = true;
                    return;
                }
                var item = Array.Find(buttons, value => value.name == "Gift Item " + (rtcChristmas || rtcGirlBirthday ? rtcChristmasPresent : 464) && value.IsInteractable());
                if (item != null) TryClick(item);
                return;
            }
            if (ticket?.Kind == ScenarioTicketKind.Dialogue)
            {
                if (!rtcCancelled)
                {
                    Capture("birthday-before-cancel");
                    var checkpoint = InMemoryCheckpoint(live);
                    Require(checkpoint != null, "RTC started without its full checkpoint.");
                    Call("StopOriginalScenario", false);
                    var boundary = LovePlusSaveCodec.Restore(checkpoint);
                    Require(!live.HasScheduledEventCheckpoint && JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()) ==
                        JsonConvert.SerializeObject(boundary.ScenarioState.CaptureSnapshot()) &&
                        JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression) ==
                        JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(boundary.Progression, boundary.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression),
                        "Birthday cancellation leaked flags, inventory, relationship or RNG.");
                    VerifyHomeEventArchiveCancelled(live, boundary);
                    VerifySeasonalDiaryCancelled(live, boundary);
                    new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(live.SlotName, checkpoint);
                    Require(live.TryLoad(), "Selected birthday checkpoint failed disk reload.");
                    VerifyHomeEventArchiveRetryLoaded(live);
                    VerifySeasonalDiaryRetried(live);
                    Call("RecreateStoryModeSession"); rtcCancelled = true; rtcObserved = null;
                    Call("StartOrContinueStory", true, true);
                    return;
                }
                if ((rtcReceived || rtcGirlBirthday && rtcSent) && !rtcGiftShown) { Capture("birthday-gift-dialogue"); rtcGiftShown = true; rtcGiftPresentationKind = rtcGirlBirthday ? "dialogue-after-sending" : "dialogue-after-receipt"; }
                rtcDialogues++; Call("OnScenarioAdvance"); return;
            }
            if (ticket?.Kind == ScenarioTicketKind.Choice)
            {
                var choice = Array.Find(UnityEngine.Object.FindObjectsOfType<Button>(), value => value.name == "Scenario Choice 1" && value.IsInteractable());
                if (choice != null) TryClick(choice);
            }
            //Some original Valentine variants record352 after their last
            //dialogue and proceed straight to interaction. Observe that real
            //visible wait instead of requiring an invented follow-up line.
            if (rtcSeasonal && rtcReceived && !rtcGiftShown && ticket?.Kind == ScenarioTicketKind.Touch &&
                Get<UnityScenarioScreenSink>("screenPresentation").OverlayAlpha <= .01f)
            {
                Capture("valentine-receipt-into-interaction"); rtcGiftShown = true;
                rtcGiftPresentationKind = "interaction-after-receipt";
            }
            if (ticket?.Kind == ScenarioTicketKind.Touch && !ReferenceEquals(ticket, Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction")?.Host.ResultTicket))
                ScenarioTouchUiDriver.TryPressBody(Get<UnityScenarioTouchSink>("touchPresentation"));
        }

        private static bool OwnsRtcGiftSelector(ScenarioRuntime runtime)
        {
            var panel = Get<LovePlusLoverDateSelectionPanel>("loverDateSelection");
            if (panel?.Root == null || !panel.Root.activeInHierarchy) return false;
            var ticket = runtime?.PendingTicket;
            return ticket != null && (ticket.Kind == ScenarioTicketKind.Platform && ticket.Payload == 968 ||
                runtime.RegisteredAsyncCommands.Contains(968u) &&
                Get<ScenarioAllPresentationBarrier>("allPresentationBarrier").OwnsScopedWait(runtime, ticket));
        }
    }
}
