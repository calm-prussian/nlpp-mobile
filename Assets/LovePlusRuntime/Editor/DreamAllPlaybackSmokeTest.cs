using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class DreamAllPlaybackSmokeTest
    {
        [MenuItem("LovePlus/Verify All Original Dream Scripts")]
        public static void RunFromCommandLine()
        {
            RunAtRoot(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_DREAM_ALL_RUNTIME_OK");
        }

        public static void RunAtRoot(string root)
        {
            LovePlusDreamTextInput.ConfigureCatalogJson(File.ReadAllText(Path.Combine(root,
                "Assets/LovePlusContent/LovePlusDemo/Runtime/DreamGallery/runtime-catalog.json")));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "script content available");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var gallery = JsonConvert.DeserializeObject<LovePlusDreamGalleryCatalogDocument>(File.ReadAllText(
                Path.Combine(root, "Assets/LovePlusContent/LovePlusDemo/Runtime/DreamGallery/catalog.json")));
            var observations = new List<object>();
            var failures = new List<string>();
            var filter = Environment.GetEnvironmentVariable("LOVEPLUS_DREAM_TEST_ID");
            foreach (var entry in gallery.entries.Where(e => string.IsNullOrEmpty(filter) || e.Id == filter))
            foreach (var policy in new[] { "success", "negative", "timeout" })
            {
                try { observations.Add(RunScript(scan, catalog, entry, policy)); }
                catch (Exception error) { failures.Add(entry.Id + " " + policy + ": " + error.Message); Console.WriteLine("FAIL " + failures.Last()); }
            }
            var inputCatalog = JObject.Parse(File.ReadAllText(Path.Combine(root,
                "Assets/LovePlusContent/LovePlusDemo/Runtime/DreamGallery/runtime-catalog.json")));
            foreach (var entry in gallery.entries.Where(e => string.IsNullOrEmpty(filter) || e.Id == filter))
            {
                var profile = inputCatalog["profiles"].Single(p => (string)p["id"] == entry.Id);
                foreach (var query in profile["queries"].Where(q => (string)q["kind"] == "speech"))
                foreach (var result in query["nativeResults"].Select(v => (int)v).Concat(new[] { (int)query["wrongResult"] }).Distinct())
                {
                    var offset = (int)query["offset"];
                    try { observations.Add(RunScript(scan, catalog, entry, "success", result - 1, offset)); }
                    catch (Exception error) { failures.Add(entry.Id + " reply " + offset + ":" + result + ": " + error.Message); Console.WriteLine("FAIL " + failures.Last()); }
                }
            }
            var folder = Path.Combine(root, "build/dream-p3-runtime"); Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "report.json"), JsonConvert.SerializeObject(new
            { schema="loveplus-dream-all-runtime-v1", cases=observations, failures }, Formatting.Indented));
            Require(failures.Count == 0, string.Join("\n", failures));
        }

        private static object RunScript(LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument catalog,
            LovePlusDreamGalleryEntry entry, string policy, int? replyIndex = null, int? queryOffset = null)
        {
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, entry.Token);
            var visual = new ControlledPresentation { Token = entry.Token };
            using var dream = new LovePlusDreamSession(entry.Token, visual, randomSeed: 1234);
            var state = LovePlusDreamGalleryReplayContext.CreateState(entry);
            var commands = LovePlusNativeCommands.CreateDefault(visual, audio: visual, screen: visual,
                sceneDataCatalog: loaded.Presentations, createAllWaitTicket: dream.CreateAllWaitTicket);
            LovePlusDreamGalleryReplayContext.ConfigureCommands(commands, dream);
            commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Unexpected fallback " + fallback.FunctionId);
            loaded.Presentations.ResetPresentationCursors();
            var runtime = new ScenarioRuntime(state, commands,
                new SceneDataPresentationDispatchHandler(loaded.Presentations, visual), loaded.Scripts);
            // Command 104 writes a private manuscript name state in production.
            // This controlled voice sink needs the real command owner and no text binding.
            var nameState = LovePlusDreamGalleryReplayContext.CreateNameState();
            using var nameVoice = new LovePlusScriptCallingNameVoice(runtime, null, uint.MaxValue, false, 0,
                null, null, nameState: nameState);
            const uint nameKindKey = 0x4c510186;
            var nameTrace = new List<uint>();
            if (entry.Id == "dream:0:18")
            {
                nameState.WriteNativeValue(nameKindKey, 3);
                state.WriteNativeValue(nameKindKey, 4);
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == 105) nameTrace.Add(result.ReturnValue);
                    if (context.Operation.function_id == 104) nameTrace.Add(nameState.ReadNativeValue(nameKindKey));
                };
            }
            var fixture = new DreamPlaybackInputFixture(policy, dictionaryIndexOverride: replyIndex, queryOffsetOverride: queryOffset);
            runtime.NativeCommandStarted += context => fixture.OnNativeCommandStarting(context, dream);
            runtime.NativeCommandExecuted += fixture.OnNativeCommandExecuted;
            var frames = 0;
            var status = runtime.Start(loaded.ScenarioObject, entry.EntrySelector);
            long timerId = -1; double deadline = 0;
            while (status == ScenarioRuntimeStatus.Suspended && frames++ < 100000)
            {
                visual.Advance(1.0 / 60); dream.Advance(1.0 / 60); fixture.Tick(dream, frames);
                var ticket = runtime.PendingTicket;
                if (ticket.Kind == ScenarioTicketKind.Dialogue) status = runtime.Resume(ticket);
                else if (ticket.Kind == ScenarioTicketKind.Choice) status = runtime.Resume(ticket, ticket.EncodeChoiceIndex(0));
                else if (ticket.Kind == ScenarioTicketKind.Timer)
                {
                    if (timerId != ticket.Id) { timerId = ticket.Id; deadline = visual.Elapsed + ticket.Payload / 1000.0; }
                    if (visual.Elapsed >= deadline) status = runtime.Resume(ticket);
                }
                else if (dream.IsComplete(ticket) || visual.IsComplete(ticket)) status = runtime.Resume(ticket);
            }
            Require(status == ScenarioRuntimeStatus.Completed, entry.Id + " " + policy + " failed at " + frames + ": " + runtime.Error +
                " pending=" + runtime.PendingTicket?.Label + " touch=" + fixture.TouchPolls + " wipe=" + fixture.WipePolls +
                " site=" + dream.QuerySourceOffset + " stage=" + dream.QueryContextStage);
            fixture.AssertExpectedState(dream);
            if (entry.Id == "dream:0:18")
                Require(nameTrace.SequenceEqual(new uint[] { 3, 1, 3 }) && nameState.ReadNativeValue(nameKindKey) == 3 &&
                    state.ReadNativeValue(nameKindKey) == 4 && nameVoice.ProcessKind == 0,
                    "t086/8 must save and restore the actual nonzero private name kind");
            Console.WriteLine("Dream ALL " + entry.Id + " " + policy + " reply=" + replyIndex + " site=" + queryOffset + " frames=" + frames);
            return new { id=entry.Id, policy, replyIndex, queryOffset, frames, fixture.TouchPolls, fixture.WipePolls, fixture.Junctions,
                fixture.SpeechResults, fixture.ObservedQueries, fixture.TextEpisodes, dream.HeartRounds };
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException("All-dream smoke: " + message); }
        internal sealed class ControlledPresentation : ILovePlusDreamProfilePresentation, IScenarioPresentationSink,
            IScenarioVoiceSequenceSink, IScenarioAudioSink, IScenarioScreenSink, IScenarioTicketCompletionSource
        {
            private readonly Dictionary<long, double> audioTickets = new Dictionary<long, double>();
            public ulong Token { get; set; }
            public bool SwipeRequested { get; private set; }
            private float pointerX, pointerY, swipeX, swipeY;
            private bool pointerPressed;
            public void ResetPointerInput() { pointerPressed = false; swipeX = pointerX; swipeY = pointerY; }
            public void SetPointerPressed(bool pressed)
            {
                if (pressed) { swipeX = pointerX; swipeY = pointerY; }
                else if (pointerPressed && (pointerX-swipeX)*(pointerX-swipeX)+(pointerY-swipeY)*(pointerY-swipeY)>10000)
                    { SwipeRequested = false; Busy(.2); }
                pointerPressed = pressed;
            }
            private double busyUntil;
            private double voiceUntil;
            private double soundUntil;
            public double Elapsed { get; private set; }
            public bool IsBusy => SwipeRequested || Elapsed < Math.Max(busyUntil, Math.Max(voiceUntil, soundUntil));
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
            public void Next() { Nexts++; Busy(.2); if (Token == 0x0b005600c8000000UL && Nexts <= 2) SwipeRequested = true; }
            public void Wakeup() { Wakeups++; Busy(.2); }
            public void SetAction(int selector, uint durationMilliseconds)
            { Actions.Add(selector); Busy(durationMilliseconds / 1000.0); }
            public void SetEye(int expression, int slot) => SetEye(expression);
            public void SetMouth(int expression, int slot) => SetMouth(expression);
            public void SetMouthPlaying(bool enabled, int slot) => SetMouthPlaying(enabled);
            public void SetHeartPanelState(IReadOnlyList<int> values, int selected, int feedbackFrames) { }
            public void SetEye(int expression) => Require(expression >= 0 && expression <= 64, "eye selector");
            public void SetMouth(int expression) => Require(expression >= 0 && expression <= 64, "mouth selector");
            public void SetMouthPlaying(bool enabled) => MouthPlaying = enabled;
            public void SetTouchHint(bool enabled, float x, float y) => Hint = enabled;
            public void ClearHint() => Hint = false;
            public void MoveTo(float x, float y, int frames) => Busy(frames / 60.0);
            public void ChangeOther(int selector) { }
            public void ResetPosition() => Busy(20.0 / 60);
            public void SetWipeEnabled(bool enabled) { }
            public void SetWipeProgress(float squaredDistance) { }
            public void SetInputType(int type) { }
            public void SetPointerPosition(float x, float y) { pointerX=x; pointerY=y; }
            public void PlayInputAccepted() => Busy(.1);
            public void PlayVoice(uint voiceId) { VoiceCalls++; voiceUntil = Elapsed + .1; }
            public void PlayVoiceSequence(IReadOnlyList<SceneVoiceCue> cues)
            { VoiceCalls += cues.Count; voiceUntil = Elapsed + .1 * cues.Count; }
            public void StopVoiceSequence() => voiceUntil = Elapsed;
            public void ShowDialogue(SceneDialogueLine line) => Require(line != null, "original dialogue");
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) =>
                Require(choices.Count >= 2, "original choices");
            public void PlayMotion(uint selector, bool queued) => Busy(.1);
            public void SetFace(uint selector, bool queued) => Busy(.1);
            public void SetBackground(uint selector) => Busy(.1);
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
            public void SetLipSync(bool enabled) => MouthPlaying = enabled;
            public void PushSubMenu(uint menuType) => throw new NotSupportedException();
            public uint? PopSubMenu() => throw new NotSupportedException();
        }
    }
}
