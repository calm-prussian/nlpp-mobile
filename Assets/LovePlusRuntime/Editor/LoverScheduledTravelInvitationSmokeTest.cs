using System;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.IO;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverScheduledTravelInvitationSmokeTest
    {
        public static void RunRegressionFromCommandLine()
        {
            RunFromCommandLine();
            LoverTravelRescheduleSmokeTest.RunFromCommandLine();
            LoverInvitationSmokeTest.RunFromCommandLine();
            LoverAppointmentDraftPredicateSmokeTest.RunFromCommandLine();
            LoverExtraDateSmokeTest.RunFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            var checks = 0;
            for (var girl = 0; girl < 3; girl++)
            foreach (var cancel in new[] { false, true })
            {
                var clock = new DateTime(2026, 4, 1, 15, 0, 0);
                var state = new ScenarioGameState(); var progress = new LovePlusProgressionState();
                progress.LoverMode.CompleteConfession(girl, progress.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2026, 3, 20, LovePlusOriginalCalendarDateSeed.Id));
                progress.LoverMode.ApplyClockFeeling(240);
                var process = new LovePlusLoverScriptProcessState();
                var calendar = new LovePlusLoverCalendar(null, null, -1);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
                var printed = new List<DateTime>(); var shown = 0;
                using (var owner = new LovePlusLoverScheduledTravelInvitation(state, progress.LoverMode, clock, calendar, process))
                {
                    owner.Configure(commands, runtime, _ => shown++, printed.Add);
                    var wait = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 1, "actual scheduled Calendar predicate component");
                    commands.Register(1, _ => owner.PollPending() ? ScenarioCommandResult.Suspended(wait) : ScenarioCommandResult.Completed(), replace: true);
                    state.WriteGlobal(1, 77);
                    var random = state.CaptureRandomState();
                    var steps = new List<ScenarioOperation> { LoverDateScriptSmokeTest.Call(122, 3), LoverDateScriptSmokeTest.Call(1) };
                    // The cancellation primitive is tested without inventing a
                    // normal061 cancel path or committing an unselected draft.
                    if (!cancel) steps.Add(LoverDateScriptSmokeTest.Call(119));
                    Need(Start(runtime, steps.ToArray()) == ScenarioRuntimeStatus.Suspended && shown == 1 &&
                        owner.MeetingAccepted && owner.PendingTicket != null && state.ReadGlobal(1) == 77 &&
                        !progress.LoverMode.Appointments.Record(3).IsActive && printed.Count == 0,
                        "Calendar launch did not preserve arity/async selection/publication boundary."); checks++;
                    var ticket = owner.PendingTicket;
                    var date = Enumerable.Range(1, 55).Select(i => clock.AddDays(i).Date).First(d => calendar.TravelPermittedBands(clock, d) != 0);
                    if (cancel) owner.CancelSelection(); else owner.SelectDate(date);
                    Need(owner.PendingTicket == ticket && state.ReadGlobal(1) == 77 && printed.Count == 0,
                        "Calendar input published native1 completion before its poll."); checks++;
                    Need(!owner.PollPending() && owner.PendingTicket == null && state.ReadGlobal(1) == (cancel ? 1u : 0u) &&
                        printed.SequenceEqual(new[] { cancel ? new DateTime(1900, 1, 1) : date.AddHours(8) }),
                        "Calendar completion/cancellation did not retire then publish actual draft month/day."); checks++;
                    Need(!owner.PollPending() && printed.Count == 1 && runtime.Resume(wait, 0) == ScenarioRuntimeStatus.Completed,
                        "Calendar repeated publication or could not resume its actual VM."); checks++;
                    var record = progress.LoverMode.Appointments.Record(3);
                    Need(cancel ? !record.IsActive : record.IsActive && record.Date == date.AddHours(8) && record.Flags == 0,
                        "Initial Calendar used a telephone/copy/girl flag or committed cancellation."); checks++;
                    var copy = LovePlusLoverAppointmentState.Restore(JsonConvert.DeserializeObject<LovePlusLoverAppointmentSnapshot>(
                        JsonConvert.SerializeObject(progress.LoverMode.Appointments.CaptureSnapshot())));
                    Need(copy.Record(3).Date == record.Date && random.SequenceEqual(state.CaptureRandomState()),
                        "High-feeling initial Calendar changed RNG or lost the appointment on JSON readback."); checks++;
                    owner.Dispose();
                    try { owner.PollPending(); throw new Exception("Retired Calendar callback remained active."); }
                    catch (InvalidOperationException) { checks++; }
                }
            }
            checks += VerifyActual119EmptyAndSelected();
            Debug.Log("LOVEPLUS_SCHEDULED_TRAVEL_CALENDAR_OK checks=" + checks + " three-girl/shared-owner/launch/wait/select/cancel-primitive/commit/08:00/JSON/stale; component, not natural061 cancel or full trip");
        }
        private static int VerifyActual119EmptyAndSelected()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/scheduled_travel_calendar_native.json"));
            var count = 0;
            foreach (var row in proof["cancel_and_empty_commit"]["commit"])
            {
                var snapshot = new LovePlusLoverAppointmentState().CaptureSnapshot();
                snapshot.records[3].status = (byte)row["previous_status"];
                if (snapshot.records[3].status != 0)
                { snapshot.records[3].date = new DateTime(2026, 4, 18, 8, 0, 0).ToString("O"); snapshot.records[3].native_empty_date_known = false; }
                var owner = LovePlusLoverAppointmentState.Restore(snapshot);
                owner.BeginDraft(3);
                var hex = (string)row["draft_date_hex"];
                var bytes = Enumerable.Range(0, 8).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
                var expected = new DateTime(2000, 1, 1).AddMilliseconds(BitConverter.ToInt64(bytes, 0));
                if ((bool)row["selected"]) owner.SelectDate(expected);
                owner.CommitDraft(false);
                var record = owner.Record(3);
                Need(record.Date == expected && record.Status == (byte)row["saved_status"] && record.Spot == -1 && record.Flags == 0,
                    "Actual119 copies a known reset date; it must not invent a validity gate.");
                var restored = LovePlusLoverAppointmentState.Restore(JsonConvert.DeserializeObject<LovePlusLoverAppointmentSnapshot>(
                    JsonConvert.SerializeObject(owner.CaptureSnapshot())));
                Need(restored.Record(3).Date == expected, "Known native119 sentinel was lost on occupied-record restore.");
                count += 2;
            }
            return count;
        }
        private static ScenarioRuntimeStatus Start(ScenarioRuntime runtime, ScenarioOperation[] steps)
        {
            var zero = new ScenarioExpression { kind = "constant", value = 0 };
            return runtime.Start(new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = steps,
                    state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "return", value = zero } } } });
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
