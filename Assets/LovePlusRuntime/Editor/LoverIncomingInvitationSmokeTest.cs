using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverIncomingInvitationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var count = 0;
            foreach (var girl in new[] {0,1,2})
            foreach (var cancel in new[] {false,true})
            {
                var live = new ScenarioGameState();
                new LovePlusLoverStatisticsState(live).InitializeNewSave();
                new LovePlusLoverDateParentReturn(live).InitializeNewSave();
                LovePlusLoverDateMailRequests.InitializeNewSave(live);
                var abilities = new LovePlusPlayerAbilityState(live);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 252);
                var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var character = girl == 0 ? 0 : girl == 1 ? 1 : 0;
                progression.Relationship((uint)girl).SetCharacterType(character);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling(240);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(live);
                var now = new DateTime(2012, 4, 9, 18, 0, 0);
                LovePlusLoverTelephoneManagerSession.For(live).ApplyReturnedManager(
                    new LovePlusLoverDateParentReturn.TelephoneManager { state_44=2, incoming_47=2,
                        clock=LovePlusLoverTelephoneManagerSession.NativeClock(now) });
                var baseline = JsonConvert.SerializeObject(live.CaptureSnapshot());
                var appointments = JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot());
                var active = progression.PlayerActive.Current;
                var callback = progression.FriendMode.MailCallbacks.Value10;
                // No calendar event on the fixture date; holiday uses the original resolver.
                var transaction = new LovePlusLoverInvitationTransaction(live, progression,
                    now, (date, query) => false, date => false, incomingKind: 2);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, transaction.Token);
                var presentation = new Presentation();
                var commands = LovePlusNativeCommands.CreateDefault(presentation, sceneDataCatalog: loaded.Presentations);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Invitation fallback: " + fallback.FunctionId);
                var runtime = new ScenarioRuntime(transaction.State, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, presentation), loaded.Scripts);
                var selections = new List<uint>();
                var proposals = 0; var costCalls = 0;
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == 120) proposals++;
                    if (context.Operation.function_id == 127) costCalls++;
                };
                //Explicit acceptance RTC, independent of the Process captured clock.
                runtime.RealTimeClock = () => transaction.Now;
                transaction.BindTimeSelectorContext(() => 1, date => false); //Explicit original Calendar+14 fixture.
                transaction.Configure(commands, runtime, new LovePlusFriendSpotVisitContext(
                    progression.Calendar.OriginalDate, mode: 1, lover: progression.LoverMode, nativeDateContextPresent: false), id =>
                {
                    selections.Add(id);
                    if (cancel) transaction.CancelSelection();
                    else if (id == 122) transaction.SelectDate(new DateTime(2012,4,15));
                    else if (id == 124) transaction.SelectSpot(205);
                    else if (id == 126) transaction.SelectTime(12,0);
                    return ScenarioCommandResult.Completed();
                });
                var status = runtime.Start(loaded.ScenarioObject, 0);
                for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 10000; step++)
                    status = runtime.Resume(runtime.PendingTicket, runtime.PendingTicket.Kind == ScenarioTicketKind.Choice
                        ? (uint)Math.Min(cancel ? 2 : 1, Math.Max(1, presentation.ChoiceCount)) : 1u);
                Require(status == ScenarioRuntimeStatus.Completed, "Invitation failed: " + runtime.Error);
                Require(JsonConvert.SerializeObject(live.CaptureSnapshot()) == baseline, "Uncommitted invitation changed VM.");
                Require(JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot()) == appointments,
                    "Uncommitted invitation changed appointment owner.");
                transaction.Commit(runtime);
                if (!cancel)
                {
                    Require(selections.Count > 0 && transaction.DateAccepted && transaction.PlaceAccepted, "Original invitation proposal/selectors missing.");
                    var record = progression.LoverMode.Appointments.Record(0);
                    Require(record.IsActive && record.Spot > 0 && record.Date.Value.Date == new DateTime(2012,4,15), "Original119 failed.");
                    //Original incoming t955 objects14..16 commit119 directly;
                    //unlike outgoing objects4..6, they contain no native127.
                    Require(costCalls == 0 && progression.PlayerActive.Current == active, "Incoming invitation charged absent native127.");
                }
                else Require(!progression.LoverMode.Appointments.HasDate && progression.PlayerActive.Current == active,
                    "Cancelled invitation created appointment/cost.");
                Require(progression.FriendMode.MailCallbacks.Value10 == Math.Max(0, callback - 10), "Original incoming callback start differs.");
                Require(LovePlusLoverTelephoneManagerSession.For(live).Capture(now).state_44 == 0, "Incoming manager did not finish.");
                if (progression.LoverMode.Appointments.HasDate)
                {
                    var bank = LovePlusLoverDateMailRequests.FromGameState(live);
                    Require(Array.Exists(bank.CaptureSnapshot().requests, request => request.kind == 18 && request.girl == girl), "Incoming request18 missing.");
                }
                Require(proposals == 1 && costCalls == 0, "Original incoming proposal/cost call trace differs.");
                Require(presentation.DialogueCount > 0, "Original invitation did not speak.");
                count++;
            }
            Debug.Log("LOVEPLUS_LOVER_INCOMING_INVITATION_OK: " + count + " original incoming2 successful/cancel calls, atomic owners.");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private sealed class Presentation : IScenarioPresentationSink
        {
            public int DialogueCount, ChoiceCount;
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { DialogueCount++; }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { ChoiceCount=choices.Count; }
        }
    }
}
