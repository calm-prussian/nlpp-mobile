#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual C3 invitation/cancellation VM plus a prequeued729
    /// receipt on the same Skip MailHost and the telephone's working RNG.</summary>
    public static class SkipMailTelephoneOwnerSmokeTest
    {
        private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        private static readonly DateTime Now = new DateTime(2012, 4, 9, 12, 0, 0);
        private static readonly LovePlusSkipMailEventSources.AuxiliaryOwners Auxiliary =
            new LovePlusSkipMailEventSources.AuxiliaryOwners { calendar = (date, id) => false };

        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            for (var slot = 1; slot <= 3; slot++)
            {
                VerifyInvitation(scan, catalog, slot, false);
                VerifyInvitation(scan, catalog, slot, true);
                VerifyCancellation(scan, catalog, slot, true);
                VerifyCancellation(scan, catalog, slot, false);
            }
            VerifyLiveFeelingQueries(scan, catalog);
            VerifyParameterMailPulse(scan, catalog, false);
            VerifyParameterMailPulse(scan, catalog, true);
            VerifyExternalChanges(scan, catalog);
            Debug.Log("LOVEPLUS_SKIP_MAIL_TELEPHONE_OWNER_OK slots1..3/invitation/decline/cancellation/abandon/journal/strict-baselines/89-mail110-saturation/119-private");
        }

        private static LovePlusSkipSession New(int slot)
        {
            var skip = SkipMailReplySmokeTest.CreateSkipBaseline(0, 0, 240, Now);
            var plan = skip.Plan.Capture(); plan.current_slot = (byte)slot;
            typeof(LovePlusSkipPlanState).GetMethod("RestoreFrom", Hidden).Invoke(skip.Plan, new object[] { plan });
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(skip.State).Set(axis, 252);
            var ticks = (ulong)Now.Ticks;
            skip.State.WriteNativeValue(0x4c4d0403, (uint)ticks);
            skip.State.WriteNativeValue(0x4c4d0404, (uint)(ticks >> 32));
            Set(skip.Mail, "previousClock", (DateTime?)Now);
            Set(skip.Mail, "previousSlot", slot);
            Set(skip.Mail, "elapsed", 970000000L);
            typeof(LovePlusFriendPendingMail).GetMethod("Restore", Hidden).Invoke(
                skip.Progression.FriendMode.Communications.PendingMail, new object[]
                {
                    new[] { new LovePlusFriendPendingMailSnapshot
                        { native_mail_id = 729, girl_selector = 0, remaining_ticks = 1, parent_sequence = 123 } }, 0L, false
                });
            return skip;
        }

        private static void VerifyInvitation(LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument catalog, int slot, bool decline)
        {
            var skip = New(slot);
            var initialCallbacks = skip.Progression.FriendMode.MailCallbacks.Value10;
            var initialFeeling = skip.Progression.LoverMode.Feeling;
            var call = skip.BeginDateInvitation((date, id) => false, date => false);
            var appointments = JsonConvert.SerializeObject(skip.Appointments.CaptureSnapshot());
            var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, call.Token);
            var sink = new Presentation();
            var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: route.Presentations);
            commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Skip C3 invitation fallback " + fallback.FunctionId);
            var runtime = new ScenarioRuntime(call.State, commands,
                new SceneDataPresentationDispatchHandler(route.Presentations, sink), route.Scripts);
            var selectors = new List<uint>();
            call.Configure(commands, runtime, Visit(skip), id =>
            {
                selectors.Add(id);
                if (decline) call.CancelSelection();
                else if (id == 122) call.SelectDate(Now.AddDays(6));
                else if (id == 124) call.SelectSpot(205);
                else if (id == 126) call.SelectTime(12, 0);
                return ScenarioCommandResult.Completed();
            });
            var status = runtime.Start(route.ScenarioObject, 0);
            Need(status == ScenarioRuntimeStatus.Suspended, "Original Skip C3 invitation did not suspend for presentation.");
            const uint privatePhoneField = 0x7f101001;
            call.State.WriteNativeValue(privatePhoneField, 777);
            //Exercise a real receipt's same-value write: the journal must still
            //publish14 even though the working copy already contains true.
            new LovePlusLoverMailNotificationState(call.State).ObservePrivateFlag(14, true);
            var rng = call.State.CaptureRandomState();
            var received = skip.Mail.Poll(Now, true, false, Auxiliary, workingState: call.State,
                workingAppointments: call.Appointments, beforePublish: call.ValidateMailPulse, afterPublish: call.AcceptMailPulse);
            Need(received.Count == 1 && received[0].NativeMailId == 729 && received[0].ParentSequence == 123 &&
                skip.Progression.LoverMode.Feeling == initialFeeling + 1,
                "Skip C3 invitation did not retain its already-qualified mail receipt.");
            Need(rng.SequenceEqual(call.State.CaptureRandomState()) && rng.SequenceEqual(skip.State.CaptureRandomState()),
                "Invitation receipt redrew mail or published the stale pre-call RNG.");
            Need(skip.State.ReadNativeValue(privatePhoneField) == 0 && call.State.ReadNativeValue(privatePhoneField) == 777 &&
                JsonConvert.SerializeObject(skip.Appointments.CaptureSnapshot()) == appointments,
                "Mail pulse published private invitation fields/draft before Commit.");
            Need(new LovePlusLoverMailNotificationState(skip.State).TryReadPrivateFlag(14, out var flag14) && flag14,
                "Same-value mail journal write was lost.");
            Finish(runtime, status, decline ? 2u : 1u);
            call.Commit(runtime);
            Need(call.IsCommitted && skip.State.ReadNativeValue(privatePhoneField) == 777 &&
                skip.Progression.FriendMode.Communications.Mail.Any(mail => mail.Id == received[0].Id),
                "Completing the invitation overwrote the concurrent mail receipt.");
            Need(skip.Progression.FriendMode.MailCallbacks.Value10 == Math.Min(255, initialCallbacks + 3) - 1,
                "Invitation lost its pending telephone callback or the incoming -1 callback.");
            Need(skip.Appointments.HasDate == !decline && (decline || selectors.Contains(124)),
                "Original Skip invitation acceptance/decline route changed.");
            Reject(() => call.AcceptMailPulse(call.State, 0), "Committed invitation accepted another pulse.");
        }

        private static void VerifyCancellation(LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument catalog, int slot, bool commit)
        {
            var skip = New(slot);
            skip.Appointments.BeginDraft(0); skip.Appointments.SelectDate(Now.AddDays(6));
            skip.Appointments.SelectSpot(205); skip.Appointments.CommitDraft(false);
            var old = skip.Progression.FriendMode.Communications.TryReceiveNative(0, 237,
                skip.Progression.Calendar.Day, skip.Progression.Calendar.DayPart);
            new LovePlusLoverMailDateEffects(skip.State).ObserveDateReplyEnabled(old, true);
            var call = skip.BeginDateCancellation();
            Need(call.Cancelled && skip.Appointments.HasDate && !call.Appointments.HasDate,
                "Cancellation did not isolate its cleared Skip draft.");
            var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, call.Token);
            var sink = new Presentation();
            var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: route.Presentations);
            commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Skip C3 cancel fallback " + fallback.FunctionId);
            var runtime = new ScenarioRuntime(call.State, commands,
                new SceneDataPresentationDispatchHandler(route.Presentations, sink), route.Scripts);
            call.Configure(commands, runtime, Visit(skip));
            var status = runtime.Start(route.ScenarioObject, 0);
            Need(status == ScenarioRuntimeStatus.Suspended, "Original Skip cancellation did not suspend.");
            var received = skip.Mail.Poll(Now, true, false, Auxiliary, workingState: call.State,
                workingAppointments: call.Appointments, beforePublish: call.ValidateMailPulse, afterPublish: call.AcceptMailPulse);
            Need(received.Count == 1 && received[0].NativeMailId == 729 && skip.Appointments.HasDate &&
                new LovePlusLoverMailDateEffects(skip.State).TryReadDateReplyEnabled(old, out var enabled) && enabled &&
                new LovePlusLoverMailDateEffects(call.State).TryReadDateReplyEnabled(old, out var localEnabled) && !localEnabled,
                "Mail pulse leaked cancellation's prior reply cleanup or dropped the receipt.");
            Finish(runtime, status, 1);
            if (commit)
            {
                call.Commit(runtime);
                Need(call.IsCommitted && !skip.Appointments.HasDate &&
                    skip.Progression.FriendMode.Communications.Mail.Any(mail => mail.Id == received[0].Id),
                    "Cancellation Commit restored stale mail or failed to retire its date.");
                Need(new LovePlusLoverMailDateEffects(skip.State).TryReadDateReplyEnabled(old, out enabled) && !enabled,
                    "Cancellation Commit lost the private reply cleanup.");
                Reject(() => call.AcceptMailPulse(call.State, 0), "Committed cancellation accepted another pulse.");
            }
            else
                Need(skip.Appointments.HasDate && skip.Progression.FriendMode.Communications.Mail.Any(mail => mail.Id == received[0].Id),
                    "Abandoning the private cancellation lost shared mail or cancelled its live date.");
        }

        private static void VerifyExternalChanges(LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument catalog)
        {
            var skip = New(1);
            var call = skip.BeginDateInvitation((date, id) => false, date => false);
            skip.State.WriteGlobal(43, 991);
            var before = Fingerprint(skip, call.State);
            Reject(() => skip.Mail.Poll(Now, true, false, Auxiliary, workingState: call.State,
                workingAppointments: call.Appointments, beforePublish: call.ValidateMailPulse, afterPublish: call.AcceptMailPulse),
                "Invitation pulse silently rebased an unrelated live State write.");
            Need(skip.State.ReadGlobal(43) == 991 && !call.IsCommitted && before == Fingerprint(skip, call.State),
                "Rejected pulse published private State/mail/Feeling/RNG.");
            skip = New(1);
            skip.Appointments.BeginDraft(0); skip.Appointments.SelectDate(Now.AddDays(6));
            skip.Appointments.SelectSpot(205); skip.Appointments.CommitDraft(false);
            var cancel = skip.BeginDateCancellation();
            skip.Progression.LoverMode.AddFriendshipDelta(1);
            before = Fingerprint(skip, cancel.State);
            Reject(() => skip.Mail.Poll(Now, true, false, Auxiliary, workingState: cancel.State,
                workingAppointments: cancel.Appointments, beforePublish: cancel.ValidateMailPulse, afterPublish: cancel.AcceptMailPulse),
                "Cancellation pulse silently rebased an unrelated Lover write.");
            Need(!cancel.IsCommitted && skip.Appointments.HasDate && before == Fingerprint(skip, cancel.State),
                "Rejected Lover change cancelled the live appointment or published mail/Feeling/RNG.");
        }

        private static void VerifyLiveFeelingQueries(LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument catalog)
        {
            var skip = New(1); skip.Progression.LoverMode.ApplyClockFeeling(171);
            var call = skip.BeginDateInvitation((date, id) => false, date => false);
            var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, call.Token);
            var sink = new Presentation();
            var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: route.Presentations);
            var runtime = new ScenarioRuntime(call.State, commands,
                new SceneDataPresentationDispatchHandler(route.Presentations, sink), route.Scripts);
            call.Configure(commands, runtime, Visit(skip), id => { call.CancelSelection(); return ScenarioCommandResult.Completed(); });
            var status = runtime.Start(route.ScenarioObject, 0);
            Need(status == ScenarioRuntimeStatus.Suspended && Query(commands, runtime, 110) == 2 &&
                Query(commands, runtime, 86, 0) == 2, "Invitation's pre-mail Feeling query differs.");
            var meeting = call.MeetingAccepted; var date = call.DateAccepted; var place = call.PlaceAccepted;
            skip.Mail.Poll(Now, true, false, Auxiliary, workingState: call.State,
                workingAppointments: call.Appointments, beforePublish: call.ValidateMailPulse, afterPublish: call.AcceptMailPulse);
            Need(skip.Progression.LoverMode.Feeling == 172 && Query(commands, runtime, 110) == 3 &&
                Query(commands, runtime, 86, 0) == 3, "Incoming mail did not update subsequent native110/86 Feeling queries.");
            Need(meeting == call.MeetingAccepted && date == call.DateAccepted && place == call.PlaceAccepted,
                "Mail retroactively reran an already stored invitation decision.");
            Finish(runtime, status, 2);
            call.Commit(runtime);
        }

        private static void VerifyParameterMailPulse(LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog, bool abandon)
        {
            var skip = New(1); skip.Progression.LoverMode.ApplyClockFeeling(255);
            var call = skip.BeginDateInvitation((date, id) => false, date => false);
            var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, call.Token);
            var sink = new Presentation();
            var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: route.Presentations);
            var runtime = new ScenarioRuntime(call.State, commands,
                new SceneDataPresentationDispatchHandler(route.Presentations, sink), route.Scripts);
            call.Configure(commands, runtime, Visit(skip), id =>
            {
                if (id == 122) call.SelectDate(Now.AddDays(6));
                else if (id == 124) call.SelectSpot(205);
                else if (id == 126) call.SelectTime(12, 0);
                return ScenarioCommandResult.Completed();
            });
            var work = new LovePlusRelationshipParameterTransaction(skip.Progression,
                runtime.SpotVisitContext.Lover, call.ParameterPlayerAxes);
            LovePlusRelationshipParameterCommands.Configure(commands, runtime, work.CreateInputs(call.State, 0, 0));
            var status = runtime.Start(route.ScenarioObject, 0);
            Need(status == ScenarioRuntimeStatus.Suspended, "Concurrent parameter call did not reach its real presentation wait.");
            Query(commands, runtime, 89, unchecked((uint)-84), 0);
            Need(Query(commands, runtime, 110) == 2 && work.Lover.Feeling == 171 && skip.Progression.LoverMode.Feeling == 255,
                "The pending89 write escaped before MailHost receipt.");
            if (abandon)
            {
                call.SelectDate(Now.AddDays(6)); call.SelectSpot(205); call.SelectTime(12, 0);
                Query(commands, runtime, 119, 0);
                Need(call.Appointments.DraftCommitted && !skip.Appointments.HasDate,
                    "Native119 published its private appointment before root END.");
            }
            var draft = JsonConvert.SerializeObject(call.Appointments.CaptureSnapshot());
            var received = skip.Mail.Poll(Now, true, false, Auxiliary, workingState: call.State,
                workingAppointments: call.Appointments,
                beforePublish: prepared => { call.ValidateMailPulse(prepared); work.ValidateMailPulse(prepared); },
                afterPublish: (prepared, count) => call.AcceptMailPulse(prepared, count, work));
            Need(received.Count == 1 && skip.Progression.LoverMode.Feeling == 255 && work.Lover.Feeling == 172 &&
                Query(commands, runtime, 110) == 3 && JsonConvert.SerializeObject(call.Appointments.CaptureSnapshot()) == draft,
                "The real receipt lost its +1 at live255,89,110, or private119 draft.");
            if (abandon)
            {
                LovePlusTelephoneQueryCommands.Retire(runtime);
                Need(!skip.Appointments.HasDate && skip.Progression.LoverMode.Feeling == 255 &&
                    skip.Progression.FriendMode.Communications.Mail.Any(mail => mail.Id == received[0].Id),
                    "Phone abandonment published89/119 or discarded shared mail.");
                return;
            }
            Finish(runtime, status, 1);
            work.ValidateCommit(); call.Commit(runtime); work.Commit();
            Need(skip.Progression.LoverMode.Feeling == 172 && skip.Appointments.HasDate &&
                skip.Progression.FriendMode.Communications.Mail.Any(mail => mail.Id == received[0].Id),
                "Normal phone publication lost the interleaved89/mail/119 result.");
        }

        private static LovePlusFriendSpotVisitContext Visit(LovePlusSkipSession skip) =>
            new LovePlusFriendSpotVisitContext(new LovePlusOriginalCalendarDate(Now.Year, Now.Month, Now.Day,
                LovePlusOriginalCalendarDateSeed.Id), mode: 0, lover: skip.Progression.LoverMode, nativeDateContextPresent: false); //Actual Skip Context+99/Process+e5.
        private static void Finish(ScenarioRuntime runtime, ScenarioRuntimeStatus status, uint choice)
        {
            for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 10000; step++)
                status = runtime.Resume(runtime.PendingTicket, choice);
            Need(status == ScenarioRuntimeStatus.Completed, "Original Skip C3 VM did not finish: " + runtime.Error);
        }
        private static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Hidden).SetValue(owner, value);
        private static string Fingerprint(LovePlusSkipSession skip, ScenarioGameState working) =>
            JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(skip.Progression, working, 0, storyMode: skip.Story).progression) +
            JsonConvert.SerializeObject(working.CaptureSnapshot()) + JsonConvert.SerializeObject(skip.State.CaptureSnapshot());
        private static uint Query(NativeCommandRegistry commands, ScenarioRuntime runtime, uint id, params uint[] arguments)
        {
            var context = (NativeCommandContext)Activator.CreateInstance(typeof(NativeCommandContext), Hidden,
                null, new object[] { runtime, new ScenarioOperation { op = "call_native", function_id = id }, arguments }, null);
            return commands.Execute(context).ReturnValue;
        }
        private static void Reject(Action action, string message)
        { try { action(); } catch (InvalidOperationException) { return; } throw new InvalidOperationException(message); }
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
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
#endif
