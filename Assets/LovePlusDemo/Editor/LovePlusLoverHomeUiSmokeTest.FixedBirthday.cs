using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        // F1 player -week; F2 player -day; F3 girl -week;
        // F4 player late receipt; F5 girl late sending; F6 annual late receipt.
        private static int rtcFixedBirthday;
        private static DateTime rtcFixedConfession;
        private static bool rtcFixedNativeSelection, rtcFixedStatusWriter;
        private static string rtcFixedPlanPreview;
        private static string rtcFixedPurchasedRecord;
        private static readonly List<string> rtcFixedSeenWriters = new List<string>();
        private static readonly List<object> rtcFixedDirectories = new List<object>();
        private sealed class FixedBirthdayPrelude
        {
            public string token;
            public byte subtype;
            public bool completed;
        }
        private static readonly List<FixedBirthdayPrelude> rtcFixedPreludes = new List<FixedBirthdayPrelude>();
        private static readonly HashSet<ScenarioRuntime> rtcFixedPreludeRuntimes = new HashSet<ScenarioRuntime>();
        private static int FixedBirthdaySlot => rtcFixedBirthday <= 3 ? 2 : 3;
        private static byte FixedBirthdaySubtype => rtcFixedBirthday == 1 ? (byte)6 : (byte)9;
        private static int FixedBirthdayBirthMonth => rtcFixedBirthday == 1 || rtcFixedBirthday == 2 || rtcFixedBirthday == 4 ? 11 : 1;
        private static int FixedBirthdayBirthDay => FixedBirthdayBirthMonth == 11 ? 5 : 1;
        private static uint FixedBirthdayMainFlag => ((uint)rtcGirl + 1) << 24 |
            (rtcFixedBirthday == 3 || rtcFixedBirthday == 5 ? 0x16u : rtcFixedBirthday == 6 ? 0x17u : 0x15u);
        private static int FixedBirthdayReceives => rtcFixedBirthday == 4 || rtcFixedBirthday == 6 ? 1 : 0;
        private static int FixedBirthdaySends => rtcFixedBirthday == 5 ? 1 : 0;
        private static int FixedBirthdaySentItem => rtcCancelGift ? 464 : rtcChristmasPresent;
        private static uint FixedBirthdayGiftKind => rtcFixedBirthday == 4 ? 1u : 4u;
        private static byte FixedBirthdayReceiptStatus => rtcFixedBirthday == 4 ? (byte)17 : (byte)19;
        // Formal 118 routes/entry0, NOT scenario object indices.
        private static ulong FixedBirthdayToken => new[] { 0x14UL, 0x0bUL, 0x01UL }[rtcGirl] << 56 |
            118UL << 40 | new[] { 0UL, 0x1f4UL, 0x1f5UL, 0x259UL, 0x12dUL, 0x135UL, 0x12eUL }[rtcFixedBirthday] << 24;
        private static uint FixedBirthdaySeen => new[]
        {
            new[] { 0u, 0x94001ec5u, 0x94001ec6u, 0x94001ed1u, 0x94001eafu, 0x94001eb9u, 0x94001eb0u },
            new[] { 0u, 0x8b001eddu, 0x8b001edeu, 0x8b001eefu, 0x8b001ec7u, 0x8b001ed1u, 0x8b001ec8u },
            new[] { 0u, 0x81001ec5u, 0x81001ec6u, 0x81001ed7u, 0x81001eafu, 0x81001eb9u, 0x81001eb0u }
        }[rtcGirl][rtcFixedBirthday];

        private static object FixedBirthdayReport => new
        {
            enabled = rtcFixedBirthday != 0, task = "F" + rtcFixedBirthday,
            fixture = new { girl = rtcGirl, rawCharacterType = rtcCharacterType, clock = rtcClock,
                birthMonth = FixedBirthdayBirthMonth, birthDay = FixedBirthdayBirthDay, confession = rtcFixedConfession },
            slot = FixedBirthdaySlot, subtype = FixedBirthdaySubtype,
            expectedToken = rtcFixedBirthday == 0 ? null : FixedBirthdayToken.ToString("x16"),
            expectedSeen = rtcFixedBirthday == 0 ? null : FixedBirthdaySeen.ToString("x8"),
            rtcFixedNativeSelection, rtcFixedStatusWriter, actualSeenWriters = rtcFixedSeenWriters,
            purchasedItemBefore = rtcFixedPurchasedRecord,
            directories = rtcFixedDirectories, preludes = rtcFixedPreludes,
            scope = "Actual unfiltered four-slot calendar/refine directory; plan cancel/confirm; real native76 seen writer; full checkpoint cancellation and disk retry; root END, one Diary summary and disk reload. Only initial profile/date/relationship and F5 complete original p939 purchase are fixtures. No selected token, result or eligibility flag injected. Completed G1/A1 blocking and annual reset remain separate follow-up checks."
        };

        public static void RunFixedBirthdayFromCommandLine()
        {
            RunHomeRtc(false);
            var requested = Environment.GetEnvironmentVariable("LOVEPLUS_FIXED_BIRTHDAY_KIND");
            Require(requested != null && requested.Length == 2 && requested[0] == 'F' &&
                int.TryParse(requested.Substring(1), out rtcFixedBirthday) && rtcFixedBirthday >= 1 && rtcFixedBirthday <= 6,
                "Set LOVEPLUS_FIXED_BIRTHDAY_KIND to F1..F6.");
            Require(!rtcCancelGift || rtcFixedBirthday == 5, "Only F5 has a gift-selector cancellation case.");
            rtcSeasonal = true; // Reuse actual calendar UI/Diary checks, not Home type5.
            rtcCharacterType = 0;
            rtcFixedConfession = rtcFixedBirthday == 6 ? new DateTime(2026, 10, 30) :
                rtcFixedBirthday == 1 || rtcFixedBirthday == 2 || rtcFixedBirthday == 4 ?
                    new DateTime(2027, 9, 1) : new DateTime(2027, 1, 1);
            var birthday = LovePlusTitleNativeDocument.Load().Date(2027, rtcGirl).days.Single();
            var girlDate = new DateTime(2027, birthday / 100, birthday % 100);
            var date = rtcFixedBirthday == 1 ? new DateTime(2027, 10, 24) :
                rtcFixedBirthday == 2 ? new DateTime(2027, 11, 4) :
                rtcFixedBirthday == 3 ? girlDate.AddDays(-7) :
                rtcFixedBirthday == 4 ? new DateTime(2027, 11, 6) :
                rtcFixedBirthday == 5 ? girlDate.AddDays(1) : new DateTime(2027, 11, 1);
            var requestedDate = Environment.GetEnvironmentVariable("LOVEPLUS_RTC_UI_DATE");
            if (!string.IsNullOrEmpty(requestedDate))
                date = DateTime.ParseExact(requestedDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            rtcClock = LovePlusLoverScheduleDirectory.SlotTime(date, FixedBirthdaySlot);
            rtcFixedNativeSelection = rtcFixedStatusWriter = false; rtcFixedPlanPreview = rtcFixedPurchasedRecord = null;
            rtcFixedSeenWriters.Clear(); rtcFixedDirectories.Clear();
            rtcFixedPreludes.Clear(); rtcFixedPreludeRuntimes.Clear();
            rtcSeasonalPlanPhase = 0; rtcSeasonalPlanCancelled = rtcSeasonalReloaded = rtcSeasonalSelectionObserved = false;
            rtcSeasonalSelectionTrace.Clear();
            rtcChristmasPresent = -1; rtcChristmasPurchasePrice = 0; rtcChristmasShopId = -1; rtcChristmasPurchaseCompleted = false;
        }

        private static void ObserveFixedBirthdayDirectory(LovePlusLoverSchedulePlanningSession planning)
        {
            if (rtcFixedBirthday == 5 && rtcFixedPurchasedRecord == null)
            {
                rtcFixedPurchasedRecord = FixedBirthdayPurchasedRecord(Get<LovePlusPersistentSession>("persistentSession").Progression.LoverMode.Inventory);
                File.WriteAllText(Path.Combine(output, "fixed-birthday-purchased-item-before.json"), rtcFixedPurchasedRecord);
            }
            // Record every real row BEFORE asserting; a higher-priority event
            // is an observed competing route, never removed to force this one.
            var actual = planning.Candidates.Select((rows, slot) => new
            {
                slot, selection = planning.Selection(slot), rows = rows.Select(row => new
                { row.Category, descriptor = row.Event == null ? null : new { row.Event.Type, row.Event.Subtype,
                    token = row.Event.Token.ToString("x16"), row.Event.Date } }).ToArray()
            }).ToArray();
            rtcFixedDirectories.Add(new { phase = rtcSeasonalPlanPhase, actual });
            File.WriteAllText(Path.Combine(output, "fixed-birthday-directories.json"),
                JsonConvert.SerializeObject(rtcFixedDirectories, Formatting.Indented));
            var target = planning.Candidates[FixedBirthdaySlot];
            Require(target.Count == 1 && planning.Selection(FixedBirthdaySlot).Category == 29 &&
                target[0].Event?.Type == 3 && target[0].Event.Subtype == FixedBirthdaySubtype &&
                target[0].Event.Token == FixedBirthdayToken && target[0].Event.Date == rtcClock,
                "Unfiltered original directory selected a different/missing fixed root; see fixed-birthday-directories.json.");
        }

        private static string FixedBirthdayPurchasedRecord(LovePlusLoverItemInventory inventory) =>
            JsonConvert.SerializeObject(new
            {
                item = rtcChristmasPresent, owned = inventory.owned[rtcChristmasPresent],
                status = inventory.status[rtcChristmasPresent],
                purchase = inventory.purchaseRecord.Skip(rtcChristmasPresent * 3).Take(3).ToArray(),
                given = inventory.givenRecord?.Skip(rtcChristmasPresent * 3).Take(3).ToArray(),
                givenKnown = inventory.givenRecordKnown?[rtcChristmasPresent],
                secondary = inventory.secondaryOwned?[rtcChristmasPresent],
                secondaryKnown = inventory.secondaryOwnedKnown?[rtcChristmasPresent],
                isNew = inventory.newGiftItems?[rtcChristmasPresent]
            });

        private static void ObserveFixedBirthdaySeen(ScenarioRuntime runtime)
        {
            var marker = "(0x1,0x" + FixedBirthdaySeen.ToString("x") + ")";
            foreach (var line in Get<List<string>>("debugInstructionEvents").Where(value => value.Contains(" fn76 ") && value.Contains(marker)))
            {
                var observed = (rtcCancelled ? "retry:" : "initial:") + line;
                if (!rtcFixedSeenWriters.Contains(observed)) rtcFixedSeenWriters.Add(observed);
            }
            Require(runtime.GameState.ReadBitFlag(FixedBirthdayMainFlag) == 0,
                "A preview/late root fabricated its main birthday/annual completion flag.");
        }

        private static void VerifyFixedBirthdayPlanCancelled(LovePlusPersistentSession live, ScenarioGameState expected)
        {
            //The real Cancel callback re-enables the SD surface, then refreshes
            //its youthful menu and RTC graph. Compare all actual owners,
            //never the unpublished plan copy or an arbitrary RNG allowance.
            var now = live.StoryMode.LoverCurrentDay.ObservedAt.Value;
            var calendar = new LovePlusLoverCalendar(live.StoryMode.Profile, live.Progression.ProfileConfessionDate, rtcGirl);
            var lover = live.Progression.LoverMode;
            var plan = live.StoryMode.LoverCurrentDay.Plan;
            var slot = LovePlusLoverScheduleDirectory.SlotAt(now);
            var activity = slot < 4 ? plan.Record(slot).Category : 0;
            var notice = LovePlusHomeCurrentAction.Resolve(now, rtcGirl, live.StoryMode.Profile,
                live.Progression.ProfileConfessionDate ?? lover.RelationshipStartedDate, plan, lover.Appointments, expected);
            var seen = lover.Appearance.clothing_seen_298;
            var sd = LovePlusHomeSdRules.Select(rtcGirl, now, activity, calendar.IsSchoolHoliday(now),
                seen != null && seen.Length > 3 && (seen[3] & 2) != 0, notice.Notice, expected.NextRandom);
            Require(Get<LovePlusHomeSdPresenter>("loverHomeSd").ModelSelector == sd.Model,
                "Returning Home did not use its actual SD model selection.");
            var weather = LovePlusLoverWeatherResolver.TryApply(expected, now, calendar.ForcedSunny(now));
            var input = new LovePlusLoverDreamProgressionInput(live.Progression, now,
                bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true, scenarioState: expected,
                playerProfile: live.StoryMode.Profile, weatherAvailable: weather,
                currentDay: live.StoryMode.LoverCurrentDay, calendarEnabled: true)
            {
                NativeClockTime = now, IsFriendContext = false, IgnoreFixedStudySessionCapacity = true,
                StorageTaskPresent = true, StorageTaskError = 0
            };
            var picker = LovePlusLoverSleepEventResolver.LoadFromResources();
            var context = new LovePlusLoverDreamConditionContext(expected, input);
            var youthCandidates = picker.CollectRefine("refine_condition_youthful", context.Evaluate, expected.ReadBitFlag);
            var youth = new LovePlusLoverHomeYouthCache().Refresh(now, rtcGirl, youthCandidates,
                count => (int)expected.NextRandom((uint)count), true);
            var selected = LovePlusLoverHomeInterruptResolver.Resolve(expected, now, 0x38, 0,
                picker, context.Evaluate,
                count => (int)expected.NextRandom((uint)count));
            File.WriteAllText(Path.Combine(output, "fixed-plan-cancel-expected-home.json"),
                JsonConvert.SerializeObject(expected.CaptureSnapshot()));
            File.WriteAllText(Path.Combine(output, "fixed-plan-cancel-home-selection.json"),
                JsonConvert.SerializeObject(new { token = selected?.Token.ToString("x16"), selected?.Subtype,
                    sd, activity, notice = notice.Notice,
                    youthCandidates = youthCandidates.Count, youth = youth?.Token.ToString("x16"),
                    actualSecondaryChoice = Get<int>("loverHomeSecondaryChoice"),
                    actualSecondaryToken = Get<LovePlusEventState>("loverHomeSecondaryEvent")?.Token.ToString("x16") }));
            Require(JsonConvert.SerializeObject(expected.CaptureSnapshot()) == JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()),
                "Plan cancellation differs from the actual Home RTC query or leaked its private preview state.");
        }

        private static void DriveFixedBirthdayPrelude(LovePlusStoryModeSession scheduler, ScenarioRuntime runtime)
        {
            if (runtime == null || runtime.Status == ScenarioRuntimeStatus.Completed) return;
            var selected = scheduler.CurrentExecutingEvent;
            Require(scheduler.IsExecutingLoverHomeInterrupt && selected != null &&
                (selected.Token == 0x1000460064000000UL || selected.Token == 0x10003c0000000000UL),
                "Unverified fixed-birthday Home prelude: " + selected?.Token.ToString("x16"));
            if (rtcFixedPreludeRuntimes.Add(runtime))
            {
                var observed = new FixedBirthdayPrelude { token = selected.Token.ToString("x16"), subtype = selected.Subtype };
                rtcFixedPreludes.Add(observed);
                runtime.ExecutionCompleted += (_, __) => observed.completed = true;
                if (rtcInteraction == null) rtcInteraction = new LovePlusRenewalUiInputDriver(host, Capture);
            }
            var ticket = runtime.PendingTicket;
            if (ticket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
            else if (ticket?.Kind == ScenarioTicketKind.Choice)
            {
                var choice = Array.Find(UnityEngine.Object.FindObjectsOfType<Button>(), value =>
                    value.name == "Scenario Choice 1" && value.IsInteractable());
                if (choice != null) TryClick(choice);
            }
            else if (ticket?.Kind == ScenarioTicketKind.Touch && !ReferenceEquals(ticket,
                Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction")?.Host.ResultTicket))
                ScenarioTouchUiDriver.TryPressBody(Get<UnityScenarioTouchSink>("touchPresentation"));
        }

        private static void TickFixedBirthday(LovePlusPersistentSession live, GameObject home)
        {
            rtcInteraction?.Tick(); ObserveVisibleItemSpriteOutput("fixed-birthday");
            if (EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = EditorApplication.timeSinceStartup + .12;
            var scheduler = Get<LovePlusStoryModeSession>("storyModeSession");
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (!rtcSelected && !TryEnterSeasonalSchedule(live, home, scheduler, runtime)) return;
            if (!rtcSelected)
            {
                Require(scheduler.IsExecutingLoverAction && scheduler.CurrentExecutingEvent?.Type == 3 &&
                    scheduler.CurrentExecutingEvent.Subtype == FixedBirthdaySubtype && scheduler.CurrentExecutingEvent.Token == FixedBirthdayToken &&
                    scheduler.LoverActionTime == rtcClock, "Fixed birthday did not launch its actual slot2/3 entry0.");
                rtcToken = scheduler.CurrentExecutingEvent.Token; rtcSelected = true;
                Require(rtcFixedBirthday != 5 || rtcChristmasPurchaseCompleted, "F5 omitted its actual original p939 purchase.");
                ObserveSeasonalDiaryStart(live, scheduler);
                var checkpoint = InMemoryCheckpoint(live);
                Require(checkpoint != null && LovePlusSaveCodec.Restore(checkpoint).ScenarioState.ReadBitFlag(FixedBirthdaySeen) == 0,
                    "Fixed birthday was qualified by an already-seen checkpoint.");
                rtcInteraction = new LovePlusRenewalUiInputDriver(host, Capture);
            }
            ObserveSeasonalDiaryPrivate(live);
            if (TryFinishFixedBirthday(live, home)) return;
            if (runtime == null) return;
            Require(runtime.Status != ScenarioRuntimeStatus.Faulted, "Fixed birthday VM failed: " + runtime.Error);
            if (!SeasonalDiaryRuntimeIsCurrent(runtime)) return;
            ObserveFixedBirthdaySeen(runtime);
            if (!ReferenceEquals(runtime, rtcObserved))
            {
                rtcObserved = runtime; ObserveSeasonalDiaryRuntime(runtime);
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (!ReferenceEquals(Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime, runtime)) return;
                    ObserveSeasonalDiaryCommand(context);
                    var id = context.Operation.function_id;
                    if (id != 76 && id != 1009 && id != 352 && id != 351 && id != 894 && id != 968 && id != 1063 && id != 1064) return;
                    rtcCommands.Add(new { id, arguments = context.Arguments, result = result.ReturnValue });
                    if (id == 1009)
                    {
                        Require(FixedBirthdayReceives == 1 && context.RequireArgument(context.Arguments.Count - 2) == FixedBirthdayGiftKind &&
                            context.RequireLastArgument() == rtcGirl && result.ReturnValue < 60,
                            "Late receipt did not use its original kind1/kind4 selector.");
                        rtcFixedNativeSelection = true; rtcItem = result.ReturnValue;
                    }
                    if (id == 352)
                    {
                        Require(rtcFixedNativeSelection && context.RequireArgument(context.Arguments.Count - 2) == rtcItem &&
                            context.RequireLastArgument() == rtcGirl, "Late receipt differs from its actual native1009 result.");
                        rtcReceived = true; rtcReceipt = new LovePlusLoverReceivedGiftState(context.GameState).ReadReceipt((int)rtcItem);
                    }
                    if (id == 1064)
                    {
                        Require(rtcFixedBirthday == 5 && result.ReturnValue == (rtcCancelGift ? 513u : (uint)rtcChristmasPresent),
                            "F5 selection reader did not retain the actual chosen item/cancel513.");
                        rtcSelectionRead = true;
                    }
                    if (id == 351)
                    {
                        Require(rtcFixedBirthday == 5 && rtcSelectionRead &&
                            context.RequireArgument(context.Arguments.Count - 2) == FixedBirthdaySentItem && context.RequireLastArgument() == rtcGirl,
                            "F5 did not send its actual chosen/default464 present.");
                        rtcSent = true;
                    }
                    if (id == 894)
                    {
                        Require(context.Arguments.Count >= 3 &&
                            context.RequireArgument(context.Arguments.Count - 3) == (rtcFixedBirthday == 5 ? 10u : FixedBirthdayReceiptStatus) &&
                            context.RequireArgument(context.Arguments.Count - 2) == (rtcFixedBirthday == 5 ? (uint)FixedBirthdaySentItem : rtcItem) &&
                            context.RequireLastArgument() == (rtcFixedBirthday == 5 ? 6u : 3u), "Fixed birthday native894 status/category writer differs.");
                        rtcFixedStatusWriter = true;
                    }
                };
            }
            var ticket = runtime.PendingTicket;
            if (rtcFixedBirthday == 5 && OwnsRtcGiftSelector(runtime))
            {
                if (!rtcSelectorCaptured) { Capture("F5-real-gift-selector"); rtcSelectorCaptured = true; }
                var buttons = UnityEngine.Object.FindObjectsOfType<Button>();
                var selected = Array.Find(buttons, value => value.name == (rtcCancelGift ? "Gift Cancel" : "Gift Confirm") && value.IsInteractable());
                if (selected != null && TryClick(selected))
                { if (rtcCancelGift) rtcSelectorCancelled = true; else rtcGiftConfirmed = true; return; }
                var item = Array.Find(buttons, value => value.name == "Gift Item " + rtcChristmasPresent && value.IsInteractable());
                if (item != null) TryClick(item);
                return;
            }
            if (ticket?.Kind == ScenarioTicketKind.Dialogue)
            {
                Require(runtime.GameState.ReadBitFlag(FixedBirthdaySeen) == 1,
                    "Original fixed root did not execute its real native76 seen writer before dialogue.");
                if (!rtcCancelled)
                { CancelAndRetryFixedBirthday(live); return; }
                if ((rtcReceived || rtcSent) && !rtcGiftShown)
                { Capture("fixed-birthday-gift-dialogue"); rtcGiftShown = true; rtcGiftPresentationKind = rtcSent ? "dialogue-after-sending" : "dialogue-after-receipt"; }
                rtcDialogues++; Call("OnScenarioAdvance"); return;
            }
            if (ticket?.Kind == ScenarioTicketKind.Choice)
            {
                var choice = Array.Find(UnityEngine.Object.FindObjectsOfType<Button>(), value => value.name == "Scenario Choice 1" && value.IsInteractable());
                if (choice != null) TryClick(choice);
            }
            if (ticket?.Kind == ScenarioTicketKind.Touch && !ReferenceEquals(ticket, Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction")?.Host.ResultTicket))
                ScenarioTouchUiDriver.TryPressBody(Get<UnityScenarioTouchSink>("touchPresentation"));
        }

        private static void CancelAndRetryFixedBirthday(LovePlusPersistentSession live)
        {
            Capture("fixed-birthday-before-checkpoint-cancel");
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            var checkpoint = InMemoryCheckpoint(live);
            Require(checkpoint != null, "Fixed birthday started without its rollback checkpoint.");
            Call("StopOriginalScenario", false);
            var boundary = LovePlusSaveCodec.Restore(checkpoint);
            Require(!live.HasScheduledEventCheckpoint && live.ScenarioState.ReadBitFlag(FixedBirthdaySeen) == 0 &&
                JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()) == JsonConvert.SerializeObject(boundary.ScenarioState.CaptureSnapshot()) &&
                JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression) ==
                    JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(boundary.Progression, boundary.ScenarioState, 1, DateTimeOffset.UnixEpoch).progression) &&
                JsonConvert.SerializeObject(live.StoryMode.LoverCurrentDay.CaptureSnapshot()) == JsonConvert.SerializeObject(boundary.StoryMode.LoverCurrentDay.CaptureSnapshot()),
                "Fixed birthday checkpoint cancellation leaked seen, plan, clock, reward, relationship or RNG.");
            VerifySeasonalDiaryCancelled(live, boundary);
            store.Save(live.SlotName, checkpoint); Require(live.TryLoad(), "Fixed birthday checkpoint failed disk reload.");
            VerifySeasonalDiaryRetried(live);
            Call("RecreateStoryModeSession"); rtcCancelled = true; rtcObserved = null;
            rtcFixedNativeSelection = rtcFixedStatusWriter = rtcReceived = rtcSent = rtcSelectionRead = false;
            rtcItem = rtcReceipt = 0;
            Call("StartOrContinueStory", true, true);
        }

        private static bool TryFinishFixedBirthday(LovePlusPersistentSession live, GameObject home)
        {
            if (home == null || !home.activeInHierarchy || live.HasScheduledEventCheckpoint || !seasonalDiaryEnded) return false;
            Require(rtcCancelled && rtcSeasonalPlanCancelled && rtcDialogues > 0 && rtcFixedPreludes.All(value => value.completed) &&
                rtcFixedSeenWriters.Any(line => line.StartsWith("initial:")) && rtcFixedSeenWriters.Any(line => line.StartsWith("retry:")) &&
                live.ScenarioState.ReadBitFlag(FixedBirthdaySeen) == 1 && live.ScenarioState.ReadBitFlag(FixedBirthdayMainFlag) == 0,
                "Fixed birthday omitted actual seen writer/rollback/retry, or fabricated the main completion flag.");
            VerifySeasonalDiaryCompleted(live);
            Call("SaveFromUi");
            Require(live.TryLoad(), "Fixed birthday completion did not reload from disk.");
            VerifySeasonalDiaryReloaded(live);
            Require(live.ScenarioState.ReadBitFlag(FixedBirthdaySeen) == 1 && live.ScenarioState.ReadBitFlag(FixedBirthdayMainFlag) == 0,
                "Fixed birthday real seen/main-completion values changed during disk reload.");
            var inventory = live.Progression.LoverMode.Inventory;
            if (FixedBirthdayReceives == 1)
            {
                var received = new LovePlusLoverReceivedGiftState(live.ScenarioState);
                Require(rtcFixedNativeSelection && rtcFixedStatusWriter && rtcReceived && !rtcSent &&
                    inventory.ReadDateAccessoryOwnership((int)rtcItem) && received.ReadStatus((int)rtcItem) == FixedBirthdayReceiptStatus &&
                    received.ReadReceipt((int)rtcItem) == rtcReceipt && rtcReceipt != 0 &&
                    received.FirstBirthdayGift == (rtcFixedBirthday == 4 ? rtcItem : 255u) &&
                    live.ScenarioState.ReadBitFlag(0x0400060bu) == 1,
                    "F4/F6 lost real kind1/kind4 receipt/status or wrote an invented first-birthday record.");
            }
            else if (rtcFixedBirthday == 5)
            {
                Require(rtcChristmasPurchaseCompleted && rtcSelectorCaptured && rtcSelectionRead && !rtcReceived && rtcSent && rtcFixedStatusWriter &&
                    (rtcCancelGift ? rtcSelectorCancelled : rtcGiftConfirmed),
                    "F5 bypassed its original purchase, selector or cancel513/send branch.");
                if (rtcCancelGift)
                    Require(inventory.owned[rtcChristmasPresent] && inventory.GetStatus((uint)rtcChristmasPresent) == 1 &&
                        rtcChristmasPresent != 464 && rtcFixedPurchasedRecord == FixedBirthdayPurchasedRecord(inventory) &&
                        inventory.purchaseRecord.Skip(464 * 3).Take(3).All(value => value == 0),
                        "F5 cancel changed the separately purchased record or invented a purchase of the default464 gift.");
                Require(!inventory.owned[FixedBirthdaySentItem] && inventory.GetStatus((uint)FixedBirthdaySentItem) == 10 &&
                    inventory.TryReadSecondaryOwned(FixedBirthdaySentItem, out var given) && given &&
                    inventory.TryReadGivenDate(FixedBirthdaySentItem, out var date) && date?.Date == rtcClock.Date &&
                    live.ScenarioState.ReadBitFlag(0x0400060au) == 1, "F5 send lost its chosen/default464 item, status10, given date or original flag.");
                var history = new LovePlusLoverGiftHistory(live.ScenarioState);
                Require(history.TryReadFirstGift(out var first) && first == FixedBirthdaySentItem &&
                    history.TryRead(0, out var giftClock) && giftClock.year == rtcClock.Year && giftClock.month == rtcClock.Month &&
                    giftClock.day == rtcClock.Day && giftClock.hour == rtcClock.Hour &&
                    history.TryRead(1, out var previousGiftClock) && previousGiftClock.year == 0 && previousGiftClock.month == 0 && previousGiftClock.day == 0,
                    "F5 lost its actual first gift/complete clock or duplicated the FIFO entry across retry.");
            }
            else Require(!rtcReceived && !rtcSent && !rtcFixedNativeSelection && !rtcFixedStatusWriter &&
                HomeArchiveRewardsFingerprint(live) == seasonalDiaryRewardsBefore,
                "A birthday preview fabricated a send/receipt or altered gift ownership/history.");
            var completed = live.StoryMode.LoverCurrentDay.Plan.Record(FixedBirthdaySlot);
            Require(completed.EventProcessed != 0 && completed.Event?.Token == rtcToken && completed.Event.Subtype == FixedBirthdaySubtype,
                "Fixed birthday lost its actual completed plan descriptor.");
            Call("RecreateStoryModeSession");
            Require(!Get<LovePlusStoryModeSession>("storyModeSession").TryBeginDueLoverAction(rtcClock,
                (_, __, ___, ____) => throw new Exception("Completed fixed slot was rerolled."), out _, out _),
                "Completed fixed birthday repeated after disk reload.");
            VerifyFixedBirthdaySeenBlocksOriginalSelection(live);
            rtcReturned = true; Capture("fixed-birthday-returned-and-reloaded"); Finish(); return true;
        }

        private static void VerifyFixedBirthdaySeenBlocksOriginalSelection(LovePlusPersistentSession live)
        {
            // Private copy, same actual full fixed resolver as ShowLoverSchedule.
            // This proves seen blocking separately from a processed plan slot;
            // competing roots remain legal outputs and are reported verbatim.
            var before = OrdinaryArchiveFingerprint(live);
            var state = ScenarioGameState.FromSnapshot(live.ScenarioState.CaptureSnapshot());
            var calendar = new LovePlusLoverCalendar(live.StoryMode.Profile, live.Progression.ProfileConfessionDate, rtcGirl);
            var weather = LovePlusLoverWeatherResolver.TryApply(state, rtcClock, calendar.ForcedSunny(rtcClock));
            var input = new LovePlusLoverDreamProgressionInput(live.Progression, rtcClock,
                bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true, scenarioState: state,
                playerProfile: live.StoryMode.Profile, weatherAvailable: weather, currentDay: live.StoryMode.LoverCurrentDay, calendarEnabled: true)
            { NativeClockTime = live.StoryMode.LoverCurrentDay.ObservedAt, IsFriendContext = false, IgnoreFixedStudySessionCapacity = true };
            var selected = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources()).ResolveForced(
                rtcClock, new LovePlusLoverDreamConditionContext(state, input).Evaluate, null,
                count => (int)state.NextRandom((uint)count), state.ReadBitFlag);
            File.WriteAllText(Path.Combine(output, "fixed-birthday-repeat-selection.json"), JsonConvert.SerializeObject(new
            { priorToken = rtcToken.ToString("x16"), selected = selected == null ? null : new { selected.Type, selected.Subtype, token = selected.Token.ToString("x16"), selected.Date } }, Formatting.Indented));
            Require(selected?.Token != rtcToken && OrdinaryArchiveFingerprint(live) == before,
                "Original seen predicate repeated the completed fixed root or the private check changed live owners.");
        }
    }
}
