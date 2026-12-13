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
    public static class LoverExtraDateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/extra_date_native.json"));
            VerifyStartup(proof);
            VerifySelectorReturns();
            foreach (var row in proof["masks"])
            {
                var reads = new List<int>(); var owned = (uint)row[1];
                var mask = LovePlusLoverExtraDateRules.TicketMask((int)row[0], ticket =>
                { reads.Add(ticket); return (owned & (1u << ticket)) != 0; });
                Require(mask == (uint)row[2] && reads.SequenceEqual(Enumerable.Range(0, 30)), "Original ticket mask/read order differs.");
            }
            foreach (var row in proof["dates"])
            {
                var now = new DateTime(2026, (int)row[0], 15, 10, 20, 0);
                var day = now.Date.AddDays((int)row[2]); var busyHour = (int)row[3];
                var mask = LovePlusLoverExtraDateRules.PermittedBands(now, day, (int)row[1],
                    band => LovePlusLoverAppointmentTime.BandStartHours[band] == busyHour);
                var accepted = LovePlusLoverAppointmentRules.CheckDate(1, mask, day,
                    new LovePlusLoverAppointmentRecord(), 0, false, true, 0, 3, false,
                    _ => throw new InvalidOperationException("Extra-date acceptance unexpectedly consumed RNG."));
                Require(mask == (byte)row[4] && accepted == ((int)row[5] != 0) &&
                    DateTime.Parse((string)row[6]) == day.AddHours(18), "Original extra-date date/acceptance differs.");
            }
            foreach (var row in proof["times"])
                Require(LovePlusLoverExtraDateRules.CheckTime((int)row[0]) == (int)row[1], "Original extra-date time differs.");
            VerifyText(proof);
            var scan = LovePlusExternalContentScanner.Scan(Path.GetFullPath("build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var count = 0;
            foreach (var girl in new[] { 0, 1, 2 })
            foreach (var character in new[] { 0, 1, 2, 3 })
            foreach (var path in new[] { "holiday", "workday", "ticket-cancel", "date-cancel", "poor-active", "poor-ability", "low-feeling" })
            {
                if (!LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, character)) continue;
                var state = new ScenarioGameState();
                LovePlusSharedMapState.InitializeNewPlayer(state);
                LovePlusLoverSharedStock.InitializeNewPlayer(state);
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                var phoneRecord = new LovePlusLoverDateParentReturn(state); phoneRecord.InitializeNewSave();
                phoneRecord.ObserveFlags(uint.MaxValue, uint.MaxValue);
                var ability = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < 4; axis++) ability.Set(axis, path == "poor-ability" ? 0 : 252);
                var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                progression.Relationship((uint)girl).SetCharacterType(character);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling(path == "low-feeling" ? 0 : 240);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
                progression.PlayerActive.Add((path == "poor-active" ? 19 : 30) - progression.PlayerActive.Current);
                var stock = new LovePlusLoverSharedStock(state, progression.LoverMode.Inventory);
                stock.Acquire(2, 2, new DateTime(2012, 4, 9)); // Explicit owned all-season ticket fixture, not a shop journey.
                var ticketBefore = stock.ReadRecord(2, 2); var activeBefore = progression.PlayerActive.Current;
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var beforeAppointments = JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot());
                var call = new LovePlusLoverInvitationTransaction(state, progression,
                    new DateTime(2012, 4, 9, 18, 0, 0), (date, query) => false, date => false, extraDate: true);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, call.Token);
                var sink = new Presentation();
                ScenarioRuntime runtime = null;
                var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: loaded.Presentations,
                    createAllWaitTicket: () =>
                    {
                        if (call.HasOpenSelectorPresentation(898))
                            Require(call.PollSelectorPresentation(898, runtime), "898 completion did not publish the staged result.");
                        return null;
                    });
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Extra-date fallback: " + fallback.FunctionId);
                runtime = new ScenarioRuntime(call.State, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, sink), loaded.Scripts)
                {
                    // The real outgoing3 telephone has a Process+e5 RTM clock.
                    // The default native4 treats an absent Process as Skip.
                    LoverScriptProcess = new LovePlusLoverScriptProcessState(contextClockMode: 1)
                };
                LovePlusSharedFlagProcessOwners.BindState(runtime, 0, 0, null, counterPresent: false);
                var selections = new List<uint>();
                var selectedDate = new DateTime(2012, 4, path == "workday" ? 10 : 15);
                //Explicit acceptance RTC, independent of the Process captured clock.
                runtime.RealTimeClock = () => call.Now;
                call.BindTimeSelectorContext(() => 1, date => false); //Explicit original Calendar+14 fixture.
                call.Configure(commands, runtime, new LovePlusFriendSpotVisitContext(progression.Calendar.OriginalDate,
                    mode: 1, lover: progression.LoverMode, nativeDateContextPresent: false), id =>
                {
                    selections.Add(id);
                    if (id == 898)
                    {
                        var former = call.State.ReadGlobal(1);
                        var formerSpot = call.Appointments.Draft.Spot;
                        call.BeginSelectorPresentation(898, runtime);
                        call.SubmitExtraTicket(path == "ticket-cancel" ? (int?)null : 2, runtime);
                        Require(call.State.ReadGlobal(1) == former && call.Appointments.Draft.Spot == formerSpot,
                            "898 wrote the draft or global result before polling.");
                    }
                    else if (path == "date-cancel" && id == 122) call.CancelSelection();
                    else if (id == 122) call.SelectDate(selectedDate);
                    else if (id == 126) call.SelectTime(18, 0);
                    else if (id != 125) throw new InvalidOperationException("Unexpected extra-date selector: " + id);
                    return ScenarioCommandResult.Completed();
                });
                var status = runtime.Start(loaded.ScenarioObject, 0);
                for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 10000; step++)
                    status = runtime.Resume(runtime.PendingTicket, 1);
                var label = girl + "/" + character + "/" + path;
                Require(status == ScenarioRuntimeStatus.Completed, "Extra-date VM " + label + ": " + runtime.Error);
                Require(before == JsonConvert.SerializeObject(state.CaptureSnapshot()) &&
                    beforeAppointments == JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot()) &&
                    activeBefore == progression.PlayerActive.Current, "Uncommitted extra-date mutated live owners: " + label);
                call.Commit(runtime);
                var accepted = path == "holiday" || path == "workday" || path == "low-feeling";
                Require(progression.LoverMode.Appointments.Record(1).IsActive == accepted &&
                    !progression.LoverMode.Appointments.Record(0).IsActive && !progression.LoverMode.Appointments.Record(2).IsActive &&
                    progression.PlayerActive.Current == activeBefore - (accepted ? 20 : 0), "Extra-date appointment/cost differs: " + label);
                if (accepted)
                    Require(progression.LoverMode.Appointments.Record(1).Spot == 3 &&
                        progression.LoverMode.Appointments.Record(1).Date == selectedDate.AddHours(18) &&
                        state.ReadBitFlag(0x04000121) == 1 && selections.Contains(898) && selections.Contains(122),
                        "Extra-date date, ticket or reminder differs: " + label);
                Require(new LovePlusLoverSharedStock(state, progression.LoverMode.Inventory).ReadRecord(2, 2) == ticketBefore,
                    "Telephone consumed or rewrote the extra-date ticket: " + label);
                var native = proof["completion"].Single(row => (int)row["girl"] == girl && (bool)row["committed"] == accepted && (int)row["offset"] == 1);
                ulong flags = 0;
                for (var bit = 0; bit < 64; bit++)
                {
                    Require(phoneRecord.TryReadFlag(bit, out var value), "Extra-date telephone flag became unknown.");
                    if (value) flags |= 1UL << bit;
                }
                Require(flags == (ulong)native["flags"] && state.ReadBitFlag(0x04000121) == (uint)native["reminder"],
                    "Original extra-date completion flags differ: " + label);
                count++;
            }
            Debug.Log("LOVEPLUS_EXTRA_DATE_OK: " + count + " original scripts; 384 masks/4320 dates/24 hours/30 text owners, cancel/refuse/commit/cost/ticket preservation.");
            VerifyReschedule(scan, catalog, proof);
        }

        private static void VerifySelectorReturns()
        {
            var now = new DateTime(2012, 4, 9, 18, 0, 0);
            var live = new ScenarioGameState();
            LovePlusLoverSharedStock.InitializeNewPlayer(live);
            new LovePlusLoverDateParentReturn(live).InitializeNewSave();
            var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                now.Year, now.Month, now.Day, LovePlusOriginalCalendarDateSeed.Id));
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            progression.LoverMode.ApplyClockFeeling(240);
            progression.PlayerActive.Add(30 - progression.PlayerActive.Current);
            new LovePlusLoverSharedStock(live, progression.LoverMode.Inventory).Acquire(2, 2, now);
            var call = new LovePlusLoverInvitationTransaction(live, progression, now,
                (_, _) => false, _ => false, extraDate: true);
            var scriptWaits = 0;
            var commands = LovePlusNativeCommands.CreateDefault(new Presentation(), createAllWaitTicket: () =>
            {
                scriptWaits++;
                return null;
            });
            var vm = new ScenarioRuntime(call.State, commands);
            ScenarioAsyncTicket ticket = null;
            var suspend = false;
            var opens = 0;
            //Explicit acceptance RTC, independent of the Process captured clock.
            vm.RealTimeClock = () => call.Now;
            call.BindTimeSelectorContext(() => 1, date => false); //Explicit original Calendar+14 fixture.
            call.Configure(commands, vm, new LovePlusFriendSpotVisitContext(progression.Calendar.OriginalDate,
                mode: 1, lover: progression.LoverMode, nativeDateContextPresent: false), id =>
            {
                opens++;
                ticket = suspend ? new ScenarioAsyncTicket(ScenarioTicketKind.Platform, id) : null;
                return suspend ? ScenarioCommandResult.Suspended(ticket) : ScenarioCommandResult.Completed(999);
            });
            foreach (var native in new[] { 122, 124, 125, 126, 898 })
            foreach (var arguments in new[] { Array.Empty<uint>(), new[] { 1u }, new[] { 7u, 4u, 1u } })
            {
                suspend = false;
                Require(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(native, arguments)) == arguments.Length,
                    "Invitation selector returned its synchronous host value: " + native);
                suspend = true;
                var program = NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(native, arguments));
                var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
                program.blocks[0].state_out.accumulator = result;
                program.blocks[0].terminator.value = result;
                call.State.WriteGlobal(1, 0);
                Require(vm.Start(program) == ScenarioRuntimeStatus.Suspended && ReferenceEquals(vm.PendingTicket, ticket) &&
                    vm.RegisteredAsyncCommands.SequenceEqual(new[] { (uint)native }),
                    "Invitation selector lost its actual ticket or registration: " + native);
                call.CancelSelection();
                Require(vm.Resume(ticket, 999) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == arguments.Length &&
                    call.State.ReadGlobal(1) == 1 && vm.RegisteredAsyncCommands.Count == 0,
                    "Invitation selector conflated arity, cancellation and resume: " + native);
            }
            Require(opens == 30, "Invitation selector opened more than once per dispatch.");

            var scopedTimeWait = new ScenarioAsyncTicket(ScenarioTicketKind.AllPresentation);
            //Explicit acceptance RTC, independent of the Process captured clock.
            vm.RealTimeClock = () => call.Now;
            call.BindTimeSelectorContext(() => 1, date => false); //Explicit original Calendar+14 fixture.
            call.Configure(commands, vm, new LovePlusFriendSpotVisitContext(progression.Calendar.OriginalDate,
                mode: 1, lover: progression.LoverMode, nativeDateContextPresent: false),
                _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Platform)),
                () =>
                {
                    Require(vm.RegisteredAsyncCommands.SequenceEqual(new uint[] { 55, 126 }),
                        "Time selection waited before registering with earlier work.");
                    return scopedTimeWait;
                });
            Require(vm.Start(NativeAsyncRegistrationSmokeTest.Program(
                LoverDateScriptSmokeTest.Call(55, 0), LoverDateScriptSmokeTest.Call(126, 1),
                LoverDateScriptSmokeTest.Call(1))) == ScenarioRuntimeStatus.Suspended &&
                vm.PendingTicket == scopedTimeWait && scriptWaits == 0,
                "Time selection waited at the script's later cmdAllWait.");
            Require(vm.Resume(scopedTimeWait, 999) == ScenarioRuntimeStatus.Completed && scriptWaits == 1 &&
                vm.RegisteredAsyncCommands.Count == 0, "Time selection did not retire its own VM slice.");

            foreach (var last in new[] { 55, 50 })
            {
                var opensAtStart = opens;
                var activePage = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 126);
                ScenarioAsyncTicket retainedWait = null;
                //Explicit acceptance RTC, independent of the Process captured clock.
                vm.RealTimeClock = () => call.Now;
                call.BindTimeSelectorContext(() => 1, date => false); //Explicit original Calendar+14 fixture.
                call.Configure(commands, vm, new LovePlusFriendSpotVisitContext(progression.Calendar.OriginalDate,
                    mode: 1, lover: progression.LoverMode, nativeDateContextPresent: false),
                    _ => { opens++; return ScenarioCommandResult.Suspended(activePage); },
                    () =>
                    {
                        Require(vm.RegisteredAsyncCommands.Count == LovePlusNativeAsyncRegistration.Capacity &&
                            vm.RegisteredAsyncCommands.Last() == last && !vm.RegisteredAsyncCommands.Contains(126u),
                            "The saturated wait replaced a registered command with 126.");
                        if (!ScenarioRegisteredAllWait.TryCreate(vm.RegisteredAsyncCommands, null,
                            out retainedWait, vm.MotionTaskSelector))
                            retainedWait = new ScenarioAsyncTicket(ScenarioTicketKind.AllPresentation);
                        return retainedWait;
                    });
                var prefix = Enumerable.Range(0, LovePlusNativeAsyncRegistration.Capacity - 1)
                    .Select(_ => LoverDateScriptSmokeTest.Call(55, 0));
                var operations = prefix.Append(LoverDateScriptSmokeTest.Call(last, 532))
                    .Append(LoverDateScriptSmokeTest.Call(126, 7, 4, 1)).ToArray();
                var program = NativeAsyncRegistrationSmokeTest.Program(operations);
                var result = new ScenarioExpression
                {
                    kind = "operation_result", operation = "call_native",
                    source_offset = LovePlusNativeAsyncRegistration.Capacity
                };
                program.blocks[0].state_out.accumulator = result;
                program.blocks[0].terminator.value = result;
                Require(vm.Start(program) == ScenarioRuntimeStatus.Suspended,
                    "A saturated picker skipped its original wait.");
                if (last == 50)
                {
                    Require(vm.PendingTicket.MotionWaitKind == ScenarioMotionWaitKind.ModelTask && retainedWait == null &&
                        opens == opensAtStart, "Time selection opened before the earlier model wait.");
                    Require(vm.Resume(vm.PendingTicket) == ScenarioRuntimeStatus.Suspended,
                        "Time selection discarded the retained model registration.");
                }
                Require(opens == opensAtStart + 1 && retainedWait != null && vm.PendingTicket == retainedWait &&
                    vm.PendingTicket != activePage && (last == 50
                        ? retainedWait.MotionWaitKind == ScenarioMotionWaitKind.ModelTask
                        : retainedWait.Kind == ScenarioTicketKind.AllPresentation),
                    "The full list waited for the new page instead of its retained final entry.");
                Require(vm.Resume(retainedWait, 999) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 3,
                    "Saturated time selection did not retain the command arity.");
            }
            Debug.Log("LOVEPLUS_INVITATION_SELECTOR_ARITY_OK 30 VM calls, mixed and saturated time selection");
        }

        private static void VerifyReschedule(LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog, JObject proof)
        {
            foreach (var row in proof["reschedule_startup"])
            {
                var progression = RescheduleFixture(0, 0, (int)row["status"], (int)row["spot"], out var state);
                if((bool)row["ordinary"])
                {
                    var appointment=progression.LoverMode.Appointments;
                    appointment.BeginDraft(0);appointment.SelectSpot(201);appointment.SelectDate(new DateTime(2026,11,8,18,0,0));appointment.CommitDraft(false);
                    var snapshot=appointment.CaptureSnapshot();snapshot.records[0].flags=0x40;
                    progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(snapshot));
                }
                var call = new LovePlusLoverInvitationTransaction(state, progression, new DateTime(2026, 11, 4, 12, 13, 0),
                    (date, query) => false, date => false, reschedule: true);
                Require(call.OutgoingType == (int)row["outgoing"] && call.Appointments.DraftKind == (int)row["kind"] &&
                    call.IsExtraDate == ((int)row["kind"]==1) && (call.IsExtraDate ? call.ExtraTicketIndex == (int)row["selected_ticket"] : !call.ExtraTicketIndex.HasValue) && call.Appointments.Draft.Flags == (byte)row["draft_flags"] &&
                    call.Appointments.Draft.Date == new DateTime(2000,1,1).AddMilliseconds((long)row["draft_clock"]) &&
                    call.Token == Convert.ToUInt64((string)row["token"], 16), "Original extra-date reschedule startup differs.");
            }
            var count = 0;
            foreach (var girl in new[] { 0, 1, 2 })
            foreach (var character in new[] { 0, 1, 2, 3 })
            foreach (var statusBefore in new[] { 1, 2, 3 })
            foreach (var cancel in new[] { false, true })
            {
                if (!LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, character) || statusBefore == 3 && cancel) continue;
                var progression = RescheduleFixture(girl, character, statusBefore, 3, out var state);
                if (statusBefore == 2) progression.PlayerActive.Add(7 - progression.PlayerActive.Current);
                var active = progression.PlayerActive.Current;
                var before = JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot());
                var beforeRecords = JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot().records);
                var call = new LovePlusLoverInvitationTransaction(state, progression, new DateTime(2026, 11, 4, 12, 13, 0),
                    (date, query) => false, date => false, reschedule: true);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, call.Token); var sink = new Presentation();
                var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: loaded.Presentations);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Reschedule fallback: " + fallback.FunctionId);
                var runtime = new ScenarioRuntime(call.State, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, sink), loaded.Scripts)
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState(contextClockMode: 1) };
                LovePlusSharedFlagProcessOwners.BindState(runtime, 0, 0, null, counterPresent: false);
                var selections = new List<uint>();
                //Explicit acceptance RTC, independent of the Process captured clock.
                runtime.RealTimeClock = () => call.Now;
                call.BindTimeSelectorContext(() => 1, date => false); //Explicit original Calendar+14 fixture.
                call.Configure(commands, runtime, new LovePlusFriendSpotVisitContext(progression.Calendar.OriginalDate,
                    mode: 1, lover: progression.LoverMode, nativeDateContextPresent: false), id =>
                {
                    selections.Add(id);
                    if (cancel) call.CancelSelection();
                    else if (id == 122) call.SelectDate(new DateTime(2026, 11, 10));
                    else if (id == 126) call.SelectTime(19, 30);
                    else if (id != 125) throw new InvalidOperationException("Unexpected extra-date reschedule selector: " + id);
                    return ScenarioCommandResult.Completed();
                });
                var status = runtime.Start(loaded.ScenarioObject, 0);
                for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 10000; step++) status = runtime.Resume(runtime.PendingTicket, 1);
                var label = girl + "/" + character + "/" + statusBefore + "/" + cancel;
                Require(status == ScenarioRuntimeStatus.Completed, "Extra-date reschedule failed " + label + ": " + runtime.Error);
                Require(before == JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot()) &&
                    progression.PlayerActive.Current == active, "Reschedule published before root END.");
                call.Commit(runtime);
                var changed = !cancel && statusBefore < 3;
                var record = progression.LoverMode.Appointments.Record(1);
                if (changed)
                    Require(record.Date == new DateTime(2026, 11, 10).AddHours(selections.Contains(126) ? 19 : 18)
                        .AddMinutes(selections.Contains(126) ? 30 : 0) && record.Status == statusBefore + 1 && record.Spot == 3 && record.Flags == 0x80,
                        "Reschedule did not preserve the original slot1 identity/count: " + label);
                else Require(beforeRecords == JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot().records),
                    "Cancelled/limited reschedule changed the saved appointment: " + label);
                Require(progression.PlayerActive.Current == active && state.ReadBitFlag(0x04000121) == 0 &&
                    !new LovePlusLoverSharedStock(state, progression.LoverMode.Inventory).IsKnown,
                    "Reschedule charged another booking fee, recreated stock or set a new-invitation reminder: " + label);
                count++;
            }
            Debug.Log("LOVEPLUS_EXTRA_DATE_RESCHEDULE_OK: 91 original startup/priority mappings; " + count + " original scripts, status1/2/3, low Active, cancel, no rebooking fee or stock dependency.");
        }

        private static LovePlusProgressionState RescheduleFixture(int girl, int character, int status, int spot, out ScenarioGameState state)
        {
            state = new ScenarioGameState();
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            new LovePlusLoverDateParentReturn(state).InitializeNewSave();
            var ability = new LovePlusPlayerAbilityState(state);
            for (var axis = 0; axis < 4; axis++) ability.Set(axis, 252);
            var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(2026, 11, 4, LovePlusOriginalCalendarDateSeed.Id));
            progression.Relationship((uint)girl).SetCharacterType(character);
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            progression.LoverMode.ApplyClockFeeling(240); LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            var appointment = progression.LoverMode.Appointments;
            appointment.BeginDraft(1); appointment.SelectSpot(spot); appointment.SelectDate(new DateTime(2026, 11, 9, 19, 20, 0));
            appointment.CommitDraft(false);
            var snapshot = appointment.CaptureSnapshot(); snapshot.records[1].status = (byte)status; snapshot.records[1].flags = 0x80;
            progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(snapshot));
            return progression;
        }

        private static void VerifyText(JObject proof)
        {
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            using (var bank = new LovePlusScriptTextBank())
            using (var scope = new LovePlusLoverDateTextScope(new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), text, bank))
            {
                var writes = new List<int>();
                typeof(LovePlusScriptTextBank).GetEvent("Changed", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).GetAddMethod(true).Invoke(bank, new object[] { (Action<int>)writes.Add });
                foreach (var row in proof["selections"])
                {
                    writes.Clear(); var ticket = (int)row[0]; var spot = LovePlusLoverExtraDateRules.Spot(ticket);
                    scope.SetExtraDateTicket(ticket, spot);
                    Require(spot == (short)row[1] && writes.SequenceEqual(row[3].Select(value => (int)value)) &&
                        bank.TryRead(24, out var name) && name == text.Resolve(0x400, ticket), "Extra-date ticket text writes differ.");
                }
            }
        }

        private static void VerifyStartup(JObject proof)
        {
            var count = 0;
            foreach (var row in proof["startup"]["rows"].Where(row => (int)row["mode"] == 2))
            {
                var state = new ScenarioGameState();
                new LovePlusLoverDateParentReturn(state).InitializeNewSave();
                var ability = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < 4; axis++) ability.Set(axis, 252);
                var progression = new LovePlusProgressionState(); var girl = (int)row["girl"];
                progression.Relationship((uint)girl).SetCharacterType((int)row["character"]);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling((int)row["feeling"]);
                progression.PlayerActive.Add((int)row["active"] - progression.PlayerActive.Current);
                var call = new LovePlusLoverInvitationTransaction(state, progression, new DateTime(2026, 11, 4, 12, 13, 0),
                    (date, query) => false, date => false, extraDate: true);
                Require(call.Token == Convert.ToUInt64((string)row["token"], 16) && call.OutgoingType == 3 && call.Appointments.DraftKind == 1 &&
                    call.MeetingAccepted == ((int)row["accepted"] != 0) && call.Appointments.Draft.TryReadNativeDate(out var nativeDate) &&
                    (long)(nativeDate - new DateTime(2000, 1, 1)).TotalMilliseconds == unchecked((long)(ulong)row["draft_clock"]) &&
                    progression.LoverMode.Feeling == (int)row["after_feeling"] && progression.FriendMode.MailCallbacks.Value10 == (int)row["callbacks"][0],
                    "Original outgoing3 startup/Active boundary differs.");
                count++;
            }
            Debug.Log("LOVEPLUS_EXTRA_DATE_STARTUP_OK: " + count + " original normal-mode startup inputs.");
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private sealed class Presentation : IScenarioPresentationSink
        {
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
