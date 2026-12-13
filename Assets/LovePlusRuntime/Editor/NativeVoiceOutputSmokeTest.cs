using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeVoiceOutputSmokeTest
    {
        private static bool oldOptionsEnabled, stopping;
        private static EnterPlayModeOptions oldOptions;
        private static string output, failure;
        private static double deadline;
        private static int previousFrame;
        private static IEnumerator running;
        private static GameObject root;
        private static readonly List<string> passed = new List<string>();

        // Owns PlayMode and Editor exit; use neither -quit nor -nographics.
        public static void RunFromCommandLine()
        {
            output = Path.GetFullPath("build/voice-queue-20261031/output-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            stopping = false; failure = null; passed.Clear();
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                Application.logMessageReceived += OnLog;
                previousFrame = -1; deadline = EditorApplication.timeSinceStartup + 90;
                running = Verify(); EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                Application.logMessageReceived -= OnLog;
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                {
                    passed = failure == null, failure, cases = passed,
                    runtime_sha256 = Hash(typeof(ScenarioRuntime).Assembly.Location),
                    scope = "Isolated empty scene; real packed voices 7520/24284, native8/20, pending delay, actual muted AudioSources, replacement overlap, dream voice/timer pause; no player save/prefs or device."
                }, Formatting.Indented));
                Debug.Log((failure == null ? "LOVEPLUS_NATIVE_VOICE_OUTPUT_OK: " : "LOVEPLUS_NATIVE_VOICE_OUTPUT_FAILED: ") + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                Require(failure == null, failure);
                Require(EditorApplication.timeSinceStartup < deadline, "Voice output exceeded 90 seconds.");
                if (previousFrame == Time.frameCount) return;
                previousFrame = Time.frameCount;
                if (running.MoveNext()) return;
            }
            catch (Exception error) { failure = error.ToString(); }
            (running as IDisposable)?.Dispose(); running = null;
            EditorApplication.update -= Tick;
            if (root != null) UnityEngine.Object.Destroy(root);
            stopping = true; EditorApplication.isPlaying = false;
        }

        private static IEnumerator Verify()
        {
            root = new GameObject("Native voice output isolated QA"); root.AddComponent<AudioListener>();
            var template = root.AddComponent<AudioSource>(); template.playOnAwake = false; template.mute = true;
            var sink = root.AddComponent<UnityScenarioPresentationSink>(); sink.Initialize(template, null, null, null, null);
            var loader = root.AddComponent<LovePlus.Demo.LovePlusExternalScenarioVoiceLoader>(); loader.Initialize(sink);
            var first = sink.VoiceResolver(7520); var second = sink.VoiceResolver(24284);
            Require(first != null && second != null && first.length > .1f && second.length > .1f, "Actual packed voices did not decode.");
            Debug.Log("LOVEPLUS_VOICE_OUTPUT_CLIPS: first=" + first.length + " second=" + second.length);
            var audio = root.AddComponent<UnityScenarioAudioSink>(); audio.Initialize(new LovePlusAudioDocument(), template);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink, audio: audio));
            var starts = new List<uint>(); var startTimes = new List<double>();
            sink.VoiceStarted += id => { starts.Add(id); startTimes.Add(Time.realtimeSinceStartupAsDouble); };
            Require(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(8, 7520),
                LoverDateScriptSmokeTest.Call(8, 500, 24284), LoverDateScriptSmokeTest.Call(20, 17, 19))) == ScenarioRuntimeStatus.Suspended,
                "Native voice chain did not suspend: " + runtime.Error);
            var ticket = runtime.PendingTicket; var queue = sink.VoicePlayback.Queue;
            var playedFirst = false; var playedSecond = false; var gap = -1d;
            while (sink.IsVoiceSequencePlaying)
            {
                var current = sink.ActiveVoiceSource;
                if (current != null && current.isPlaying)
                {
                    playedFirst |= current.clip == first && current.timeSamples > 0;
                    playedSecond |= current.clip == second && current.timeSamples > 0;
                }
                if (gap < 0 && queue.Slots.All(slot => slot.Selector != 7520) &&
                    queue.Slots.Any(slot => slot.Selector == 24284 && slot.Handle == -1))
                {
                    gap = Time.realtimeSinceStartupAsDouble;
                    Require(current == null || !current.isPlaying, "Pending delay unexpectedly has a playing source.");
                }
                Require(!audio.IsComplete(ticket), "Voice wait completed while an active or pending record exists.");
                yield return null;
            }
            Require(playedFirst && playedSecond && starts.SequenceEqual(new uint[] { 7520, 24284 }), "Both actual decoded voices must play once in order.");
            Require(gap >= 0 && startTimes[1] - gap >= .4, "Queued delay did not begin at previous actual completion.");
            Require(audio.IsComplete(ticket) && !audio.IsComplete(ticket), "Actual voice ticket must complete once.");
            runtime.Resume(ticket, 999);
            var results = (Dictionary<int, uint>)typeof(ScenarioRuntime).GetField("operationResults", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(runtime);
            Require(runtime.Status == ScenarioRuntimeStatus.Completed && results[2] == 2, "Voice continuation did not preserve native20 arity.");
            passed.Add("real-packed-native8-20-pending-gap-and-arity");

            sink.PlayVoice(7520); var oldSource = sink.ActiveVoiceSource;
            Require(oldSource != null && oldSource.isPlaying, "First replacement source did not play.");
            sink.PlayVoice(24284); var newSource = sink.ActiveVoiceSource;
            Require(newSource != null && newSource != oldSource && oldSource.isPlaying && newSource.isPlaying &&
                queue.Slots.Count(slot => slot.Selector != uint.MaxValue) == 2, "Replacement lost original 100ms release overlap.");
            var until = Time.realtimeSinceStartupAsDouble + .04;
            while (Time.realtimeSinceStartupAsDouble < until)
            { Require(oldSource != null && oldSource.isPlaying, "Replacement released before its fade."); yield return null; }
            until = Time.realtimeSinceStartupAsDouble + .5;
            // Original stop keeps the record until the next driver poll observes
            // completion; Unity destroys the source at the preceding frame end.
            while ((oldSource != null || queue.Slots.Any(slot => slot.Selector == 7520)) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Require(oldSource == null && queue.Slots.All(slot => slot.Selector != 7520), "Faded replacement retained its source/slot.");
            passed.Add("actual-replacement-overlap-and-release");
            var presenter = root.AddComponent<LovePlus.Demo.LovePlusDialoguePresenter>();
            typeof(LovePlus.Demo.LovePlusDialoguePresenter).GetField("voiceSource", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(presenter, template);
            sink.PlayVoiceSequence(new[] { Cue(7520, 500) });
            presenter.StopScenarioVoice();
            until = Time.realtimeSinceStartupAsDouble + .3;
            while (sink.IsVoiceSequencePlaying && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Require(!sink.IsVoiceSequencePlaying, "Dialogue stop retained its shared pending/active voice records.");
            passed.Add("dialogue-presenter-stops-shared-voice-owner");
            sink.RetireVoicePlayback();
            yield return null; yield return null;
            Require(root.GetComponents<AudioSource>().Length == 1 && !queue.IsBusy && !audio.IsComplete(ticket), "Retirement leaked outputs or old tickets.");
            passed.Add("actual-output-retirement");
            using (var routine = (IDisposable)DreamPauseSmokeTest.VerifyAll())
            {
                var iterator = (IEnumerator)routine;
                while (iterator.MoveNext()) yield return iterator.Current;
            }
            passed.Add("dream-voice-sequence-delay-and-driver-timer-pause");
        }

        private static string Hash(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }
        private static SceneVoiceCue Cue(uint id, long timing)
        {
            var cue = new SceneVoiceCue();
            typeof(SceneVoiceCue).GetProperty("VoiceId").SetValue(cue, id);
            typeof(SceneVoiceCue).GetProperty("TimingValue").SetValue(cue, timing);
            return cue;
        }
        private static void OnLog(string text, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) failure = failure ?? text + "\n" + stack; }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
