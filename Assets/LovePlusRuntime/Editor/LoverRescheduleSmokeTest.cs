using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverRescheduleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContentFull/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var count = 0;
            foreach (var girl in new[] {0,1,2})
            foreach (var cancel in new[] {false,true})
            foreach (var previousStatus in new[] {1,2,3})
            {
                var live = new ScenarioGameState();
                new LovePlusLoverStatisticsState(live).InitializeNewSave();
                var abilities = new LovePlusPlayerAbilityState(live);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 252);
                var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var character = girl == 0 ? 0 : girl == 1 ? 1 : 0;
                progression.Relationship((uint)girl).SetCharacterType(character);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling(240);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(live);
                progression.LoverMode.Appointments.BeginDraft(0);
                progression.LoverMode.Appointments.SelectDate(new DateTime(2012,4,15,11,0,0));
                progression.LoverMode.Appointments.SelectSpot(201);
                for(var repeat=0;repeat<previousStatus;repeat++) progression.LoverMode.Appointments.CommitDraft(false);
                var baseline = JsonConvert.SerializeObject(live.CaptureSnapshot());
                var appointments = JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot());
                var active = progression.PlayerActive.Current;
                var callback = progression.FriendMode.MailCallbacks.Value10;
                // No calendar event on the fixture date; holiday uses the original resolver.
                var transaction = new LovePlusLoverInvitationTransaction(live, progression,
                    new DateTime(2012, 4, 9, 18, 0, 0), (date, query) => false, date => false, reschedule: true);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, transaction.Token);
                var presentation = new Presentation();
                var commands = LovePlusNativeCommands.CreateDefault(presentation, sceneDataCatalog: loaded.Presentations);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Invitation fallback: " + fallback.FunctionId);
                var runtime = new ScenarioRuntime(transaction.State, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, presentation), loaded.Scripts);
                var selections = new List<uint>();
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
                    status = runtime.Resume(runtime.PendingTicket, cancel ? 2u : 1u);
                Require(status == ScenarioRuntimeStatus.Completed, "Reschedule status="+previousStatus+" cancel="+cancel+": " + runtime.Error);
                Require(JsonConvert.SerializeObject(live.CaptureSnapshot()) == baseline, "Uncommitted invitation changed VM.");
                Require(JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot()) == appointments,
                    "Uncommitted invitation changed appointment owner.");
                transaction.Commit(runtime);
                if (!cancel && previousStatus < 3)
                {
                    Require(selections.Contains(122) && !selections.Contains(124) && selections.Contains(126), "Original reschedule selectors differ: " + string.Join(",", selections));
                    var record = progression.LoverMode.Appointments.Record(0);
                    Require(record.IsActive && record.Status == previousStatus + 1 && record.Spot == 201 && record.Date == new DateTime(2012,4,15,12,0,0), "Original119 failed.");
                    Require(progression.PlayerActive.Current == active, "Original reschedule unexpectedly charged invitation127 cost.");
                }
                else Require(JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot().records) ==
                    JsonConvert.SerializeObject(JsonConvert.DeserializeObject<LovePlusLoverAppointmentSnapshot>(appointments).records) &&
                    progression.PlayerActive.Current == active, "Cancelled/limit-rejected change overwrote original appointment/cost.");
                Require(progression.FriendMode.MailCallbacks.Value10 == callback, "Original outgoing callback differs.");
                Require(presentation.DialogueCount > 0, "Original invitation did not speak.");
                count++;
            }
            Debug.Log("LOVEPLUS_LOVER_RESCHEDULE_OK: " + count + " original RTM type5 change/cancel/limit calls, atomic owners.");
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private sealed class Presentation : IScenarioPresentationSink
        {
            public int DialogueCount;
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { DialogueCount++; }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
