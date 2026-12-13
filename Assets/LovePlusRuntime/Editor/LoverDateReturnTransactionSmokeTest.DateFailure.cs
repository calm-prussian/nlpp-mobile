using System;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDateReturnTransactionSmokeTest
    {
        public static void RunDateFailureSkipFromCommandLine()
        {
            var loaded = LovePlusSaveCodec.Restore(NewSave());
            var story = new LovePlusStoryModeState(Profile);
            var baseline = LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState, 1,
                DateTimeOffset.UnixEpoch, story);
            baseline.story_mode.lover_current_day = LovePlusLoverDayState.CreateFreshClock(Scheduled).CaptureSnapshot();
            var source = LovePlusSaveCodec.Serialize(baseline);
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var skip = new LovePlusSkipSession(baseline, Scheduled,
                new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources()), () => Scheduled);
            using (var freeTime = new LovePlusLoverFreeTimeSession((owner, generation) => { }, generation => { }))
            {
                skip.Appointments.BeginDraft(0); skip.Appointments.SelectDate(Scheduled);
                skip.Appointments.SelectSpot(201); skip.Appointments.CommitDraft(false);
                var slot = LovePlusLoverTelephoneRules.TimeBandForHour(Scheduled.Hour) - 2;
                for (var i = 0; i < slot; i++) { skip.Plan.Begin(skip.State); skip.Plan.CompleteSlot(); }
                var before = JsonConvert.SerializeObject(skip.State.CaptureSnapshot());
                var abandoned = skip.BeginReservedDate(database, (_, __) => false);
                var cancelledCommands = LovePlusNativeCommands.CreateDefault(null);
                var cancelledVm = new ScenarioRuntime(abandoned.State, cancelledCommands) { RejectGenericPortableCommands = true };
                abandoned.BindStage(cancelledCommands, cancelledVm, _ => ScenarioCommandResult.Completed(), _ => { }, _ => { }, freeTime);
                Need(StartMini(cancelledVm, LoverDateScriptSmokeTest.Call(158), LoverDateScriptSmokeTest.Call(159)) ==
                    ScenarioRuntimeStatus.Completed && new LovePlusLoverDateAngerState(abandoned.State).Count == 1 &&
                    new LovePlusLoverDateNeglectState(abandoned.State).Count == 1, "Cancelled Skip Date did not use its own working statistics.");
                skip.CancelReservedDate();
                Need(JsonConvert.SerializeObject(skip.State.CaptureSnapshot()) == before && skip.IsDateSlotLocked(slot),
                    "Cancelling Skip Date published failure counters or lost its reservation.");
                using (var date = skip.BeginReservedDate(database, (_, __) => false))
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    var vm = new ScenarioRuntime(date.State, commands) { RejectGenericPortableCommands = true };
                    var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 135);
                    date.BindStage(commands, vm, _ => ScenarioCommandResult.Suspended(ticket), _ => { }, _ => { }, freeTime);
                    Need(StartMini(vm, LoverDateScriptSmokeTest.Call(135), LoverDateScriptSmokeTest.Call(158),
                        LoverDateScriptSmokeTest.Call(133, 2)) == ScenarioRuntimeStatus.Suspended, "Skip Date preparation did not suspend.");
                    date.Preparation.SelectAbility(new[] { 0, 0, 0, 0 });
                    Need(vm.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed, "Skip Date preparation did not complete.");
                    date.CompleteStage(vm);
                    commands = LovePlusNativeCommands.CreateDefault(null);
                    vm = new ScenarioRuntime(date.State, commands) { RejectGenericPortableCommands = true };
                    date.BindStage(commands, vm, _ => ScenarioCommandResult.Completed(), _ => { }, _ => { }, freeTime);
                    Need(StartMini(vm, LoverDateScriptSmokeTest.Call(159), LoverDateScriptSmokeTest.Call(133, 39)) ==
                        ScenarioRuntimeStatus.Completed, "Skip Date return did not complete.");
                    date.CompleteStage(vm);
                    Need(new LovePlusLoverDateAngerState(skip.State).Count == 0 && new LovePlusLoverDateNeglectState(skip.State).Count == 0,
                        "Incomplete Skip Date leaked failure counters into its parent root.");
                    skip.CompleteReservedDate(date, 0);
                    Need(new LovePlusLoverDateAngerState(skip.State).Count == 1 && new LovePlusLoverDateNeglectState(skip.State).Count == 1 &&
                        skip.Plan.CurrentSlot == slot + 1 && !skip.Appointments.HasDate,
                        "Complete Skip Date lost or repeated failure counts at its actual publication boundary.");
                    Reject(() => skip.CompleteReservedDate(date, 0));
                    Need(new LovePlusLoverDateAngerState(skip.State).Count == 1 && new LovePlusLoverDateNeglectState(skip.State).Count == 1,
                        "Duplicate Skip Date completion repeated a failure increment.");
                }
                Need(LovePlusSaveCodec.Serialize(baseline) == source, "Skip Date changed the original live document.");
            }
            Debug.Log("LOVEPLUS_DATE_FAILURE_SKIP_PASS actual inner-Date cancellation/working-root/stages/return/publication/duplicate; controlled VM bodies, natural_scene=0 device=0");
        }
    }
}
