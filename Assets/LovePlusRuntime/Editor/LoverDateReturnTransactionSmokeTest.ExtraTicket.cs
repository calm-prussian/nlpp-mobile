using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDateReturnTransactionSmokeTest
    {
        public static void RunExtraTicketFromCommandLine()
        {
            var source = NewSave();
            var restored = LovePlusSaveCodec.Restore(source);
            var appointments = restored.Progression.LoverMode.Appointments;
            appointments.Clear(0);
            appointments.BeginDraft(1); appointments.SelectSpot(3); appointments.SelectDate(Scheduled.Date.AddHours(18));
            appointments.CommitDraft(false);
            LovePlusLoverSharedStock.InitializeNewPlayer(restored.ScenarioState);
            var stock = new LovePlusLoverSharedStock(restored.ScenarioState, restored.Progression.LoverMode.Inventory);
            stock.Acquire(2, 2, Scheduled.AddDays(-1));
            var ticketRecord = stock.ReadRecord(2, 2);
            var sourceText = JsonConvert.SerializeObject(restored.ScenarioState.CaptureSnapshot());
            using (var session = NewSession(restored, LovePlusFriendConditionDatabase.LoadFromResources()))
            using (var freeTime = new LovePlusLoverFreeTimeSession((_, __) => { }, _ => { }))
            {
                BeginArchive(session);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var preparation = new ScenarioRuntime(session.State, commands);
                var ability = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 135, "extra ticket preparation");
                session.BindStage(commands, preparation, _ => ScenarioCommandResult.Suspended(ability), _ => { }, _ => { }, freeTime);
                Need(StartMini(preparation, LoverDateScriptSmokeTest.Call(135), LoverDateScriptSmokeTest.Call(133, 32)) == ScenarioRuntimeStatus.Suspended,
                    "Extra-date component did not open its actual preparation wait.");
                session.Preparation.SelectAbility(session.Preparation.AvailableGrades());
                Need(preparation.Resume(ability, 0) == ScenarioRuntimeStatus.Completed, "Extra-date preparation did not END.");
                session.CompleteStage(preparation);
                commands = LovePlusNativeCommands.CreateDefault(null);
                var finish = new ScenarioRuntime(session.State, commands);
                session.BindStage(commands, finish, _ => ScenarioCommandResult.Completed(), _ => { }, _ => { }, freeTime);
                Need(StartMini(finish, LoverDateScriptSmokeTest.Call(133, 39)) == ScenarioRuntimeStatus.Completed,
                    "Extra-date terminal component VM did not END.");
                session.CompleteStage(finish);
                var telephone = LovePlusLoverTelephoneManagerSession.For(session.State).Capture(Scheduled);
                session.CompleteReturn(session.Archive, telephone, 0);
                Need(session.ReturnCompleted && appointments.Record(1).Status == 6 && !stock.IsOwned(2, 2),
                    "Extra-date return marked the appointment but did not consume its actual ticket.");
                Need(stock.ReadRecord(2, 2) == (ticketRecord & ~0x1000000u), "Ticket consumption changed acquisition date or NEW.");
                var after = JsonConvert.SerializeObject(session.State.CaptureSnapshot());
                Reject(() => session.CompleteReturn(session.Archive, telephone, 0));
                Need(after == JsonConvert.SerializeObject(session.State.CaptureSnapshot()) && sourceText != after,
                    "Duplicate Date return applied ticket completion again.");
            }
            LoverExtraDateReturnSmokeTest.RunFromCommandLine();
            RunFromCommandLine();
            LoverDateSessionSmokeTest.RunAllGirlsFromCommandLine();
            Debug.Log("LOVEPLUS_EXTRA_DATE_RETURN_TRANSACTION_OK actual-complete-return/ticket/acquisition/NEW/duplicate; two miniature VMs, not a full original route");
        }
    }
}
