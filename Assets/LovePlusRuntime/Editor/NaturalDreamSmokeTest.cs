using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Explicit component fixtures using real eligibility, scripts and VM.</summary>
    public static class NaturalDreamSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_NATURAL_DREAM_OK");
        }

        public static void RunAll()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
            var scripts = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var gallery = LovePlusDreamGalleryCatalog.LoadResource();
            var entry = gallery.RequireEntry("dream:0:0");
            WriteEligibilityFixtures(root, gallery);
            var observations = new List<object>();
            foreach (var outcome in new[] { "correct", "wrong", "silence", "cancel", "fault" })
            {
                var progression = new LovePlusProgressionState(originalDate:
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var live = new ScenarioGameState();
                var resolver = new LovePlusFriendScheduleEventResolver(LovePlusFriendConditionDatabase.LoadFromResources());
                var abilities = new LovePlusPlayerAbilityState(live);
                abilities.InitializeOriginalDefaults();
                FriendOriginalComponentFixture.Introduce(live, 0);
                progression.Relationship(0).SetNativeCandidateScores(249, 0);
                Require(resolver.ResolveSleepDream(progression, live, abilities, 1) == null, "Below native stage cannot enter dream.");
                progression.Relationship(0).SetNativeCandidateScores(250, 0);
                var selected = resolver.ResolveSleepDream(progression, live, abilities, 1);
                Require(selected?.Token == entry.Token, "Original condition_042 selects wedding at stage 18.");
                var story = new LovePlusStoryModeState();
                story.BeginOpening();
                story.CompleteOpening();
                // Explicit saved boundary fixture, not a claim of a naturally
                // played save. Selection above uses the complete original graph.
                var completedGrades = new[] { 2, 2, 1, 3 };
                progression.FriendScheduleHistory.StageCompletedDay(progression.Calendar.Day, completedGrades);
                LovePlusNaturalDreamTransaction.DeferDayAdvance(live, progression.Calendar.Day);
                story.BeginDayBoundaryEvent(selected);
                var pending = Save(progression, live, story);
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(pending));
                progression = restored.Progression;
                live = restored.ScenarioState;
                story = restored.StoryMode;
                Require(Save(progression, live, story) == pending && progression.Calendar.Day == 0,
                    "Pending dream survives restore without advancing the day.");
                Require(progression.FriendScheduleHistory.PendingDay == 0 &&
                    progression.FriendScheduleHistory.ReadPreviousGrades(0).SequenceEqual(new[] { 5, 5, 5, 5 }),
                    "Pending dream retains the completed day separately from the still-current previous owner.");
                var scheduler = new LovePlusStoryModeSession(progression, live, story,
                    LovePlusStoryModeDemoContent.Create(), resolver);
                Require(scheduler.CurrentExecutingEvent.Token == selected.Token, "Restore retains exact selected dream root.");
                var progress = new LovePlusDreamGalleryProgress(gallery);
                var before = JsonConvert.SerializeObject(live.CaptureSnapshot());
                using (var transaction = new LovePlusNaturalDreamTransaction(live, entry, progression.Calendar.Day))
                {
                    var completed = RunOriginalWedding(scan, scripts, entry, transaction, outcome);
                    Require(JsonConvert.SerializeObject(live.CaptureSnapshot()) == before, "VM writes stay private before completion.");
                    Require(!progress.MergeFrom(live) && !progress.IsUnlocked(entry), "Uncommitted opening history cannot unlock gallery.");
                    if (completed)
                    {
                        transaction.Commit();
                        Require(transaction.Committed && live.ReadBitFlag(entry.UnlockHistoryId) == 1, "Normal completion commits original history.");
                        scheduler.CompleteScheduledEvent();
                        Require(progression.Calendar.Day == 1 && story.Phase == LovePlusStoryModePhase.Planning,
                            "Only successful completion advances exactly one day and creates the next schedule.");
                        Require(!LovePlusNaturalDreamTransaction.HasDeferredDayAdvance(live), "Deferred owner consumed once.");
                        Require(progression.FriendScheduleHistory.PendingDay == -1 &&
                            progression.FriendScheduleHistory.ReadPreviousGrades(1).SequenceEqual(completedGrades),
                            "Real dream VM completion publishes the pending schedule exactly at deferred day advance.");
                        Require(LovePlusFriendTimeFlags.IsEnabled(live, 0x01000005, 7, 23) &&
                            !LovePlusFriendTimeFlags.IsEnabled(live, 0x01000005, 8, 0), "Window belongs to sleep day, not next day.");
                        Require(progress.MergeFrom(live) && progress.IsNew(entry), "First natural completion unlocks NEW.");
                        progress.MarkRead(entry);
                        Require(!progress.MergeFrom(live) && !progress.IsNew(entry), "Repeated merge cannot recreate NEW.");
                        var after = Save(progression, live, story);
                        var again = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(after));
                        Require(Save(again.Progression, again.ScenarioState, again.StoryMode) == after,
                            "Completed history/window/next-day schedule survive full save roundtrip.");
                        Require(again.Progression.FriendScheduleHistory.ReadPreviousGrades(1).SequenceEqual(completedGrades),
                            "Copied previous-day grades survive another full save/load after the dream.");
                        Require(resolver.ResolveSleepDream(progression, live, new LovePlusPlayerAbilityState(live), 1) == null,
                            "Original history suppresses repeated natural dream.");
                    }
                    else
                    {
                        transaction.Dispose();
                        scheduler.AbortScheduledEvent("Injected " + outcome);
                        var retry = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(Save(progression, live, story)));
                        retry.StoryMode.RecoverToPlanning();
                        Require(retry.StoryMode.PendingFollowupEvent.Token == entry.Token && retry.Progression.Calendar.Day == 0 &&
                            retry.ScenarioState.ReadBitFlag(entry.UnlockHistoryId) == 0 &&
                            LovePlusNaturalDreamTransaction.HasDeferredDayAdvance(retry.ScenarioState),
                            "Cancel/fault restore keeps retry root, sleep day, and no partial history.");
                        Require(retry.Progression.FriendScheduleHistory.PendingDay == 0 &&
                            retry.Progression.FriendScheduleHistory.ReadPreviousGrades(0).SequenceEqual(new[] { 5, 5, 5, 5 }),
                            "Cancelled or faulted dream cannot publish or lose the pending completed-day grades.");
                    }
                }
                observations.Add(new { outcome, day = progression.Calendar.Day, phase = story.Phase.ToString(),
                    history = live.ReadBitFlag(entry.UnlockHistoryId), unlocked = progress.IsUnlocked(entry) });
            }
            VerifyCommitConflict(entry);
            var output = Path.Combine(root, "build/natural-dream");
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            {
                scope = "Explicit stage-18 component fixtures; original condition graph and wedding VM, not a real original save",
                cases = observations
            }, Formatting.Indented));
        }

        private static bool RunOriginalWedding(LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog, LovePlusDreamGalleryEntry entry,
            LovePlusNaturalDreamTransaction transaction, string outcome)
        {
            var state = transaction.State;
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, entry.Token);
            loaded.Presentations.ResetPresentationCursors();
            var visual = new DreamWeddingPlaybackSmokeTest.ControlledPresentation();
            using var dream = new LovePlusDreamSession(entry.Token, visual);
            var commands = LovePlusNativeCommands.CreateDefault(visual, audio: visual, screen: visual,
                sceneDataCatalog: loaded.Presentations, createAllWaitTicket: dream.CreateAllWaitTicket);
            LovePlusDreamGalleryReplayContext.ConfigureCommands(commands, dream);
            commands.CompatibilityFallbackApplied += (_, fallback) =>
                throw new InvalidOperationException("Unimplemented dream command " + fallback.FunctionId);
            if (outcome == "fault") commands.Register(439,
                _ => throw new InvalidOperationException("Injected dream presentation failure"), replace: true);
            var runtime = new ScenarioRuntime(state, commands,
                new SceneDataPresentationDispatchHandler(loaded.Presentations, visual), loaded.Scripts);
            transaction.BindSharedFlags(runtime);
            var hits = 0;
            runtime.NativeCommandExecuted += (context, result) =>
            { if (context.Operation.function_id == 448 && result.ReturnValue == 1) hits++; };
            var status = runtime.Start(loaded.ScenarioObject, entry.EntrySelector);
            Require(state.ReadBitFlag(entry.UnlockHistoryId) == 1, "Original script opening writes its history before yielding.");
            if (outcome == "cancel") return false;
            var answered = 0;
            long timerId = -1;
            double timerDeadline = 0;
            for (var frame = 0; status == ScenarioRuntimeStatus.Suspended && frame < 20000; frame++)
            {
                visual.Advance(1.0 / 60);
                dream.Advance(1.0 / 60);
                if (dream.TouchEnabled) dream.SubmitTouch(hits == 0 ? 149 : 70, hits == 0 ? 17 : -12);
                if (dream.SpeechResultRequested && dream.TextInputAttempt != answered && outcome != "silence")
                { dream.SubmitSpeechResult(outcome == "wrong" ? 0 : 2); answered = dream.TextInputAttempt; }
                var ticket = runtime.PendingTicket;
                bool done;
                switch (ticket.Kind)
                {
                    case ScenarioTicketKind.Timer:
                        if (timerId != ticket.Id) { timerId = ticket.Id; timerDeadline = visual.Elapsed + ticket.Payload / 1000.0; }
                        done = visual.Elapsed >= timerDeadline; break;
                    case ScenarioTicketKind.Dialogue: done = !visual.IsBusy; break;
                    case ScenarioTicketKind.Platform: done = dream.IsComplete(ticket); break;
                    case ScenarioTicketKind.Audio: done = visual.IsComplete(ticket); break;
                    default: throw new InvalidOperationException("Unexpected natural dream suspension " + ticket);
                }
                if (done) status = runtime.Resume(ticket);
            }
            if (outcome == "fault")
            {
                Require(status == ScenarioRuntimeStatus.Faulted, "Injected failure must fault the real VM.");
                return false;
            }
            Require(status == ScenarioRuntimeStatus.Completed && dream.EndCommandObserved,
                "Natural wedding must complete: " + runtime.Error);
            return true;
        }

        private static void WriteEligibilityFixtures(string root, LovePlusDreamGalleryCatalog gallery)
        {
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var directory = Path.Combine(root, "build/natural-dream/eligibility");
            Directory.CreateDirectory(directory);
            var observations = new List<object>();
            var codes = new[] { "tkn", "kby", "ang" };
            for (var girl = 0; girl < 3; girl++)
            foreach (var variant in new[] { "below-stage", "eligible", "already-seen" })
            {
                var progression = new LovePlusProgressionState(originalDate:
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var state = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(state);
                abilities.InitializeOriginalDefaults();
                FriendOriginalComponentFixture.Introduce(state, girl);
                progression.Relationship((uint)girl).SetNativeCandidateScores(variant == "below-stage" ? 249 : 250, 0);
                var entry = gallery.RequireEntry("dream:" + girl + ":0");
                if (variant == "already-seen") state.WriteBitFlag(entry.UnlockHistoryId, 1);
                var query = "condition_042" + codes[girl] + "_dream_friend";
                var context = new LovePlusFriendConditionContext(progression, state, abilities, 1, 3, 0, -1);
                var eligible = database.Evaluate(query, context.Evaluate).Any(row => row.Token == entry.Token);
                Require(eligible == (variant == "eligible"), "Original Friend eligibility fixture differs");
                var snapshot = "girl-" + girl + "-" + variant + ".json";
                File.WriteAllText(Path.Combine(directory, snapshot), Save(progression, state, new LovePlusStoryModeState()));
                observations.Add(new { girl, variant, query, token = entry.Token.ToString("x16"), snapshot, eligible });
            }
            File.WriteAllText(Path.Combine(directory, "report.json"), JsonConvert.SerializeObject(new
            { scope = "Explicit original-condition component inputs, not a naturally played save", observations }, Formatting.Indented));
        }

        private static void VerifyCommitConflict(LovePlusDreamGalleryEntry entry)
        {
            var live = new ScenarioGameState();
            using var transaction = new LovePlusNaturalDreamTransaction(live, entry, 0);
            transaction.State.WriteBitFlag(entry.UnlockHistoryId, 1);
            live.WriteGlobal(10, 99);
            var rejected = false;
            try { transaction.Commit(); } catch (InvalidOperationException) { rejected = true; }
            Require(rejected && live.ReadGlobal(10) == 99 && live.ReadBitFlag(entry.UnlockHistoryId) == 0,
                "Concurrent live mutation must reject publication instead of overwriting it.");
        }

        private static string Save(LovePlusProgressionState progression, ScenarioGameState state, LovePlusStoryModeState story) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, storyMode: story));

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
