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
        private static bool testInitialTravel, initialTravelWriter, initialTravelPlanCancelled, initialTravelRollback, initialTravelCommitted;
        private static int initialTravelPhase;
        private static ScenarioRuntime initialTravelObserved;
        private static readonly List<string> initialTravelRoots = new List<string>();
        private static readonly List<object> initialTravelCommands = new List<object>();
        private const string InitialTravelScope = "Fresh completed-relationship/tutorial fixture, Feeling240 and April1 clock. Actual unfiltered Home p060 qualification/1119/save, original fixed061 schedule selection, plan cancel/confirm, actual mandatory Calendar3 with no phone Cancel, whole-checkpoint abort/reload/stale callbacks, 119/slot3/08:00/save readback. No trip ticket, qualification, selected token, appointment, date result or RNG injection. Departure/full trip are separate continuation.";
        private static object InitialTravelReport => !testInitialTravel ? null : new
        { initialTravelPhase, initialTravelWriter, initialTravelPlanCancelled, initialTravelRollback, initialTravelCommitted,
            roots = initialTravelRoots, commands = initialTravelCommands, scope = InitialTravelScope };

        public static void RunInitialTravelFromCommandLine()
        {
            LovePlus.Scenario.Editor.LoverScheduledTravelInvitationSmokeTest.RunFromCommandLine();
            RunHomeRtc(false); testInitialTravel = true;
            rtcClock = new DateTime(2026, 4, 1, 15, 0, 0);
            initialTravelPhase = 0; initialTravelWriter = initialTravelPlanCancelled = initialTravelRollback = initialTravelCommitted = false;
            initialTravelObserved = null; initialTravelRoots.Clear(); initialTravelCommands.Clear();
        }
        private static void InitializeInitialTravel(LovePlusPersistentSession live)
        {
            if (!testInitialTravel) return;
            live.Progression.LoverMode.ApplyClockFeeling(240);
            Require(live.ScenarioState.ReadBitFlag(0x0400068f) == 0 && live.ScenarioState.ReadU8Flag(0x04000886) == 0 &&
                !live.Progression.LoverMode.Appointments.Record(3).IsActive,
                "Fresh initial-travel fixture already has qualification, a completed trip or an appointment.");
        }
        private static void TickInitialTravel(LovePlusPersistentSession live, GameObject home)
        {
            if (UnityEditor.EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = UnityEditor.EditorApplication.timeSinceStartup + .12;
            var scheduler = Get<LovePlusStoryModeSession>("storyModeSession");
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            Require(runtime?.Status != ScenarioRuntimeStatus.Faulted, "Initial travel VM failed: " + runtime?.Error);
            var token = scheduler.IsExecutingLoverHomeInterrupt || scheduler.IsExecutingLoverHomeSecondary ||
                scheduler.IsExecutingLoverAction || scheduler.IsExecutingLoverSleepEvent
                ? scheduler.CurrentExecutingEvent?.Token : null;
            if (runtime != null && !ReferenceEquals(runtime, initialTravelObserved))
            {
                initialTravelObserved = runtime;
                if (token.HasValue)
                {
                    initialTravelRoots.Add(token.Value.ToString("x16"));
                    if (token == 0x10003c0000000000UL) initialTravelWriter = true;
                }
                runtime.NativeCommandExecuted += (c, r) =>
                {
                    if (!ReferenceEquals(Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime, runtime)) return;
                    if (c.Operation.function_id is not (1119 or 119 or 122)) return;
                    initialTravelCommands.Add(new { id = c.Operation.function_id, arguments = c.Arguments.ToArray(), r.ReturnValue });
                    if (c.Operation.function_id == 119) initialTravelCommitted = true;
                };
            }
            var atHome = home != null && home.activeInHierarchy;
            if (initialTravelPhase == 0 && atHome && !live.HasScheduledEventCheckpoint && live.ScenarioState.ReadBitFlag(0x0400068f) == 1)
            {
                Require(initialTravelWriter && live.ScenarioState.ReadBitFlag(0x04000696) == 0 &&
                    !live.Progression.LoverMode.Appointments.Record(3).IsActive && live.TryLoad(),
                    "Actual p060 producer did not finish and save eligibility before invitation.");
                Capture("initial-travel-qualified-reloaded"); initialTravelPhase = 1;
                Call("RecreateStoryModeSession"); Call("StartOrContinueStory", true, true); return;
            }
            if (initialTravelPhase == 1 && atHome)
            {
                if (ClickHomeButton("日程")) initialTravelPhase = 2;
                return;
            }
            if (initialTravelPhase == 2)
            {
                var panel = Get<GameObject>("loverScheduleRoot");
                Require(panel != null && panel.activeInHierarchy, "Initial trip schedule did not open.");
                var planning = Get<LovePlusLoverSchedulePlanningSession>("loverPlanningSession");
                if (planning == null) return; // Wait for the actual asynchronous directory preparation.
                File.WriteAllText(Path.Combine(output, "initial-travel-directory.json"), JsonConvert.SerializeObject(
                    planning.Candidates.Select((rows, slot) => new { slot, selected = planning.Selection(slot), rows }), Formatting.Indented));
                var expected = new[] { 0x14UL, 0x0bUL, 0x01UL }[rtcGirl] << 56 | 61UL << 40;
                var rows = planning.Candidates[2];
                Require(rows.Count == 1 && planning.Selection(2).Category == 29 && rows[0].Event?.Type == 3 &&
                    rows[0].Event.Subtype == 48 && rows[0].Event.Token == expected,
                    "The unfiltered15:00 directory did not select its original061 invitation.");
                Capture("initial-travel-actual-directory");
                if (!initialTravelPlanCancelled)
                {
                    var before = JsonConvert.SerializeObject(live.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot());
                    if (!TryClick(panel.transform.Find("Cancel").GetComponentInChildren<Button>())) return;
                    Require(before == JsonConvert.SerializeObject(live.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot()),
                        "Initial trip plan cancellation changed the live plan.");
                    initialTravelPlanCancelled = true; initialTravelPhase = 1; return;
                }
                if (TryClick(Get<Button>("loverPlanConfirm"))) initialTravelPhase = 3;
                return;
            }
            var calendarPanel = Get<GameObject>("scheduledTravelCalendarPanel");
            if (initialTravelPhase == 3 && calendarPanel != null && calendarPanel.activeInHierarchy)
            {
                var owner = Get<LovePlusLoverScheduledTravelInvitation>("scheduledTravelInvitation");
                Require(owner != null && owner.Owns(runtime) && owner.PendingTicket != null &&
                    runtime.Status == ScenarioRuntimeStatus.Suspended &&
                    !calendarPanel.GetComponentsInChildren<Text>().Any(t => t.text == "取消"),
                    "Ordinary Calendar3 lost its actual wait/owner or exposed the telephone Cancel UI.");
                Capture("initial-travel-calendar");
                var buttons = calendarPanel.GetComponentsInChildren<Button>();
                File.WriteAllText(Path.Combine(output, "initial-calendar-buttons.json"), JsonConvert.SerializeObject(new
                { rtcClock, owner.Clock, culture = System.Globalization.CultureInfo.CurrentCulture.Name,
                    buttons = buttons.Select(b => new { b.name, texts = b.GetComponentsInChildren<Text>().Select(t => t.text).ToArray() }) }, Formatting.Indented));
                var button = buttons.FirstOrDefault(b => b.transform.parent.name.StartsWith("Date ", StringComparison.Ordinal) &&
                    owner.BandsFor(DateTime.ParseExact(b.transform.parent.name.Substring(5), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)) != 0);
                if (button == null)
                {
                    var next = buttons.FirstOrDefault(b => b.transform.parent.name == "Next month" && b.IsInteractable());
                    Require(next != null, "Initial trip Calendar has no permitted date in the actual month range.");
                    TryClick(next); return;
                }
                var date = DateTime.ParseExact(button.transform.parent.name.Substring(5), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                Require(owner.BandsFor(date) != 0, "Visible initial trip date lost its actual Calendar permission.");
                if (!initialTravelRollback)
                {
                    var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
                    var checkpoint = store.Load(live.SlotName).scheduled_event_checkpoint;
                    Require(checkpoint != null, "Initial invitation has no actual checkpoint.");
                    Call("StopOriginalScenario", false);
                    var boundary = LovePlusSaveCodec.Restore(checkpoint);
                    Require(JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()) == JsonConvert.SerializeObject(boundary.ScenarioState.CaptureSnapshot()) &&
                        JsonConvert.SerializeObject(live.Progression.LoverMode.CaptureSnapshot()) == JsonConvert.SerializeObject(boundary.Progression.LoverMode.CaptureSnapshot()),
                        "Initial trip parent abort leaked qualification/appointment/RNG.");
                    var before = JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot());
                    button.onClick.Invoke();
                    Require(before == JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()) &&
                        Get<GameObject>("scheduledTravelCalendarPanel") == null,
                        "Old Calendar callback changed a retired event.");
                    store.Save(live.SlotName, checkpoint); Require(live.TryLoad(), "Initial trip checkpoint failed disk retry.");
                    initialTravelRollback = true; initialTravelObserved = null;
                    Call("RecreateStoryModeSession"); Call("StartOrContinueStory", true, true); return;
                }
                var confirmBtn = buttons.FirstOrDefault(b => b.name == "Confirm Date");
                TryClick(button);
                if (confirmBtn != null) TryClick(confirmBtn);
                return;
            }
            if (initialTravelPhase == 3 && atHome && !live.HasScheduledEventCheckpoint &&
                live.Progression.LoverMode.Appointments.Record(3).IsActive)
            {
                var record = live.Progression.LoverMode.Appointments.Record(3);
                Require(initialTravelCommitted && initialTravelRollback && record.Date?.Hour == 8 && record.Flags == 0 &&
                    live.ScenarioState.ReadU8Flag(0x04000885) == 1 && live.TryLoad() &&
                    live.Progression.LoverMode.Appointments.Record(3).Date == record.Date,
                    "Original061/119 did not save and restore the actual initial travel appointment.");
                initialTravelPhase = 4; Capture("initial-travel-appointment-reloaded"); Finish(); return;
            }
            if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
            else if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
            {
                var choice = Get<Canvas>("canvas").GetComponentsInChildren<Button>().FirstOrDefault(b => b.name == "Scenario Choice 1" && b.IsInteractable());
                if (choice != null) TryClick(choice);
            }
        }
    }
}
