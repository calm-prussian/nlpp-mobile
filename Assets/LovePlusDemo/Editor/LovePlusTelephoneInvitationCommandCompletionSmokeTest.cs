#if UNITY_EDITOR
using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTelephoneInvitationCommandCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            Debug.Log(TelephoneAppointmentCommandSmokeTest.RunChecks());
            Debug.Log(AppointmentProposalTextSmokeTest.RunChecks());
            Debug.Log("LOVEPLUS_APPOINTMENT_BUSINESS_OK checks=" + InvitationBusinessCommandSmokeTest.RunChecks(root));
            Debug.Log("LOVEPLUS_TELEPHONE_SELECTORS_OK checks=" + TelephoneSelectorCompletionSmokeTest.RunChecks(root));
            Debug.Log("LOVEPLUS_APPOINTMENT_PUBLICATION_OK checks=" + RunPublicationChecks());
            Debug.Log(TelephoneQueryCommandSmokeTest.RunChecks());
            Debug.Log(TelephoneMailPulseCommandSmokeTest.RunChecks());
            SkipMailTelephoneOwnerSmokeTest.RunFromCommandLine();
            RunRegressionsFromCommandLine();
            Debug.Log("LOVEPLUS_TELEPHONE_INVITATION_COMPLETION_OK commands=14; existing selectors and private commits; device=0");
        }

        public static void RunRegressionsFromCommandLine()
        {
            LoverTelephoneSmokeTest.RunFromCommandLine();
            LoverInvitationSmokeTest.RunFromCommandLine();
            LoverIncomingMeetingSmokeTest.RunFromCommandLine();
            LoverExtraDateSmokeTest.RunFromCommandLine();
            LoverScheduledTravelInvitationSmokeTest.RunRegressionFromCommandLine();
        }

        private static short SelectedMap(ScenarioRuntime runtime)
        {
            object owner = (object)LovePlusScriptProcessCommands.GetProcess(runtime) ?? runtime;
            return (short)owner.GetType().GetProperty("SelectedScriptMap", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(owner);
        }

        public static int RunPublicationChecks()
        {
            var checks = 0;
            void Need(bool value, string message)
            { if (!value) throw new InvalidOperationException(message); checks++; }
            var state = new ScenarioGameState();
            LovePlusSharedMapState.InitializeNewPlayer(state);
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            new LovePlusLoverDateParentReturn(state).InitializeNewSave();
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 252);
            var now = new DateTime(2026, 11, 22, 12, 0, 0);
            var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                now.Year, now.Month, now.Day, LovePlusOriginalCalendarDateSeed.Id));
            progression.Relationship(0).SetCharacterType(0);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            progression.LoverMode.ApplyClockFeeling(240);
            LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            var transaction = new LovePlusLoverInvitationTransaction(state, progression, now,
                (date, query) => false, date => false);
            var commands = new NativeCommandRegistry();
            var runtime = new ScenarioRuntime(transaction.State, commands) { RealTimeClock = () => now };
            transaction.Configure(commands, runtime, new LovePlusFriendSpotVisitContext(
                progression.Calendar.OriginalDate, mode: 1, lover: progression.LoverMode,
                nativeDateContextPresent: false), id => ScenarioCommandResult.Completed());
            transaction.BindRealtimeClock(() => runtime.RealTimeClock());
            LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs
                { ProcessPresent = true, Clock = () => now, CalendarMode = 1 });
            Need(runtime.LoverScriptProcess == null && LovePlusScriptProcessCommands.GetProcess(runtime) != null,
                "The telephone fixture did not exercise its actual implicit Process.");
            transaction.Appointments.SelectDate(now.Date.AddDays(7));
            transaction.Appointments.SelectSpot(201);
            foreach (var id in new uint[] { 122, 124, 126 })
            {
                transaction.State.WriteGlobal(1, 77);
                transaction.BeginSelectorPresentation(id, runtime);
                transaction.CancelSelection();
                transaction.CompleteSelectorPresentation(id, runtime);
                Need(transaction.State.ReadGlobal(1) == 77, "UI input published the VM result before its completion poll.");
                Need(transaction.HasOpenSelectorPresentation(id), "A ready task retired before its original poll.");
                Need(transaction.PollSelectorPresentation(id, runtime), "Ready selector did not publish.");
                Need(transaction.State.ReadGlobal(1) == 1, "Cancellation was not published by the original completion boundary.");
                if (id == 124) Need(SelectedMap(runtime) == -1, "Cancelled map did not publish Process+26a=-1.");
                Need(!transaction.PollSelectorPresentation(id, runtime), "Selector result was published twice.");
            }
            transaction.State.WriteGlobal(1, 41);
            transaction.BeginSelectorPresentation(125, runtime);
            transaction.CompleteSelectorPresentation(125, runtime);
            Need(SelectedMap(runtime) == -1, "Read-only map published before its completion poll.");
            Need(transaction.PollSelectorPresentation(125, runtime), "Read-only map did not retire.");
            Need(SelectedMap(runtime) == 201 && transaction.State.ReadGlobal(1) == 41,
                "Read-only map changed global1 or failed to publish its actual draft map.");
            LovePlusTelephoneAppointmentCommands.Retire(runtime);
            var rejected = false;
            try { transaction.BeginSelectorPresentation(122, runtime); }
            catch (InvalidOperationException) { rejected = true; }
            Need(rejected && !transaction.HasOpenSelectorPresentation(122), "A retired VM reopened a selector.");
            //A narrow telephone parameter work area may coexist with its live
            //parent. A disk snapshot must still reject that executing parent.
            typeof(LovePlusProgressionState).GetMethod("BeginEvent", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(progression, new object[] { "telephone-parent-fixture" });
            var parent = progression.ActiveEventId;
            var beforeFeeling = progression.LoverMode.Feeling;
            var parameterWork = new LovePlusRelationshipParameterTransaction(progression);
            parameterWork.Lover.ApplyDateFeelingDelta(1);
            Need(progression.LoverMode.Feeling == beforeFeeling, "Active-parent parameters published before commit.");
            parameterWork.ValidateCommit(); parameterWork.Commit();
            Need(progression.LoverMode.Feeling == beforeFeeling + 1 && progression.ActiveEventId == parent,
                "Parameter publication lost its parent or changed fields outside its commit.");
            rejected = false;
            try
            {
                typeof(LovePlusProgressionState).GetMethod("CaptureSnapshot", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(progression, null);
            }
            catch (TargetInvocationException error) when (error.InnerException is InvalidOperationException)
            { rejected = true; }
            Need(rejected && !progression.IsAtEventBoundary, "Parameter cloning relaxed the disk-save boundary.");
            return checks;
        }
    }
}
#endif
