using System;
using System.IO;
using Newtonsoft.Json;
using UnityEditor;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testRetrospect, testRetrospectReturn, retrospectReturnedTitleVerified;
        private static readonly DateTime retrospectFixtureClock = new DateTime(2026, 10, 31, 10, 0, 0);
        private static int retrospectSelectionStep, retrospectSwitchPhase;
        private static string retrospectEntrySource;
        private static object RetrospectReport => new { testRetrospect, testRetrospectReturn, retrospectSelectionStep, retrospectSwitchPhase, retrospectEndingLines, retrospectGameOverCommands };

        private static LovePlusRetrospectOwnerSnapshot retrospectNormalOwner;
        private static ScenarioRuntime retrospectEndingRuntime;
        private static ScenarioAsyncTicket retrospectLastDialogue;
        private static int retrospectEndingLines, retrospectGameOverCommands;
        private static double retrospectNextAdvance;
        private static DateTime retrospectMailPrevious, retrospectReturnClock;

        public static void RunRetrospectFromCommandLine()
        {
            testRetrospectReturn = false; retrospectSelectionStep = retrospectSwitchPhase = 0; retrospectEntrySource = null;
            Run(false, false, false, true);
        }
        public static void RunRetrospectReturnFromCommandLine()
        {
            RunRetrospectFromCommandLine();
            testRetrospectReturn = true;
            retrospectReturnedTitleVerified = false;
            retrospectEndingRuntime = null; retrospectLastDialogue = null;
            retrospectEndingLines = retrospectGameOverCommands = 0;
            retrospectNextAdvance = 0;
        }

        private static void TickRetrospectFileSelect()
        {
            if (Get<bool>("titleLoading") || Get<float>("saveSlotTransition") < 1f ||
                Get<LovePlusFileSelectNativeUi>("saveSelectNativeUi").Busy || EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = EditorApplication.timeSinceStartup + .15;
            var panel = Get<GameObject>("saveSelectRoot");
            Require(panel?.activeInHierarchy == true, "Retrospect did not use the ordinary FileSelect page.");
            var button = Get<Button>("saveSelectModeButton");
            var ui = Get<LovePlusFileSelectNativeUi>("saveSelectNativeUi");
            var cards = Get<RectTransform[]>("saveSlotCards");
            if (retrospectEntrySource == null)
            {
                typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(host, (Func<DateTime>)(() => retrospectFixtureClock));
                retrospectEntrySource = File.ReadAllText(Path.Combine(output, "saves", Get<LovePlusPersistentSession>("persistentSession").SlotName + ".json"));
                Capture("file-mode-normal");
            }
            Require(File.ReadAllText(Path.Combine(output, "saves", Get<LovePlusPersistentSession>("persistentSession").SlotName + ".json")) == retrospectEntrySource,
                "Changing a FileSelect mode/slot wrote to the saved game before confirmation.");
            if (retrospectSelectionStep == 0 || retrospectSelectionStep == 3 || retrospectSelectionStep == 4)
            {
                if (TryClick(button)) retrospectSelectionStep++;
                return;
            }
            if (retrospectSelectionStep == 1)
            {
                Require(Get<bool>("selectedSaveRetrospect"), "Actual mode control did not select original byte1.");
                var card = cards[Get<int>("selectedSaveSlot")];
                var modeCaption = ui.ModeRoot.GetComponentsInChildren<Image>().Single(image => image.name == "Pic_D_Sel_Mtxt");
                Require(card.Find("Lover Portrait").GetComponent<Image>().sprite.name == "D_Select_Chr01" &&
                    modeCaption.sprite.name == "D_Select_mode_Txt02",
                    "FileSelect mode did not update the original heroine/mode mapping.");
                Capture("file-mode-retrospect");
                Call("ChangeSaveSlot", 1);
                retrospectSelectionStep++;
                return;
            }
            if (retrospectSelectionStep == 2)
            {
                Require(Get<bool>("selectedSaveRetrospect") && !button.gameObject.activeSelf,
                    "Carousel movement lost the selected mode or showed Lover mode icon on an empty slot.");
                Capture("file-mode-empty-slot");
                Call("ChangeSaveSlot", -1);
                retrospectSelectionStep++;
                return;
            }
            Require(Get<bool>("selectedSaveRetrospect"), "Restored original slot did not retain mode1.");
            if (TryClick(cards[Get<int>("selectedSaveSlot")].GetComponentInChildren<Button>()))
            { retrospectSelectionStep = 6; stage = 80; }
        }

        private static void TickRetrospect(LovePlusPersistentSession persistent)
        {
            if (stage == 82) { TickRetrospectEnding(persistent); return; }
            if (stage == 83) { TickRetrospectModeSwitch(persistent); return; }
            if (Get<Coroutine>("saveSlotLoadCoroutine") != null) return;
            stage = 81;
            Require(persistent.Progression.IsRetrospectActive && persistent.Progression.LoverMode.NativeMode == 3,
                "Actual Retrospect button did not enter the separate Friend owner.");
            Require(Get<GameObject>("loverHomeRoot")?.activeInHierarchy != true && !Get<GameObject>("saveSelectRoot").activeInHierarchy,
                "Retrospect entry overlays cover the Friend home.");
            Require(persistent.StoryMode.CurrentDaySchedule != null && persistent.Progression.Calendar.Day == 1,
                "Retrospect did not build the original first-day Friend schedule.");
            Require(persistent.Progression.FriendMode.Communications.Capacity == 40,
                "Actual entry retained the normal120 Mail bank.");
            Call("SaveFromUi");
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            Require(store.TryLoad(persistent.SlotName, out var document), "Manual save in Retrospect did not write its durable boundary.");
            var loaded = LovePlusSaveCodec.Restore(document);
            Require(loaded.Progression.IsRetrospectActive && loaded.Progression.Retrospect.inactive.story.lover_current_day != null,
                "Retrospect save lost the independent normal Lover day.");
            Capture("retrospect-friend-home");
            if (!testRetrospectReturn)
            {
                //Explicit QA markers distinguish the two real Player banks.
                new LovePlusPlayerAbilityState(persistent.ScenarioState).Set(0, 71);
                persistent.Progression.LoverMode.Wallet.balance = 27;
                Require((bool)Call("TrySaveStoryBoundary", "retrospect-switch-save", true), "Mode-switch save failed.");
                Call("ShowSaveSelect"); stage = 83; retrospectSwitchPhase = 1;
                return;
            }
            BeginRetrospectEndingFixture(persistent, loaded.Progression.Retrospect.inactive);
        }

        private static void TickRetrospectModeSwitch(LovePlusPersistentSession persistent)
        {
            if (Get<Coroutine>("saveSlotLoadCoroutine") != null || Get<bool>("titleLoading") ||
                Get<float>("saveSlotTransition") < 1f || Get<LovePlusFileSelectNativeUi>("saveSelectNativeUi").Busy ||
                EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = EditorApplication.timeSinceStartup + .15;
            var panel = Get<GameObject>("saveSelectRoot");
            if (retrospectSwitchPhase == 1 || retrospectSwitchPhase == 4)
            {
                Require(panel.activeInHierarchy, "Actual FileSelect was lost while switching mode banks.");
                Capture("mode-switch-select-" + retrospectSwitchPhase);
                var cards = Get<RectTransform[]>("saveSlotCards");
                if (TryClick(cards[Get<int>("selectedSaveSlot")].GetComponentInChildren<Button>()))
                    retrospectSwitchPhase++;
                return;
            }
            if (retrospectSwitchPhase == 2)
            {
                Require(!persistent.Progression.IsRetrospectActive && persistent.Progression.LoverMode.IsActive &&
                    persistent.Progression.LoverMode.NativeMode == 2, "Normal bank did not restore mode2 Lover context.");
                if (persistent.HasScheduledEventCheckpoint || Get<GameObject>("loverHomeRoot")?.activeInHierarchy != true)
                { nextInput = 0; TickActivities(persistent, Get<GameObject>("loverHomeRoot")); return; }
                Require(new LovePlusPlayerAbilityState(persistent.ScenarioState).Get(0) != 71 &&
                    persistent.Progression.LoverMode.Wallet.balance != 27,
                    "Normal Home used replay Player ability/wallet.");
                Capture("normal-home-mode3");
                Require((bool)Call("TrySaveStoryBoundary", "retrospect-normal-switch-save", true), "Normal mode-switch save failed.");
                Call("ShowSaveSelect"); retrospectSwitchPhase = 3;
                return;
            }
            if (retrospectSwitchPhase == 3)
            {
                Require(panel.activeInHierarchy && !Get<bool>("selectedSaveRetrospect"), "New FileSelect did not reset its transient selection.");
                if (TryClick(Get<Button>("saveSelectModeButton"))) retrospectSwitchPhase++;
                return;
            }
            Require(persistent.Progression.IsRetrospectActive && !persistent.Progression.LoverMode.IsActive &&
                persistent.Progression.Calendar.Day == 1 && new LovePlusPlayerAbilityState(persistent.ScenarioState).Get(0) == 71 &&
                persistent.Progression.LoverMode.Wallet.balance == 27,
                "Actual FileSelect resumed replay by resetting or borrowing normal owners.");
            Require(new LovePlusRetrospectProgress(persistent.ScenarioState).TryRead(out var active, out var count) && active == 1 && count == 1,
                "Switching through normal Home repeated the replay reset/counter.");
            Call("SaveFromUi");
            var stored = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(output, "saves")), persistent.SlotName);
            Require(stored.TryLoad() && stored.Progression.IsRetrospectActive && stored.Progression.LoverMode.Wallet.balance == 27,
                "Resumed FileSelect bank did not survive the formal store.");
            Capture("resumed-replay"); retrospectSwitchPhase = 6; Finish();
        }

        private static void BeginRetrospectEndingFixture(LovePlusPersistentSession persistent,
            LovePlusRetrospectOwnerSnapshot preservedNormal)
        {
            retrospectNormalOwner = preservedNormal;
            Require(preservedNormal.friend_mode.pending_mail.Length == 0 && preservedNormal.friend_mode.mail.Length == 0,
                "This return fixture requires an empty normal pending queue/inbox; it must not ignore delivered-mail changes.");
            retrospectMailPrevious = ReadRetrospectMailClock(persistent.ScenarioState);
            retrospectReturnClock = DateTime.Parse(preservedNormal.story.lover_current_day.observed_at,
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind);
            Require(retrospectReturnClock >= retrospectMailPrevious,
                "Retrospect fixture's normal observed clock precedes its last Mail poll.");
            // Pin the already observed hardware instant so repeated Home polls
            //have zero additional elapsed time. The alternate100-day script
            //calendar is independent. This still verifies the exact first-poll
            //elapsed remainder rather than deleting that field from equality.
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private).SetValue(host,
                (Func<DateTime>)(() => retrospectReturnClock));
            File.WriteAllText(Path.Combine(output, "retrospect-preserved-normal.json"), JsonConvert.SerializeObject(new
            {
                owner = retrospectNormalOwner, previousMailClock = retrospectMailPrevious,
                returnClock = retrospectReturnClock
            }, Formatting.Indented));
            Call("StopOriginalScenario", true);
            // Explicit ending-boundary fixture, not a simulated100-day campaign.
            // Only the alternate replay calendar/scheduler move to the original
            // p010/0 boundary. No native301 result or completed state is written.
            while (persistent.Progression.Calendar.Day <= 100)
                LovePlusFriendModeDayKindResolver.AdvanceDay(persistent.Progression.Calendar, persistent.ScenarioState, true);
            Require(LovePlusFriendModeNativeRules.IsNoConfessionEndingForProgression(persistent.Progression, persistent.ScenarioState),
                "Ending fixture does not satisfy the original day owner boundary.");
            LovePlusFriendTimeFlags.SetClock(persistent.ScenarioState, persistent.Progression.Calendar.Day,
                LovePlusFriendTimeFlags.HourForOwnerSlot(0));
            var endingStory = new LovePlusStoryModeState(persistent.StoryMode.Profile);
            endingStory.BeginOpening(); endingStory.CompleteOpening();
            endingStory.BeginDayBoundaryEvent(LovePlusFriendModeNativeRules.NoConfessionEndingEvent());
            var fixture = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState,
                checked(persistent.Revision + 1), DateTimeOffset.UtcNow, endingStory);
            new LovePlusJsonSaveStore(Path.Combine(output, "saves")).Save(persistent.SlotName, fixture);
            Require(persistent.TryLoad() && persistent.Progression.FriendMode.IsActive &&
                persistent.StoryMode.Phase == LovePlusStoryModePhase.ExecutingScenario,
                "Original ending boundary fixture did not reload as a pending active Friend event.");
            File.WriteAllText(Path.Combine(output, "retrospect-ending-fixture.json"), JsonConvert.SerializeObject(new
            {
                scope = "Actual Home entry followed by explicit day100 ending-boundary fixture; original p010/0 VM must execute301 and END. Not a100-day natural playthrough.",
                fixture.progression.calendar,
                pending = fixture.story_mode.pending_followup_event
            }, Formatting.Indented));
            Call("StartOrContinueStory", true, true);
            stage = 82;
        }

        private static DateTime ReadRetrospectMailClock(ScenarioGameState state)
        {
            Require(state.ReadNativeValue(0x4c4d0400u) == 1, "Retrospect fixture has no original Mail host clock.");
            return new DateTime((long)(state.ReadNativeValue(0x4c4d0401u) |
                (ulong)state.ReadNativeValue(0x4c4d0402u) << 32), DateTimeKind.Unspecified);
        }

        private static void TickRetrospectEnding(LovePlusPersistentSession persistent)
        {
            if (!persistent.Progression.IsRetrospectActive)
            {
                if (!retrospectReturnedTitleVerified)
                {
                    if (Get<bool>("titleLoading") || Get<GameObject>("titleRoot")?.activeInHierarchy != true) return;
                    Require(retrospectEndingRuntime != null && retrospectEndingRuntime.Status == ScenarioRuntimeStatus.Completed &&
                        retrospectGameOverCommands == 1 && retrospectEndingLines >= 13,
                        "Retrospect returned without original p010 dialogue, native301 and actual VM END.");
                    var titleStore = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
                    Require(titleStore.TryLoad(persistent.SlotName, out var titleSave), "Retrospect return did not save before returning to Title.");
                    Require(titleSave.story_session_recovery?.Unfinished != true,
                        "Retrospect ending save-to-title did not clear the unfinished session marker.");
                    var titleRestored = LovePlusSaveCodec.Restore(titleSave);
                    Require(!titleRestored.Progression.IsRetrospectActive && titleRestored.Progression.LoverMode.IsActive &&
                        titleRestored.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                        "Return boundary at Title did not restore the saved normal Lover bank.");
                    Require(JsonConvert.SerializeObject(titleSave.progression.calendar) == JsonConvert.SerializeObject(retrospectNormalOwner.calendar),
                        "Ending replay save-to-title overwrote the preserved normal calendar.");
                    Require(JsonConvert.SerializeObject(titleRestored.Progression.LoverMode.Wallet) == JsonConvert.SerializeObject(retrospectNormalOwner.wallet),
                        "Ending replay save-to-title overwrote the preserved normal wallet.");
                    Require(JsonConvert.SerializeObject(titleSave.progression.friend_mode) == JsonConvert.SerializeObject(retrospectNormalOwner.friend_mode),
                        "Ending replay save-to-title altered the preserved normal Mail bank.");
                    var titleReplay = titleRestored.Progression.Retrospect.inactive;
                    Require(titleReplay.friend_mode.phase == (int)LovePlusFriendModePhase.Completed &&
                        titleReplay.friend_mode.raw_game_over_value == uint.MaxValue && titleReplay.calendar.day == 100 &&
                        titleRestored.Progression.FriendMode.Communications.Capacity == 120,
                        "Title return save lost the completed alternate owner or retained its40-slot Mail bank.");
                    Capture("retrospect-returned-title");
                    retrospectReturnedTitleVerified = true;
                    Call("ShowLoverHome");
                    return;
                }
                if (persistent.HasScheduledEventCheckpoint || persistent.StoryMode.Phase != LovePlusStoryModePhase.LoverHome ||
                    Get<GameObject>("loverHomeRoot")?.activeInHierarchy != true)
                {
                    //First RTM entry can dispatch an actual tutorial/room event.
                    //Drive it to END rather than treating publication as a visible Home.
                    TickActivities(persistent, Get<GameObject>("loverHomeRoot"));
                    return;
                }
                Call("SaveFromUi");
                Require(persistent.Progression.LoverMode.IsActive &&
                    persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                    Get<GameObject>("loverHomeRoot").activeInHierarchy,
                    "Actual ending host did not restore the visible Lover Home.");
                var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
                Require(store.TryLoad(persistent.SlotName, out var document), "Retrospect return did not save.");
                var restored = LovePlusSaveCodec.Restore(document);
                Require(!restored.Progression.IsRetrospectActive && restored.Progression.LoverMode.IsActive &&
                    restored.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                    "Return boundary did not survive disk reload.");
                var actualMailClock = ReadRetrospectMailClock(restored.ScenarioState);
                File.WriteAllText(Path.Combine(output, "retrospect-return-owner-comparison.json"), JsonConvert.SerializeObject(new
                {
                    previousMailClock = retrospectMailPrevious, returnClock = retrospectReturnClock, actualMailClock,
                    expectedCalendar = retrospectNormalOwner.calendar, actualCalendar = document.progression.calendar,
                    expectedWallet = retrospectNormalOwner.wallet, actualWallet = restored.Progression.LoverMode.Wallet,
                    titleReturnMail = retrospectNormalOwner.friend_mode, resumedHomeMail = document.progression.friend_mode
                }, Formatting.Indented));
                Require(actualMailClock == retrospectReturnClock,
                    "Returned Home did not poll the actual normal Mail host at the supplied hardware clock.");
                Require(JsonConvert.SerializeObject(document.progression.calendar) == JsonConvert.SerializeObject(retrospectNormalOwner.calendar),
                    "Ending replay overwrote the preserved normal calendar.");
                Require(JsonConvert.SerializeObject(restored.Progression.LoverMode.Wallet) == JsonConvert.SerializeObject(retrospectNormalOwner.wallet),
                    "Ending replay overwrote the preserved normal wallet.");
                Require(!document.progression.friend_mode.retrospect_mail_bank &&
                    document.progression.friend_mode.mail.All(entry => entry.native_realtime_receipt == true),
                    "Resumed Lover Home contained non-realtime replay mail.");
                var replay = restored.Progression.Retrospect.inactive;
                Require(replay.friend_mode.phase == (int)LovePlusFriendModePhase.Completed &&
                    replay.friend_mode.raw_game_over_value == uint.MaxValue && replay.calendar.day == 100 &&
                    restored.Progression.FriendMode.Communications.Capacity == 120,
                    "Return lost the completed alternate owner or retained its40-slot Mail bank.");
                Capture("retrospect-returned-lover-home");
                File.WriteAllText(Path.Combine(output, "retrospect-return-report.json"), JsonConvert.SerializeObject(new
                {
                    passed = true,
                    scope = "Actual entry button/save/reload; explicit ending-boundary fixture; actual p010/0 dialogue and301/END; production return host and preserved normal owners on disk. No100-day natural campaign claim.",
                    dialogueLines = retrospectEndingLines, native301 = retrospectGameOverCommands,
                    vmStatus = retrospectEndingRuntime.Status.ToString(), returnRevision = document.revision,
                    normalCalendar = document.progression.calendar, replayCalendar = replay.calendar
                }, Formatting.Indented));
                Finish(); return;
            }
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (runtime == null) return;
            if (retrospectEndingRuntime == null)
            {
                retrospectEndingRuntime = runtime;
                runtime.RejectGenericPortableCommands = true;
                runtime.NativeCommandExecuted += (context, result) =>
                { if (context.Operation.function_id == 301) retrospectGameOverCommands++; };
            }
            Require(ReferenceEquals(runtime, retrospectEndingRuntime), "Ending unexpectedly replaced its original VM.");
            Require(runtime.Status != ScenarioRuntimeStatus.Faulted, "Original ending VM failed: " + runtime.Error);
            if (EditorApplication.timeSinceStartup < retrospectNextAdvance) return;
            retrospectNextAdvance = EditorApplication.timeSinceStartup + .25;
            if (runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
            {
                if (!ReferenceEquals(retrospectLastDialogue, runtime.PendingTicket))
                {
                    retrospectLastDialogue = runtime.PendingTicket;
                    retrospectEndingLines++;
                    if (retrospectEndingLines == 1 || retrospectEndingLines == 8)
                        Capture("retrospect-ending-dialogue-" + retrospectEndingLines);
                }
                Call("OnScenarioAdvance");
            }
            else if (runtime.Status == ScenarioRuntimeStatus.Completed) Call("OnScenarioAdvance");
        }
    }
}
