using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>
    /// Runs the packaged original t042 object 0 through the real VM and Dream
    /// handlers. Only presentation clocks and player input are test doubles.
    /// No-input touch remains pending in the original script; after observing
    /// that boundary the test supplies legal touches to complete the route.
    /// </summary>
    public static class DreamWeddingPlaybackSmokeTest
    {
        private const uint DreamFlag = 0x940008ad;
        private const uint WindowFlag = 0x01000005;
        private const double FrameSeconds = 1.0 / 60;
        private const int RejectedTouchFrames = 180;
        private static readonly HashSet<uint> ExpectedCommands = new HashSet<uint>
        {
            1, 5, 9, 10, 12, 13, 21, 76, 81, 82,
            439, 440, 441, 442, 444, 445, 446, 447, 448,
            452, 453, 454, 455, 456, 457, 459, 460, 473
        };

        [MenuItem("LovePlus/Verify Original Wedding Dream Playback")]
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_DREAM_WEDDING_PLAYBACK_OK cases=9");
        }

        public static void RunWaitTimeFromCommandLine()
        {
            VerifyWaitTimeArity();
            Debug.Log("LOVEPLUS_DREAM_WAIT_TIME_OK");
        }

        public static void RunAll()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "original content scan");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var entry = LovePlusDreamGalleryCatalog.LoadResource().RequireEntry("dream:0:0");
            Require(entry.Token == LovePlusDreamSession.ManakaWeddingToken, "wedding catalog token");
            VerifyUnsupportedToken();
            VerifyWaitTimeArity();
            var observations = new List<object>();
            foreach (var speech in new[] { "correct", "wrong", "timeout" })
            foreach (var touch in new[] { "hit", "outside-then-hit", "no-input-then-hit" })
                observations.Add(RunCase(scan, catalog, entry, speech, touch));
            var folder = Path.Combine(root, "build/dream-wedding-playback");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "report.json"), JsonConvert.SerializeObject(new
            {
                schema = "loveplus-dream-wedding-playback-smoke-v1",
                scope = "Original script and VM; deterministic presentation clocks/input. Not original GPU/audio parity.",
                touch_no_input = "Original script has no automatic touch timeout. Each negative case waits 180 frames, then receives legal input.",
                cases = observations
            }, Formatting.Indented));
        }

        private static void VerifyWaitTimeArity()
        {
            using var dream = new LovePlusDreamSession(LovePlusDreamSession.ManakaWeddingToken, new ControlledPresentation());
            var commands = LovePlusNativeCommands.CreateDefault(null);
            LovePlusDreamGalleryReplayContext.ConfigureCommands(commands, dream);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var call = LoverDateScriptSmokeTest.Call(5, 8000, 173);
            var script = NativeAsyncRegistrationSmokeTest.Program(call);
            call.source_offsets = new[] { 0x013a };
            script.route = new ScenarioDispatchRoute { dispatch_route_high = 0x14002a00, dispatch_route_low = 0 };
            uint observedArity = 0;
            runtime.NativeCommandExecuted += (_, result) => observedArity = result.ReturnValue;
            Require(runtime.Start(script) == ScenarioRuntimeStatus.Suspended &&
                runtime.PendingTicket.Kind == ScenarioTicketKind.Timer &&
                runtime.PendingTicket.Payload == 173 && observedArity == 2,
                "The dream wait must use the last pushed duration and preserve the original argc.");
            Require(runtime.Resume(runtime.PendingTicket, 99) == ScenarioRuntimeStatus.Completed,
                "The dream's registered timer did not resume.");
        }

        private static object RunCase(LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog, LovePlusDreamGalleryEntry entry,
            string speechPolicy, string touchPolicy)
        {
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, entry.Token);
            Require(loaded.Entry.id == "script/t042" && loaded.ScenarioObject.index == 0,
                "original t042 object 0 route");
            loaded.ScenarioObject.RequireEntryBySelector(0);
            loaded.Presentations.ResetPresentationCursors();

            var main = new ScenarioGameState();
            main.WriteGlobal(17, 123);
            main.WriteBitFlag(0x94000001, 1);
            main.WriteNativeValue(0xabc123, 77);
            var progression = new LovePlusProgressionState(originalDate:
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var before = Save(progression, main);
            var state = LovePlusDreamGalleryReplayContext.CreateState(entry);
            Require(!ReferenceEquals(main, state), "replay must own independent state");
            // This legacy clock must not substitute for the standalone VM's
            // absent Player+24 and its original Process mode zero.
            LovePlusFriendTimeFlags.SetClock(state, 41, 22);
            Require(state.ReadBitFlag(DreamFlag) == 0 &&
                !LovePlusFriendTimeFlags.IsEnabled(state, WindowFlag), "clean replay state");

            var visual = new ControlledPresentation();
            using var dream = new LovePlusDreamSession(entry.Token, visual);
            var commands = LovePlusNativeCommands.CreateDefault(visual, audio: visual, screen: visual,
                sceneDataCatalog: loaded.Presentations, createAllWaitTicket: dream.CreateAllWaitTicket);
            LovePlusDreamGalleryReplayContext.ConfigureCommands(commands, dream);
            commands.CompatibilityFallbackApplied += (_, fallback) =>
                throw new InvalidOperationException("Unexpected development fallback " + fallback.FunctionId);
            var runtime = new ScenarioRuntime(state, commands,
                new SceneDataPresentationDispatchHandler(loaded.Presentations, visual), loaded.Scripts);
            var commandCounts = new Dictionary<uint, int>();
            var speechResults = new List<uint>();
            var dialogueRecords = new List<int>();
            var touchHits = 0;
            var touchMisses = 0;
            var historyWrites = 0;
            var windowWrites = 0;
            var speechSubmitted = false;
            var negativeTouchFrames = 0;
            var negativeTouchChecked = touchPolicy == "hit";
            var allWaitSuspensions = 0;
            var shortenedOpeningWaits = 0;
            state.BitFlagWritten += (id, value) =>
            {
                Require(id == DreamFlag && value == 1, "unexpected original wedding history write");
                historyWrites++;
            };
            runtime.NativeCommandStarted += context =>
            {
                var id = checked((uint)context.Operation.function_id);
                Require(ExpectedCommands.Contains(id), "unreviewed wedding command " + id);
                Require(ReferenceEquals(context.GameState, state), "command state ownership");
            };
            runtime.NativeCommandExecuted += (context, result) =>
            {
                var id = checked((uint)context.Operation.function_id);
                commandCounts[id] = commandCounts.TryGetValue(id, out var count) ? count + 1 : 1;
                if (id == 5)
                {
                    var opening = context.Arguments[0] == 8000 && context.Operation.source_offsets.Contains(0x013a);
                    Require(result.IsSuspended && result.Ticket.Payload == (opening ? 4000u : context.Arguments[0]),
                        "only the wedding opening wait is shortened from 8000ms to 4000ms");
                    if (opening) shortenedOpeningWaits++;
                }
                if (id == 453) speechSubmitted = false;
                if (id == 454) speechResults.Add(result.ReturnValue);
                if (id == 448)
                {
                    if (result.ReturnValue == 1) touchHits++;
                    else { Require(result.ReturnValue == 0, "touch query result"); touchMisses++; }
                }
                if (id == 1)
                {
                    Require(result.IsSuspended, "cmdAllWait must use the real Dream barrier");
                    allWaitSuspensions++;
                }
                if (id == 81)
                {
                    Require(context.Arguments.SequenceEqual(new uint[] { 7, WindowFlag }), "original time-window operands");
                    windowWrites++;
                }
            };
            runtime.OperationExecuting += operation =>
            {
                if (operation.op == "dispatch_id") dialogueRecords.Add(operation.dispatch_id);
            };

            var status = runtime.Start(loaded.ScenarioObject, 0);
            var frames = 0;
            long timedTicket = -1;
            double ticketDeadline = 0;
            while (status == ScenarioRuntimeStatus.Suspended && frames++ < 20000)
            {
                visual.Advance(FrameSeconds);
                dream.Advance(FrameSeconds);
                if (dream.TouchEnabled)
                {
                    if (!negativeTouchChecked)
                    {
                        if (touchPolicy == "outside-then-hit") dream.SubmitTouch(10000, 10000);
                        negativeTouchFrames++;
                        Require(touchHits == 0, "outside/no input must not advance the original touch branch");
                        if (negativeTouchFrames >= RejectedTouchFrames)
                        {
                            Require(touchMisses > 0 && !dream.EndCommandObserved &&
                                speechResults.Count == 0, "no automatic touch timeout or premature success");
                            negativeTouchChecked = true;
                        }
                    }
                    else if (touchHits < 2)
                    {
                        if (touchHits == 0) dream.SubmitTouch(149, 17);
                        else dream.SubmitTouch(70, -12);
                    }
                }
                if (dream.SpeechListening && !speechSubmitted && speechPolicy != "timeout")
                {
                    dream.SubmitSpeechResult(speechPolicy == "correct" ? 2 : 0);
                    speechSubmitted = true;
                }

                var ticket = runtime.PendingTicket;
                Require(ticket != null, "VM suspended without a ticket");
                bool complete;
                if (ticket.Kind == ScenarioTicketKind.Timer)
                {
                    if (ticket.Id != timedTicket)
                    {
                        timedTicket = ticket.Id;
                        ticketDeadline = visual.Elapsed + ticket.Payload / 1000.0;
                    }
                    complete = visual.Elapsed >= ticketDeadline;
                }
                else if (ticket.Kind == ScenarioTicketKind.Dialogue)
                    complete = !visual.IsBusy;
                else if (ticket.Kind == ScenarioTicketKind.Platform)
                    complete = dream.IsComplete(ticket);
                else if (ticket.Kind == ScenarioTicketKind.Audio)
                    complete = visual.IsComplete(ticket);
                else
                    throw new InvalidOperationException("Unreviewed wedding suspension " + ticket);
                if (complete) status = runtime.Resume(ticket);
            }
            Require(status == ScenarioRuntimeStatus.Completed,
                speechPolicy + "/" + touchPolicy + " failed: " + status + " " + runtime.Error +
                " block=" + runtime.CurrentBlockLabel + " ticket=" + runtime.PendingTicket);
            Require(dream.EndCommandObserved && visual.Starts == 1 && visual.Nexts == 1 && visual.Wakeups == 1,
                "original Dream start/next/wakeup/end lifecycle");
            Require(touchHits == 2 && negativeTouchChecked, "both original touch branches reached");
            Require(shortenedOpeningWaits == 1, "exactly one wedding opening wait is adapted");
            Require(historyWrites == 1 && windowWrites == 1 && state.ReadBitFlag(DreamFlag) == 1,
                "original native76 and native81 ran on isolated state");
            Require(LovePlusFriendTimeFlags.IsEnabled(state, WindowFlag, 7, 23, mode: 0) &&
                !LovePlusFriendTimeFlags.IsEnabled(state, WindowFlag, 8, 0, mode: 0) &&
                !LovePlusFriendTimeFlags.IsEnabled(state, WindowFlag),
                "The seven-day window did not use the standalone Process's zero day and mode.");
            Require(before == Save(progression, main) && main.ReadBitFlag(DreamFlag) == 0 &&
                !LovePlusFriendTimeFlags.IsEnabled(main, WindowFlag), "main save changed during replay");
            Require(allWaitSuspensions > 10 && visual.AudioCalls > 0 && visual.VoiceCalls > 0,
                "presentation and audio barriers exercised");
            Require(dialogueRecords.Contains(4) && dialogueRecords.Contains(5) && dialogueRecords.Contains(47),
                "touch dialogue and original last line reached");
            if (speechPolicy == "correct")
                Require(speechResults.SequenceEqual(new uint[] { 3 }) &&
                    dialogueRecords.Contains(20) && !dialogueRecords.Contains(19), "ASR correct branch");
            else if (speechPolicy == "wrong")
                Require(speechResults.SequenceEqual(new uint[] { 1, 1, 1 }) &&
                    dialogueRecords.Contains(19) && !dialogueRecords.Contains(20), "ASR wrong-word three-retry branch");
            else
                Require(speechResults.Count == 450 && speechResults.Count(value => value == 99) == 3 &&
                    speechResults.All(value => value == 0 || value == 99) &&
                    dialogueRecords.Contains(19) && !dialogueRecords.Contains(20), "ASR no-input timeout branch");
            dream.Dispose();
            Require(!dream.TouchEnabled && !dream.SpeechListening && !visual.MouthPlaying && !visual.Hint,
                "Dream cleanup after original completion");
            return new
            {
                speech = speechPolicy, touch = touchPolicy, frames, steps = runtime.ExecutedSteps,
                touchHits, touchMisses, negativeTouchFrames, speechResults, historyWrites, windowWrites,
                mainSaveUnchanged = true, dialogueRecords, commandCounts,
                presentationActions = visual.Actions, visual.VoiceCalls, visual.AudioCalls
            };
        }

        private static void VerifyUnsupportedToken()
        {
            try
            {
                using var unsupported = new LovePlusDreamSession(0x14002a00ffff0000UL, new ControlledPresentation());
                throw new InvalidOperationException("Unsupported dream token silently started");
            }
            catch (NotSupportedException) { }
        }

        private static string Save(LovePlusProgressionState progression, ScenarioGameState state) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch));

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Wedding Dream smoke: " + message);
        }

        internal sealed class ControlledPresentation : ILovePlusDreamInteractionPresentation, IScenarioPresentationSink,
            IScenarioVoiceSequenceSink, IScenarioAudioSink, IScenarioScreenSink, IScenarioTicketCompletionSource
        {
            private readonly Dictionary<long, double> audioTickets = new Dictionary<long, double>();
            private double busyUntil;
            private double voiceUntil;
            private double soundUntil;
            public double Elapsed { get; private set; }
            public bool IsBusy => Elapsed < Math.Max(busyUntil, Math.Max(voiceUntil, soundUntil));
            public int Starts { get; private set; }
            public int Nexts { get; private set; }
            public int Wakeups { get; private set; }
            public int VoiceCalls { get; private set; }
            public int AudioCalls { get; private set; }
            public bool MouthPlaying { get; private set; }
            public bool Hint { get; private set; }
            public List<int> Actions { get; } = new List<int>();
            public void Advance(double seconds) => Elapsed += seconds;
            private void Busy(double seconds) => busyUntil = Math.Max(busyUntil, Elapsed + seconds);
            public void Start() { Starts++; Busy(.2); }
            public void Next() { Nexts++; Busy(.2); }
            public void Wakeup() { Wakeups++; Busy(.2); }
            public void SetAction(int selector, uint durationMilliseconds)
            { Actions.Add(selector); Busy(durationMilliseconds / 1000.0); }
            public void SetEye(int expression) => Require(expression >= 0 && expression <= 5, "eye selector");
            public void SetMouth(int expression) => Require(expression >= 0 && expression <= 5, "mouth selector");
            public void SetMouthPlaying(bool enabled) => MouthPlaying = enabled;
            public void SetTouchHint(bool enabled, float x, float y) => Hint = enabled;
            public void ClearHint() => Hint = false;
            public void MoveTo(float x, float y, int frames) => Busy(frames / 60.0);
            public void ChangeOther(int selector) { }
            public void ResetPosition() => Busy(20.0 / 60);
            public void SetWipeEnabled(bool enabled) { }
            public void SetWipeProgress(float squaredDistance) { }
            public void SetInputType(int type) { }
            public void SetPointerPosition(float x, float y) { }
            public void PlayInputAccepted() => Busy(.1);
            public void PlayVoice(uint voiceId) { VoiceCalls++; voiceUntil = Elapsed + .1; }
            public void PlayVoiceSequence(IReadOnlyList<SceneVoiceCue> cues)
            { VoiceCalls += cues.Count; voiceUntil = Elapsed + .1 * cues.Count; }
            public void StopVoiceSequence() => voiceUntil = Elapsed;
            public void ShowDialogue(SceneDialogueLine line) => Require(line != null, "original dialogue");
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) =>
                throw new InvalidOperationException("Wedding unexpectedly presented choices");
            public void PlayMotion(uint selector, bool queued) => throw new NotSupportedException("Unexpected 3D motion");
            public void SetFace(uint selector, bool queued) => throw new NotSupportedException("Unexpected 3D face");
            public void SetBackground(uint selector) => throw new NotSupportedException("Unexpected 3D background");
            public void Play(ScenarioAudioBus bus, uint selector, IReadOnlyList<uint> arguments)
            {
                Require(arguments.Count > 0 && arguments[arguments.Count - 1] == selector, "exact audio selector");
                AudioCalls++;
                if (bus == ScenarioAudioBus.SoundEffect) soundUntil = Elapsed + .12;
                else if (bus == ScenarioAudioBus.BackgroundMusic || bus == ScenarioAudioBus.Environment) Busy(arguments.Count > 1 ? arguments[0] / 1000.0 : 0);
                else throw new NotSupportedException("Unexpected environment audio");
            }
            public void Stop(ScenarioAudioBus bus, IReadOnlyList<uint> arguments)
            { AudioCalls++; Busy(arguments.Count > 1 || bus == ScenarioAudioBus.BackgroundMusic ? arguments[0] / 1000.0 : 0); }
            public ScenarioAsyncTicket CreateWaitTicket(ScenarioAudioWaitKind kind)
            {
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Audio, 0, "Controlled wedding audio");
                audioTickets.Add(ticket.Id, kind == ScenarioAudioWaitKind.SoundEffect ? soundUntil : voiceUntil);
                return ticket;
            }
            public bool IsComplete(ScenarioAsyncTicket ticket)
            {
                if (!audioTickets.TryGetValue(ticket.Id, out var deadline) || Elapsed < deadline) return false;
                audioTickets.Remove(ticket.Id);
                return true;
            }
            public void Fade(bool fadeOut, uint mode, uint durationMilliseconds) => Busy(durationMilliseconds / 1000.0);
            public void SetVolume(ScenarioAudioBus bus, IReadOnlyList<uint> arguments) { AudioCalls++; }
            public void StartFootsteps(IReadOnlyList<uint> arguments) => throw new NotSupportedException();
            public void StopFootsteps(IReadOnlyList<uint> arguments) => throw new NotSupportedException();
            public void SetGirlBgm(IReadOnlyList<uint> arguments) => throw new NotSupportedException();
            public void SetSpotBgm() => throw new NotSupportedException();
            public void PlayEventMusic(uint selector, bool independent, uint transitionMilliseconds) => throw new NotSupportedException();
            public void SetLipSync(bool enabled) => throw new NotSupportedException("Dream mouth uses its dedicated presenter");
            public void PushSubMenu(uint menuType) => throw new NotSupportedException();
            public uint? PopSubMenu() => throw new NotSupportedException();
        }
    }
}
