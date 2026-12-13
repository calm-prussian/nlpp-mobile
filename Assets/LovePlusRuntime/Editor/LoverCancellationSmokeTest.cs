using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverCancellationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_cancellation_native.json")));
            VerifyMail(proof);
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var cases = 0;
            foreach (var row in proof["cancellations"])
            {
                var status = (byte)row["before_status"];
                if (status == 6) continue; //Already-executed records cannot be chosen by the player menu.
                var game = new ScenarioGameState();
                new LovePlusLoverStatisticsState(game).InitializeNewSave();
                game.WriteNativeValue(LovePlusLoverStatisticsState.ClockCounterF4Key, 123);
                var progression = new LovePlusProgressionState();
                var girl = (uint)row["girl"];
                progression.Relationship(girl).SetCharacterType((int)row["character"]);
                progression.LoverMode.CompleteConfession((int)girl, progression.Relationship(girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                progression.LoverMode.ApplyClockFeeling(240);
                var snapshot = progression.LoverMode.Appointments.CaptureSnapshot();
                for (var slot = 0; slot < 4; slot++)
                {
                    snapshot.records[slot].date = new DateTime(2012, 4, 15, 12, 0, 0).ToString("O"); snapshot.records[slot].native_empty_date_known=false;
                    snapshot.records[slot].spot = 201 + slot;
                    snapshot.records[slot].status = status;
                    snapshot.records[slot].flags = (byte)(0xa0 + slot);
                }
                progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(snapshot));
                var mail = progression.FriendMode.Communications.Receive((int)girl, 0, 0, 0, 0, 237);
                var beforeGame = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var beforeAppointments = JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot());
                foreach (var busy in new[] { false, true })
                {
                    var call = new LovePlusLoverCancellationTransaction(game, progression,
                        new DateTime(2012, 4, 9, 18, 0, 0), busy);
                    Require(call.Token == (busy ? 0x1000470006000000UL : Convert.ToUInt64((string)row["token"], 16)),
                        "Original cancellation token differs");
                    var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, call.Token);
                    var sink = new Presentation();
                    var commands = LovePlusNativeCommands.CreateDefault(sink, sceneDataCatalog: route.Presentations);
                    commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Cancel fallback " + fallback.FunctionId);
                    var runtime = new ScenarioRuntime(call.State, commands,
                        new SceneDataPresentationDispatchHandler(route.Presentations, sink), route.Scripts);
                    call.Configure(commands, runtime, new LovePlusFriendSpotVisitContext(
                        new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id),
                        mode: 1, lover: progression.LoverMode, nativeDateContextPresent: false));
                    var run = runtime.Start(route.ScenarioObject, 0);
                    for (var step = 0; run == ScenarioRuntimeStatus.Suspended && step < 10000; step++)
                        run = runtime.Resume(runtime.PendingTicket, 1);
                    Require(run == ScenarioRuntimeStatus.Completed, "Original cancel script failed: " + runtime.Error);
                    Require(JsonConvert.SerializeObject(game.CaptureSnapshot()) == beforeGame &&
                        JsonConvert.SerializeObject(progression.LoverMode.Appointments.CaptureSnapshot()) == beforeAppointments,
                        "Uncommitted cancellation changed live state");
                    if (busy)
                    {
                        Require(!call.Cancelled && JsonConvert.SerializeObject(call.Appointments.CaptureSnapshot()) == beforeAppointments &&
                            call.State.ReadNativeValue(LovePlusLoverStatisticsState.ClockCounterF4Key) == 123,
                            "Busy route cancelled appointment or reset clock");
                        continue;
                    }
                    for (var slot = 0; slot < 4; slot++)
                    {
                        var record = call.Appointments.Record(slot);
                        Require(record.Status == (byte)row["statuses"][slot] && record.Flags == (byte)row["flags"][slot] &&
                            record.Spot == (short)row["spots"][slot], "Original cancellation record differs");
                    }
                    Require(call.State.ReadNativeValue(LovePlusLoverStatisticsState.ClockCounterF4Key) == (uint)row["clock_f4"] &&
                        new LovePlusLoverStatisticsState(call.State).TryReadCancelledCallPreviousClock(out var previousClock) &&
                        previousClock == (uint)row["clock_f8"] &&
                        new LovePlusLoverMailDateEffects(call.State).TryReadDateReplyEnabled(mail, out var enabled) && !enabled,
                        "Original cancellation clock/mail cleanup differs");
                    //Commit after both isolated routes were evaluated below.
                    var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                        LovePlusSaveCodec.Capture(progression, call.State, 1))));
                    Require(new LovePlusLoverMailDateEffects(loaded.ScenarioState).TryReadDateReplyEnabled(
                        loaded.Progression.FriendMode.Communications.Mail[0], out enabled) && !enabled,
                        "Mail cleanup lost on save/load");
                    cases++;
                }
                var commit = new LovePlusLoverCancellationTransaction(game, progression, new DateTime(2012,4,9,18,0,0), false);
                var loadedRoute = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, commit.Token);
                var finalCommands = LovePlusNativeCommands.CreateDefault(new Presentation(), sceneDataCatalog: loadedRoute.Presentations);
                var finalRuntime = new ScenarioRuntime(commit.State, finalCommands,
                    new SceneDataPresentationDispatchHandler(loadedRoute.Presentations, new Presentation()), loadedRoute.Scripts);
                commit.Configure(finalCommands, finalRuntime, new LovePlusFriendSpotVisitContext(
                    new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id), mode:1,
                    lover:progression.LoverMode, nativeDateContextPresent:false));
                var finalStatus = finalRuntime.Start(loadedRoute.ScenarioObject, 0);
                while (finalStatus == ScenarioRuntimeStatus.Suspended) finalStatus = finalRuntime.Resume(finalRuntime.PendingTicket, 1);
                Require(finalStatus == ScenarioRuntimeStatus.Completed, "Commit cancellation script failed");
                commit.Commit(finalRuntime);
                Require(!progression.LoverMode.Appointments.HasDate, "Completed cancellation retained appointment");
                var afterCommit = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var rejected = false;
                try { commit.Commit(finalRuntime); } catch (InvalidOperationException) { rejected = true; }
                Require(rejected && JsonConvert.SerializeObject(game.CaptureSnapshot()) == afterCommit, "Duplicate cancellation commit changed state");
            }
            Debug.Log("LOVEPLUS_LOVER_CANCELLATION_OK original calls=" + cases + "; busy/abort/commit/save; mail70 + visit20 ARM cases.");
        }

        private static void VerifyMail(JObject proof)
        {
            var fresh = new ScenarioGameState();
            LovePlusLoverDateMailRequests.InitializeNewSave(fresh);
            var bank = LovePlusLoverDateMailRequests.FromGameState(fresh);
            var newEffects = new LovePlusLoverMailDateEffects(fresh);
            newEffects.InitializeNewSave();
            Require(bank.Count == (int)proof["initialized"]["normal_count"] &&
                bank.Category == (byte)proof["initialized"]["category"] &&
                newEffects.TryReadSpecialVisitCount(out var initializedCount) &&
                initializedCount == (byte)proof["initialized"]["special_visit_count"],
                "Original new-player mail defaults differ");
            foreach (var row in proof["clear"])
            {
                var expected = (byte)row["before"];
                if (LovePlusLoverMailDateEffects.ClearsDateReplyState((int)row["id"])) expected &= 0xfb;
                Require(expected == (byte)row["after"], "Original mail cleanup range differs");
            }
            foreach (var row in proof["visits"])
            {
                var game = new ScenarioGameState();
                var effects = new LovePlusLoverMailDateEffects(game);
                var visits = new LovePlusLoverDateLocationVisits.Snapshot { roots = row["roots"].ToObject<short[]>() };
                Require(!effects.RecordDateVisits(visits) && !effects.TryReadSpecialVisitCount(out _), "Legacy mail counter became zero");
                effects.ObserveSpecialVisitCount((byte)row["before"]);
                Require(effects.RecordDateVisits(visits) && effects.TryReadSpecialVisitCount(out var count) && count == (byte)row["after"],
                    "Original special-location saturation differs");
            }
            var state = new ScenarioGameState();
            var owner = new LovePlusLoverMailDateEffects(state);
            var communications = new LovePlusFriendModeCommunications();
            var mail = communications.Receive(0, 0, 0, 0, 0, 237);
            owner.ClearDateReplyState(communications.Mail);
            Require(owner.TryReadDateReplyEnabled(mail, out var enabled) && !enabled && !mail.IsReplyWindowClosed,
                "Date cleanup was confused with reply-window state");
            communications.Delete(mail.Id);
            var replacement = communications.Receive(0, 0, 0, 0, 0, 237);
            Require(!owner.TryReadDateReplyEnabled(replacement, out _), "Recycled mail inherited previous cleanup");
        }

        private static void Require(bool value, string message)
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
