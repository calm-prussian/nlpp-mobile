using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Original p091 + original selected voice subscenes. Presentation tickets
    // are acknowledged by a headless sink; only actual session input may
    // produce interaction results. Device audio/rendering need separate QA.
    public static class RenewalTutorialOriginalScriptSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if (string.IsNullOrEmpty(root)) root = Path.GetFullPath(Path.Combine(Application.dataPath, "../build/LovePlusContent/v1"));
            var scan = LovePlusExternalContentScanner.ScanPackagesFast(root,
                new[] { LovePlusScenarioPlayerLoader.CatalogPackageId });
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var backgrounds = LovePlusBackgroundDocument.FromJson(File.ReadAllText(
                Path.Combine(root, "backgrounds", "unity_backgrounds_v1.json")));
            var state = new ScenarioGameState();
            var progression = new LovePlusProgressionState();
            var date = progression.Calendar.OriginalDate;
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), date);
            state.WriteNativeValue(0x4749524c, 0);
            LovePlusRenewalKissStatistics.InitializeNewPlayer(state);
            LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            LovePlusRenewalRomanticStatistics.InitializeNewRelationship(state, 0);
            var host = new LovePlusLoverSkinshipHost(state, progression.LoverMode, () => 0, _ =>
                throw new InvalidOperationException("Legacy input path used during original tutorial."));
            var voices = new LovePlusRenewalVoiceCatalog(LovePlusRenewalVoiceCatalog.OriginalInitialRandomState);
            var stages = new List<LovePlusRenewalSkinshipStage>();
            var voiceScenes = 0;
            Action<ulong> voice = token =>
            {
                Replay(LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token), state, host, token);
                voiceScenes++;
            };
            host.ConfigureRenewalPresentation(request =>
            {
                Require(host.Tutorial, "p091 must enter native tutorial mode before requesting input.");
                stages.Add(request.Stage);
                Require(stages.Count <= 20, "Original tutorial repeated without making progress.");
                host.EnterProgress(request.Id);
                Action accepted = () => host.RecordAcceptedInput(request.Id);
                uint result;
                if (request.Stage == LovePlusRenewalSkinshipStage.Touch)
                {
                    var owner = new LovePlusRenewalTouchOwner(0, 0, 0, true, voices);
                    owner.AcceptedInput += accepted;
                    owner.VoiceRequested += voice;
                    owner.Step(0, false, 0, 0, true, true, false);
                    owner.Step(0, false, 0, 0, true, true, false);
                    foreach (var region in new byte[] { 1, 2, 3, 6, 9 })
                    {
                        owner.Step(0, true, region, 0, true, true, false);
                        owner.Step(0, false, 0, 0, true, true, false);
                        owner.Step(2.01, false, 0, 0, true, true, false);
                    }
                    owner.Step(0, false, 0, 0, true, true, false);
                    owner.Step(0, false, 0, 0, true, true, false);
                    Require(owner.IsComplete, "Touch did not finish from its real input/voice/budget path.");
                    host.TutorialTouchResult = owner.Snapshot.TutorialResult;
                    result = owner.Result;
                }
                else if (request.Stage == LovePlusRenewalSkinshipStage.Romantic)
                {
                    var owner = new LovePlusRenewalTutorialRomanticSession(0, 0, 3, voices);
                    owner.AcceptedInput += accepted;
                    owner.VoiceRequested += voice;
                    var regions = new byte[] { 1, 2, 12, 9, 3, 6 };
                    var region = 0; var holding = 0; var release = 0;
                    for (var frame = 0; frame < 620 && !owner.Completed; frame++)
                    {
                        var before = owner.Gauge;
                        if (release > 0)
                        { owner.Step(0.1, false, 0, 0, true, false); release--; holding = 0; }
                        else
                        {
                            owner.Step(0.1, true, regions[region], 9, true, false);
                            // A simulated player changes area when visible gauge
                            // feedback slows, without reading hidden capacities.
                            if (++holding > 2 && owner.Gauge - before < 0.2f)
                            { region = (region + 1) % regions.Length; release = 9; }
                        }
                    }
                    Require(owner.Completed, "Romantic session did not reach its original time boundary.");
                    result = owner.Result;
                }
                else
                {
                    var owner = new LovePlusRenewalTutorialKissSession(0, voices);
                    var input = new LovePlusRenewalKissInput();
                    owner.AcceptedInput += accepted;
                    owner.VoiceRequested += voice;
                    owner.FriendshipChanged += delta => host.AddKissFriendship(request.Id, delta);
                    var inputSeconds = 0.0;
                    var pressed = false;
                    for (var frame = 0; frame < 500 && !owner.Completed; frame++)
                    {
                        if (owner.AcceptingInput) inputSeconds += 0.1;
                        // Visible cue selects its matching model region; the
                        // simulated player times the kiss from cue animation.
                        // Cue4 requires a real two-second lip hold.
                        var region = new byte[] { 1, 10, 11, 3, 3 }[owner.Cue];
                        var held = owner.AcceptingInput && inputSeconds >= (owner.Cue == 4 ? 2.6 : 4.6) &&
                            (owner.Cue == 4 || !pressed);
                        var released = !held && pressed;
                        input.Step(held, released, held || released ? region : (byte)0, 0.1);
                        owner.Step(0.1, input, true, true, false);
                        pressed = held;
                    }
                    Require(owner.Completed && owner.AttemptCount == 1 && owner.TutorialResult == 0,
                        "Timed matching model input must produce the original perfect cue result before finishing.");
                    host.TutorialKissResult = owner.TutorialResult;
                    host.RecordKissAttempts(request.Id, owner.AttemptCount);
                    result = owner.Result;
                }
                host.CompleteProgress(request.Id, result);
            });
            Replay(LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, LovePlusLoverHomeInterruptResolver.TutorialToken),
                state, host, LovePlusLoverHomeInterruptResolver.TutorialToken, progression, new TutorialBackground(backgrounds));
            Require(stages.Contains(LovePlusRenewalSkinshipStage.Touch) && stages.Contains(LovePlusRenewalSkinshipStage.Romantic) &&
                stages.Contains(LovePlusRenewalSkinshipStage.Kiss) && voiceScenes > 0,
                "Original p091 did not execute all three input owners and their selected scene tokens.");
            Require(!host.Tutorial && state.ReadBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag) == 1,
                "Original tutorial did not leave through its script-owned flag and tutorial-end command.");
            Debug.Log("LOVEPLUS_RENEWAL_ORIGINAL_TUTORIAL_OK stages=" + stages.Count + " voiceScenes=" + voiceScenes);
        }

        private static void Replay(LovePlusLoadedScenario loaded, ScenarioGameState state, LovePlusLoverSkinshipHost host,
            ulong token, LovePlusProgressionState tutorialProgression = null, TutorialBackground background = null)
        {
            var sink = new LovePlusScenarioPlayerPresentationSink();
            var commands = LovePlusNativeCommands.CreateDefault(sink, background: background, sceneDataCatalog: loaded.Presentations);
            // These are the same original40238c entries bound by the Demo's
            // secondary voice runtime, not fabricated renewal completion.
            commands.Register(231, _ => ScenarioCommandResult.Completed(0), replace: true);
            commands.Register(250, _ => ScenarioCommandResult.Completed(0), replace: true);
            var runtime = new ScenarioRuntime(state, commands,
                new SceneDataPresentationDispatchHandler(loaded.Presentations, sink), loaded.Scripts)
            { LoverSkinshipHost = host };
            using var control = tutorialProgression != null
                ? new LovePlusLoverSkinshipControlOwner(host.Lover, null, host.SetInterruptEnabled) : null;
            if (control != null)
            {
                // The live 523 handler observes the root Process and its interaction manager.
                var date = tutorialProgression.Calendar.OriginalDate;
                var clock = new DateTime(date.Year, date.Month, date.Day, 12, 0, 0);
                runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(interaction: control);
                runtime.BindScriptClock(clock);
                LovePlusSharedFlagProcessOwners.BindProgression(runtime, tutorialProgression, 0, 0, null);
                LovePlusRelationshipParameterCommands.Bind(runtime, new LovePlusRelationshipParameterCommands.Inputs
                {
                    Lover = host.Lover,
                    Friends = tutorialProgression.Relationship,
                    PlayerState = state
                });
                LovePlusSpotMoodCommands.BindApp(runtime, new LovePlusLoverCalendar(null, clock, host.Lover.GirlId),
                    () => -1, () => false, null);
            }
            var status = runtime.Start(loaded.ScenarioObject, (int)(token & 65535));
            for (var steps = 0; status == ScenarioRuntimeStatus.Suspended && steps < 20000; steps++)
            {
                var ticket = runtime.PendingTicket;
                if (token == LovePlusLoverHomeInterruptResolver.TutorialToken && ticket.Kind == ScenarioTicketKind.Dialogue &&
                    host.InterruptEnabled && state.ReadGlobal(3) == 1)
                {
                    // A real model-region press goes through the production
                    // interrupt decision, never writes script globals directly.
                    host.PersonEyes = new LovePlusRenewalPersonEyes().Read(0);
                    host.TryAcceptTutorialInterrupt(true, 1, true, true);
                }
                Require(ticket.Kind != ScenarioTicketKind.Touch, "Unresolved interaction cannot be acknowledged by a presentation sink.");
                status = runtime.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice ? ticket.EncodeChoiceIndex(0) : 0);
            }
            if (status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Original scene " + token.ToString("x16") + " stopped at " + runtime.CurrentBlockLabel + " status=" + status + " pending=" + runtime.PendingTicket?.Kind +
                    " globals3/4=" + state.ReadGlobal(3) + "/" + state.ReadGlobal(4), runtime.Error);
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }

        private sealed class TutorialBackground : IScenarioBackgroundSink, IScenarioOriginalBackgroundIdentitySource
        {
            private readonly LovePlusBackgroundDocument document;
            private readonly LovePlusBackgroundRuntimeState state = new LovePlusBackgroundRuntimeState(0, 0, 0, 0);
            public int CurrentRawBackground { get; private set; } = -1;
            public int CurrentBackgroundOverride { get; private set; } = -1;

            public TutorialBackground(LovePlusBackgroundDocument document) => this.document = document;

            public void SetBackground(uint selector, uint optionMask0, uint optionMask1)
            {
                if (selector == uint.MaxValue || selector == ushort.MaxValue)
                {
                    CurrentRawBackground = CurrentBackgroundOverride = -1;
                    return;
                }
                Require(document.TryResolve(selector, optionMask0, optionMask1, document.default_context_mask, state, out var background),
                    "Original tutorial background could not be resolved for selector " + selector + ".");
                var id = background.Resource.background_id;
                CurrentRawBackground = unchecked((short)id);
                CurrentBackgroundOverride = LovePlusReviewedStateQueryCommands.RawBackgroundOverride(selector, id);
            }
        }
    }
}
