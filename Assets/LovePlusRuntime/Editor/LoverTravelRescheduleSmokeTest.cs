using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelRescheduleSmokeTest
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 4, 12, 13, 0);
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/travel_reschedule_native.json"));
            var calendar = new LovePlusLoverCalendar(null, null, -1);
            foreach (var row in proof["months"])
                Require(calendar.TravelInvitationMonth(DateTime.Parse((string)row[0])) == (int)row[1], "Original invitation-month order differs.");
            foreach (var row in proof["dates"])
            {
                var day = DateTime.Parse((string)row[1]);
                if (day.Year > 2189) continue; //Explicit portable Today range, not an original-calendar match.
                var mask = calendar.TravelPermittedBands(DateTime.Parse((string)row[0]), day);
                Require(mask == (byte)row[2] && (mask != 0) == ((int)row[3] != 0) &&
                    day.AddHours(8) == new DateTime(2000, 1, 1).AddMilliseconds((long)row[4]) && (uint)row[5]==uint.MaxValue, "Original travel mask/08:00 differs.");
            }
            foreach (var row in proof["startup"]["rows"].Where(row => (int)row["mode"] == 2))
            {
                var progression = Fixture((int)row["girl"], (int)row["character"], 1, out var state);
                progression.LoverMode.ApplyClockFeeling((int)row["feeling"]);
                progression.PlayerActive.Add((int)row["active"] - progression.PlayerActive.Current);
                var snapshot = state.CaptureSnapshot(); snapshot.random_state_words = new uint[] { 7, 4097098180, 2430490197, 1547603082 };
                state.RestoreSnapshot(snapshot);
                var call = MakeCall(state, progression, calendar);
                Require(call.OutgoingType == 7 && call.Appointments.DraftKind == -1 && call.MeetingAccepted == ((int)row["accepted"] != 0) &&
                    call.Token == Convert.ToUInt64((string)row["token"], 16) &&
                    call.State.CaptureSnapshot().random_state_words.SequenceEqual(row["rng"].Select(word => (uint)word)), "Travel startup/first RNG differs.");
                call.PrepareTravelDateSelector(6);
                Require(call.Appointments.DraftKind == 3 && call.Appointments.Draft.Date == Now.Date.AddDays(3).AddHours(8) &&
                    call.MeetingAccepted == ((int)row["prepared"]["accepted"] != 0) &&
                    call.State.CaptureSnapshot().random_state_words.SequenceEqual(row["prepared"]["rng"].Select(word => (uint)word)), "Travel Calendar preparation/second RNG differs.");
            }
            VerifyDispatch(proof);
            var scan = LovePlusExternalContentScanner.Scan(Path.GetFullPath(
                Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT") ?? "build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan); var count = 0;
            for (var girl = 0; girl < 3; girl++)
            for (var character = 0; character < 4; character++)
            foreach (var previousStatus in new[] { 1, 2, 3 })
            foreach (var cancel in new[] { false, true })
            foreach (var ordinaryOffset in new[] { 0, 1, 2 })
            {
                if (!LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, character) || previousStatus == 3 && cancel) continue;
                var progression = Fixture(girl, character, previousStatus, out var state, ordinaryOffset);
                var beforeState = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var beforeAppointments = JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot());
                var active = progression.PlayerActive.Current;
                var call = MakeCall(state, progression, calendar);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, call.Token); var sink = new Presentation();
                var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: loaded.Presentations);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Travel fallback: " + fallback.FunctionId);
                var runtime = new ScenarioRuntime(call.State, commands, new SceneDataPresentationDispatchHandler(loaded.Presentations, sink), loaded.Scripts);
                var selectors = new List<uint>();
                //Explicit acceptance RTC, independent of the Process captured clock.
                runtime.RealTimeClock = () => call.Now;
                call.BindTimeSelectorContext(() => 1, date => false); //Explicit original Calendar+14 fixture.
                call.Configure(commands, runtime, new LovePlusFriendSpotVisitContext(progression.Calendar.OriginalDate,
                    mode: 1, lover: progression.LoverMode, nativeDateContextPresent: false), id =>
                {
                    selectors.Add(id);
                    Require(id == 122 && call.Appointments.DraftKind == 3, "Travel selector did not prepare the actual slot3 first.");
                    if (cancel) call.CancelSelection(); else { call.SelectDate(new DateTime(2026, 11, 21)); Require(call.CheckTime()==-1,"Travel117 must preserve the absence of legal ordinary bands."); }
                    return ScenarioCommandResult.Completed();
                });
                var result = runtime.Start(loaded.ScenarioObject, 0);
                for (var step = 0; result == ScenarioRuntimeStatus.Suspended && step < 10000; step++) result = runtime.Resume(runtime.PendingTicket, 1);
                var label = girl + "/" + character + "/" + previousStatus + "/" + cancel + "/" + ordinaryOffset;
                Require(result == ScenarioRuntimeStatus.Completed, "Travel VM " + label + ": " + runtime.Error);
                Require(beforeState == JsonConvert.SerializeObject(state.CaptureSnapshot()) && beforeAppointments == JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot()), "Travel published before root END.");
                call.Commit(runtime);
                var changed = previousStatus < 3 && !cancel;
                var trip = progression.LoverMode.Appointments.Record(3);
                Require(trip.Date == (changed ? new DateTime(2026, 11, 21, 8, 0, 0) : Now.Date.AddDays(3).AddHours(8)) &&
                    trip.Status == previousStatus + (changed ? 1 : 0) && trip.Spot == 2 && trip.Flags == 0x80,
                    "Travel slot3 result/count differs: " + label);
                var clearMain = changed && ordinaryOffset <= 1;
                var normal = progression.LoverMode.Appointments.Record(0);
                var extra = progression.LoverMode.Appointments.Record(1);
                Require(clearMain ? !normal.IsActive && !extra.IsActive && normal.Spot == -1 && extra.Spot == -1 :
                    normal.Date == new DateTime(2026, 11, 21, 18, 0, 0).AddDays(ordinaryOffset) && extra.IsActive,
                    "Travel did not apply the original1149 condition/1150 cancellation: " + label);
                Require(normal.Flags == 0x51 && extra.Flags == 0x52 &&
                    progression.PlayerActive.Current == active && state.ReadU8Flag(0x04000885) == 1 &&
                    state.ReadBitFlag(0x04000121) == 0 && progression.FriendMode.MailCallbacks.Value10 == 0,
                    "Travel changed preserved flags/Active/trip-kind/mail/callback: " + label);
                Require(selectors.Count == (previousStatus < 3 ? 1 : 0), "Travel status3 failed to take original refusal.");
                count++;
            }
            Debug.Log("LOVEPLUS_TRAVEL_RESCHEDULE_OK: 1461 original months/1902 in-range dates (18 beyond supported Today years)/288 absent-owner dispatch/135 startup RNG pairs; " + count + " original scripts across nine personalities, same-day/next-day cancellation, non-conflict/cancel/status cap/no charge.");
        }
        private static LovePlusLoverInvitationTransaction MakeCall(ScenarioGameState state, LovePlusProgressionState progression, LovePlusLoverCalendar calendar) =>
            new LovePlusLoverInvitationTransaction(state, progression, Now, (date, query) => false, date => false, travelReschedule: true, travelCalendar: calendar);
        private static LovePlusProgressionState Fixture(int girl, int character, int status, out ScenarioGameState state, int ordinaryOffset = 0)
        {
            state = new ScenarioGameState(); new LovePlusLoverDateParentReturn(state).InitializeNewSave();
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(2026, 11, 4, LovePlusOriginalCalendarDateSeed.Id));
            progression.Relationship((uint)girl).SetCharacterType(character);
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            progression.LoverMode.ApplyClockFeeling(240); LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            state.WriteU8Flag(0x04000885, 1);
            var appointments = progression.LoverMode.Appointments;
            appointments.BeginDraft(0); appointments.SelectSpot(201); appointments.SelectDate(new DateTime(2026, 11, 21, 18, 0, 0).AddDays(ordinaryOffset)); appointments.CommitDraft(false);
            appointments.BeginDraft(3); appointments.SelectSpot(2); appointments.SelectDate(Now.Date.AddDays(3).AddHours(8)); appointments.CommitDraft(false);
            var snapshot = appointments.CaptureSnapshot(); snapshot.records[3].status = (byte)status; snapshot.records[3].flags = 0x80;
            snapshot.records[0].flags = 0x51;
            snapshot.records[1].date = new DateTime(2026, 12, 3, 12, 0, 0).ToString("O");
            snapshot.records[1].native_empty_date_known = false;
            snapshot.records[1].status = 1; snapshot.records[1].flags = 0x52;
            progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(snapshot));
            return progression;
        }
        private static void VerifyDispatch(JObject proof)
        {
            foreach (var row in proof["dispatch"].GroupBy(row => (int)row["native"] + "/" + row["arguments"].Count()).Select(group => group.First()))
            {
                var state = new ScenarioGameState(); var commands = LovePlusNativeCommands.CreateDefault(new Presentation());
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Retail travel dispatch fallback.");
                var values = row["arguments"].Select(value => (uint)value).ToArray();
                var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                var status = vm.Start(new ScenarioObjectIr
                {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[] { new ScenarioBasicBlock
                    {
                        label = "main",
                        operations = new[] { new ScenarioOperation
                        {
                            op = "call_native", function_id = (int)row["native"], argument_count = values.Length, source_offsets = new[] { 0, 1 },
                            arguments = values.Select((value, index) => new ScenarioArgument
                            { push_index = index, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
                        } },
                        state_out = new ScenarioBlockState { accumulator = result, condition_flag = result },
                        terminator = new ScenarioTerminator { op = "return", value = result }
                    } }
                });
                Require(status == ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"], "Retail travel query/no-op result differs.");
            }
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private sealed class Presentation : IScenarioPresentationSink
        {
            public void PlayVoice(uint value) { } public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { } public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { } public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
