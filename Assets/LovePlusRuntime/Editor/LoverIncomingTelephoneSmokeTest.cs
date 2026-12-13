using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverIncomingTelephoneSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var scan = LovePlusExternalContentScanner.Scan(LovePlusExternalContentRoot.DefaultPath);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var count = 0;
            foreach (var girl in new[] { 0, 1, 2 })
            foreach (var incoming in new byte[] { 4, 6, 7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 31, 32, 33, 34 })
            foreach (var reply in new[] { 1, 2 })
            {
                var type = girl == 1 ? 1 : 0;
                var feeling = incoming == 4 ? 240 : 192;
                var live = new ScenarioGameState();
                new LovePlusLoverStatisticsState(live).InitializeNewSave();
                new LovePlusPlayerAbilityState(live).InitializeOriginalDefaults();
                var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                progression.Relationship((uint)girl).SetCharacterType(type);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                // CompleteConfession only changes the relationship owner. The
                // successful confession host separately records the profile clock.
                var confessed = LovePlusSaveCodec.Capture(progression, live, 0);
                confessed.progression.profile_confession_date = new DateTime(2012, 4, 9, 18, 0, 0).ToString("O");
                progression = LovePlusSaveCodec.Restore(confessed).Progression;
                progression.LoverMode.ApplyClockFeeling(feeling);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(live);
                new LovePlusLoverDateParentReturn(live).InitializeNewSave();
                var now = new DateTime(2012, 4, 9, incoming == 4 ? 0 : incoming == 26 || incoming == 27 ? 22 : incoming == 28 ? 9 : 18, 0, 0);
                var calendar = new LovePlusLoverCalendar(new LovePlusPlayerProfile("主人","公","しゅじん","こう",4,
                    incoming == 4 && reply == 1 ? 9 : 14), progression.ProfileConfessionDate, girl);
                var appointment = progression.LoverMode.Appointments.CaptureSnapshot();
                var slot = incoming == 19 || incoming >= 6 && incoming <= 9 ? 1 : 0;
                appointment.records[slot].status = incoming < 17 ? (byte)1 : (byte)6;
                appointment.records[slot].date = now.AddDays(incoming < 17 ? 1 : -1).ToString("O"); appointment.records[slot].native_empty_date_known=false;
                appointment.records[slot].spot = 201;
                progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointment));
                var record = new LovePlusLoverDateParentReturn(live);
                var manager = LovePlusLoverTelephoneManagerSession.For(live);
                if (incoming == 4)
                {
                    var persistent = new LovePlusLoverIncomingTelephoneState(live);
                    persistent.ObserveClock(now.AddMinutes(-1));
                    Require(manager.PollIncoming(live, progression.LoverMode, LovePlusLoverDayState.CreateFresh(now), calendar, now, 0, false)
                        && manager.IncomingKind == 4 && manager.Capture(now).condition_45 == reply,
                        "Special call did not ring with its original calendar condition.");
                }
                else if (incoming >= 17 && incoming <= 23)
                {
                    if (incoming != 19)
                    {
                        var bit = incoming == 17 ? 25 : incoming == 18 ? 26 : incoming == 20 ? 28 :
                            incoming == 21 ? 29 : incoming == 22 ? 30 : 31;
                        record.SetFlag(bit, 1);
                    }
                    new LovePlusLoverIncomingTelephoneState(live).ObserveClock(now);
                    Require(manager.PollDateFollowup(live, progression.LoverMode, now, 0, false), "Initial timer did not request RNG save.");
                    Require(!manager.IsRinging, "Incoming skipped original first30..599s timer.");
                    manager.PollDateFollowup(live, progression.LoverMode, now, 600, false);
                    Require(manager.IncomingKind == incoming, "Original follow-up did not ring.");
                }
                else manager.ApplyReturnedManager(new LovePlusLoverDateParentReturn.TelephoneManager
                    { state_44=2, incoming_47=incoming, clock=LovePlusLoverTelephoneManagerSession.NativeClock(now) });
                var baseline = JsonConvert.SerializeObject(live.CaptureSnapshot());
                var transaction = new LovePlusLoverIncomingTelephoneTransaction(live, progression.LoverMode, now, calendar);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, transaction.Token);
                var presentation = new Presentation();
                var commands = LovePlusNativeCommands.CreateDefault(presentation, sceneDataCatalog: loaded.Presentations);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException(
                    "Telephone fallback: " + fallback.FunctionId);
                var runtime = new ScenarioRuntime(transaction.State, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, presentation), loaded.Scripts);
                transaction.Configure(commands, runtime, new LovePlusFriendSpotVisitContext(
                    progression.Calendar.OriginalDate, mode: 1, lover: progression.LoverMode, nativeDateContextPresent: false));
                ExpectFailure(() => transaction.Commit(runtime), "Unfinished phone committed.");
                var status = runtime.Start(loaded.ScenarioObject, 0);
                for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 10000; step++)
                    status = runtime.Resume(runtime.PendingTicket, runtime.PendingTicket.Kind == ScenarioTicketKind.Choice
                        ? (uint)Math.Min(reply, Math.Max(1, presentation.ChoiceCount)) : 1u);
                Require(status == ScenarioRuntimeStatus.Completed, "Original incoming kind="+incoming+" girl="+girl+" reply="+reply+" failed " + transaction.Token.ToString("x16") + ": " + runtime.Error);
                Require(presentation.DialogueCount > 0, "Original phone did not speak.");
                Require(JsonConvert.SerializeObject(live.CaptureSnapshot()) == baseline, "Uncommitted phone changed live state.");
                transaction.Commit(runtime);
                Require(transaction.IsCommitted && JsonConvert.SerializeObject(live.CaptureSnapshot()) ==
                    JsonConvert.SerializeObject(transaction.State.CaptureSnapshot()), "Phone did not commit VM state.");
                ExpectFailure(() => transaction.Commit(runtime), "Phone committed twice.");
                count++;
            }
            VerifyOfflineAndTimeout();
            Debug.Log("LOVEPLUS_LOVER_INCOMING_TELEPHONE_OK: " + count + " original calls; special dates, offline messages, timeout and commit.");
        }

        private static void VerifyOfflineAndTimeout()
        {
            var start = new LovePlusOriginalCalendarDate(2026, 4, 6, LovePlusOriginalCalendarDateSeed.Id);
            var progression = new LovePlusProgressionState(originalDate: start);
            progression.Relationship(0).SetCharacterType(0);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), start);
            var lover = progression.LoverMode;
            var calendar = new LovePlusLoverCalendar(new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 7),
                new DateTime(2023, 10, 16), 0);
            foreach (var sample in new[]
            {
                (Previous: new DateTime(2026, 4, 6, 23, 0, 0), Now: new DateTime(2026, 4, 8, 9, 0, 0), Priority: 1),
                (Previous: new DateTime(2026, 10, 15, 23, 0, 0), Now: new DateTime(2026, 10, 17, 9, 0, 0), Priority: 2),
                (Previous: new DateTime(2025, 12, 31, 23, 0, 0), Now: new DateTime(2026, 1, 2, 9, 0, 0), Priority: 3)
            })
            {
                var state = new ScenarioGameState();
                var record = new LovePlusLoverDateParentReturn(state);
                record.InitializeNewSave();
                new LovePlusLoverIncomingTelephoneState(state).ObserveClock(sample.Previous);
                var manager = LovePlusLoverTelephoneManagerSession.For(state);
                var day = LovePlusLoverDayState.CreateFresh(sample.Now.Date);
                Require(manager.PollIncoming(state, lover, day, calendar, sample.Now, 0, false) && !manager.IsRinging &&
                    record.TryReadRecentCall(out var priority, out var clock) && priority == sample.Priority &&
                    clock == LovePlusLoverTelephoneManagerSession.NativeClock(sample.Now.Date.AddDays(-1)),
                    "Offline telephone did not publish the original special date.");
                record.ObserveRecentCall(0, 0);
                manager.PollIncoming(state, lover, day, calendar, sample.Now, 1, false);
                Require(record.TryReadRecentCall(out priority, out _) && priority == 0, "Offline message was published twice.");
            }

            var live = new ScenarioGameState();
            new LovePlusLoverDateParentReturn(live).InitializeNewSave();
            var telephone = LovePlusLoverTelephoneManagerSession.For(live);
            var history = new LovePlusLoverIncomingTelephoneState(live);
            var now = new DateTime(2026, 4, 8, 9, 0, 0);
            for (var miss = 1; miss <= 2; miss++)
            {
                telephone.ApplyReturnedManager(new LovePlusLoverDateParentReturn.TelephoneManager { state_44 = 3, incoming_47 = 1 });
                telephone.PollDateFollowup(live, lover, now, miss, false);
                Require(!telephone.IsRinging && history.TryReadInvitationMisses(out var count, out var dateMisses) &&
                    count == (miss == 1 ? 1 : 0) && dateMisses == 0, "Meeting timeout did not advance only its own misses.");
            }
            Require(history.TryReadDailyCounters(out var cooldown, out var dateCooldown, out _) &&
                cooldown >= 2 && cooldown <= 4 && dateCooldown == 0, "Meeting missed twice did not start its original cooldown.");
        }

        private static void ExpectFailure(Action action, string message)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException(message);
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }

        private sealed class Presentation : IScenarioPresentationSink
        {
            public int DialogueCount, ChoiceCount;
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { DialogueCount++; }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { ChoiceCount = choices.Count; }
        }
    }
}
