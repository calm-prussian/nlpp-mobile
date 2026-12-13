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
    public static partial class NativeAudioVolumeOutputSmokeTest
    {
        private static bool oldOptionsEnabled, stopping;
        private static EnterPlayModeOptions oldOptions;
        private static string output, failure;
        private static double deadline;
        private static int previousFrame;
        private static IEnumerator running;
        private static GameObject root;
        private static readonly List<string> passed = new List<string>();

        // Isolated rendered PlayMode; owns exit, use neither -quit nor -nographics.
        public static void RunFromCommandLine() => Run(false);
        public static void RunEnvelopeFromCommandLine() => Run(true);
        private static bool testVolumeEnvelope;
        private static void Run(bool envelope)
        {
            testVolumeEnvelope = envelope; volumeEnvelopeSamples.Clear();
            output = Path.GetFullPath((envelope ? "build/volume-envelope-20261031/output-" : "build/audio-volume-20261031/output-") + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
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
                previousFrame = -1; deadline = EditorApplication.timeSinceStartup + 75;
                running = testVolumeEnvelope ? VerifyVolumeEnvelope() : Verify(); EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                Application.logMessageReceived -= OnLog;
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                using (var hash = System.Security.Cryptography.SHA256.Create())
                    File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                    {
                        passed = failure == null, failure, cases = passed, testVolumeEnvelope, volumeEnvelopeSamples,
                        runtime_sha256 = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(typeof(ScenarioRuntime).Assembly.Location))).Replace("-", "").ToLowerInvariant(),
                        scope = testVolumeEnvelope ? VolumeEnvelopeScope : "Isolated scene, real loop/footstep media, native16/17 and actual muted AudioSources; user gain, volume ramps, release overlap, pending/new handles and reset; no save/prefs or device."
                    }, Formatting.Indented));
                Debug.Log((testVolumeEnvelope ? "LOVEPLUS_NATIVE_VOLUME_ENVELOPE_OUTPUT_" : "LOVEPLUS_NATIVE_AUDIO_VOLUME_OUTPUT_") +
                    (failure == null ? "OK: " : "FAILED: ") + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                Need(failure == null, failure);
                Need(EditorApplication.timeSinceStartup < deadline, "Native volume output exceeded 75 seconds.");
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
            root = new GameObject("Native audio volume real output QA"); root.AddComponent<AudioListener>();
            var sink = root.AddComponent<UnityScenarioAudioSink>();
            var document = NativeAudioVolumeSmokeTest.Document();
            // Original player1 admits two equal-priority phone loops; the
            // other loop, environment and footsteps use players3,2,4. Five
            // instances of environment assets cannot coexist in player2/1.
            const uint target = 0x01000339, other = 0x010004b6, environment = 0x010003d0;
            Need(new[] { target, other, environment }.All(selector => document.entries.Any(e =>
                e.selector == selector && e.playback_status == "rendered" &&
                e.layers.SelectMany(l => l.assets).Any(a => a.role == "loop"))), "Actual loop fixtures missing.");
            Need(LovePlusSoundArchivePlayerRules.TryGet(target, out var targetPlayer) && targetPlayer.Capacity == 2 &&
                new[] { target, other, environment, LovePlusNativeSoundEffectPool.FootstepSelector(0) }
                .Select(selector => { Need(LovePlusSoundArchivePlayerRules.TryGet(selector, out var binding),
                    "Missing original fixture SoundPlayer."); return binding.Player; }).Distinct().Count() == 4,
                "Actual volume fixtures exceed original archive admission.");
            sink.Initialize(document, null); Mute(sink);
            var runtime = NativeAudioVolumeSmokeTest.Runtime(sink);
            void Call(int native, params uint[] args) => NativeAudioVolumeSmokeTest.Call(runtime, native, args);
            object[] Groups() => NativeAudioVolumeSmokeTest.Groups(sink);
            object[] Named() => Groups().Where(g => NativeAudioVolumeSmokeTest.Selector(g) == target).ToArray();
            bool Playing(object group) => NativeAudioVolumeSmokeTest.Sources(group).Any(s => s != null && s.isPlaying);
            Call(10, target); Call(10, target); Call(10, other); Call(11, environment); Call(18, 0);
            var until = Time.realtimeSinceStartupAsDouble + 20;
            while (!Groups().All(Playing) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(Groups().Length == 5 && Groups().All(Playing), "Actual loop/footstep outputs never played.");
            Debug.Log("LOVEPLUS_VOLUME_OUTPUT_SELECTORS: target=" + target + " other=" + other);
            var first = Groups()[0]; var firstSources = NativeAudioVolumeSmokeTest.Sources(first);
            var generalOther = Groups().Single(g => NativeAudioVolumeSmokeTest.Selector(g) == other);
            var wait = sink.CreateWaitTicket(ScenarioAudioWaitKind.SoundEffect);
            Call(16, 0, 64, target);
            Need(Named().Length == 2 && Named().All(g => Math.Abs(NativeAudioVolumeSmokeTest.Volume(g) - 64 * .007874016f) < .00001f) &&
                NativeAudioVolumeSmokeTest.Volume(generalOther) == 1 && !sink.IsFading, "Named volume changed the wrong outputs or became a wait.");
            sink.SetUserVolume(ScenarioAudioBus.SoundEffect, .4f); sink.SetUserVolume(ScenarioAudioBus.Environment, .6f);
            foreach (var group in Named()) CheckOutput(group, NativeAudioVolumeSmokeTest.Volume(group), .4f);
            passed.Add("real-named-instances-and-user-gain-product");

            Call(17);
            foreach (var slot in sink.SoundEffectPool.Slots.Where(s => s.State == 2 || s.State == 3))
            {
                var group = GroupFor(slot);
                Need(NativeAudioVolumeSmokeTest.Volume(group) == 0 && Playing(group) &&
                    NativeAudioVolumeSmokeTest.Sources(group).All(s => s == null || s.volume == 0), "Zero-argument native17 did not mute live environment/footstep handles.");
            }
            Need(Math.Abs(NativeAudioVolumeSmokeTest.Volume(first) - 64 * .007874016f) < .00001f && !sink.IsComplete(wait), "Environment mute altered general handles or completed their wait.");
            Call(17, 127); Call(16, 0, 127, target);
            Call(16, uint.MaxValue);
            Need(Named().All(g => NativeAudioVolumeSmokeTest.Volume(g) == 1), "Unknown named selector changed a bus.");
            passed.Add("actual-zero-argument-environment-footstep-mute-and-restore");

            Call(16, 11, 500, 64, target);
            var started = Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartupAsDouble - started < .18) yield return null;
            var source = firstSources.First(s => s != null && s.isPlaying);
            var basis = BaseGain(first, source, .4f);
            Need(source.volume > basis * (64 * .007874016f + .02f) && source.volume < basis * .98f && !sink.IsFading,
                "Actual 30-frame instance fade was immediate or blocked presentation.");
            sink.SetUserVolume(ScenarioAudioBus.SoundEffect, .7f);
            Call(13, 600, target);
            started = Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartupAsDouble - started < .18) yield return null;
            Call(16, 0, 127, target);
            Need(source != null && source.isPlaying && source.volume > 0 && source.volume < BaseGain(first, source, .7f) * .9f,
                "Volume replacement cancelled/restarted the existing release envelope.");
            while (Time.realtimeSinceStartupAsDouble - started < .8) yield return null;
            yield return null;
            Need(firstSources.All(s => s == null) && !Groups().Contains(first) && !sink.IsComplete(wait), "Released outputs survived or unrelated live handles stopped waiting.");
            passed.Add("actual-volume-ramp-user-change-and-independent-stop-release");

            var previous = new HashSet<object>(Groups());
            Call(10, 750, 0, target); Call(16, 0, 0, target);
            until = Time.realtimeSinceStartupAsDouble + 4;
            object later = null;
            while (Time.realtimeSinceStartupAsDouble < until)
            {
                later = Groups().FirstOrDefault(g => !previous.Contains(g));
                if (later != null && Playing(later)) break;
                yield return null;
            }
            Need(later != null && Playing(later) && NativeAudioVolumeSmokeTest.Volume(later) == 1, "Named volume leaked into a pending/later output.");
            CheckOutput(later, 1, .7f);
            passed.Add("actual-delayed-new-handle-has-own-initial-gain");

            Call(16, 1500, 0, target); Call(13, 1500, target);
            sink.ResetAtPortableBoundary();
            sink.Initialize(document, null); Mute(sink); runtime = NativeAudioVolumeSmokeTest.Runtime(sink);
            Call(10, target);
            until = Time.realtimeSinceStartupAsDouble + 4;
            while (!Groups().All(Playing) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(Groups().Length == 1 && Playing(Groups()[0]) && NativeAudioVolumeSmokeTest.Volume(Groups()[0]) == 1 && !sink.IsComplete(wait), "Old automation/ticket survived reset.");
            until = Time.realtimeSinceStartupAsDouble + .8;
            while (Time.realtimeSinceStartupAsDouble < until)
            {
                CheckOutput(Groups()[0], 1, 1); yield return null;
            }
            Need(root.GetComponentsInChildren<AudioSource>().Length == NativeAudioVolumeSmokeTest.Sources(Groups()[0]).Length,
                "Reset during a pending release orphaned old AudioSources outside the fresh owner.");
            sink.ResetAtPortableBoundary();
            yield return null; yield return null;
            Need(root.GetComponentsInChildren<AudioSource>().Length == 0 && Groups().Length == 0, "Retirement leaked sources or groups.");
            passed.Add("actual-reset-retirement-and-no-late-volume-write");
        }

        private static object GroupFor(LovePlusNativeSoundEffectPool.Slot slot)
        {
            var request = typeof(LovePlusNativeSoundEffectPool.Slot).GetField("Playback", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(slot);
            return request.GetType().GetField("Group").GetValue(request);
        }
        private static float BaseGain(object group, AudioSource source, float user)
        {
            var gains = (Dictionary<AudioSource, float>)group.GetType().GetField("SourceGains").GetValue(group);
            return (float)group.GetType().GetField("ArchiveGain").GetValue(group) * user * (gains.TryGetValue(source, out var value) ? value : 1f);
        }
        private static void CheckOutput(object group, float native, float user)
        {
            foreach (var source in NativeAudioVolumeSmokeTest.Sources(group))
                if (source != null) Need(Math.Abs(source.volume - BaseGain(group, source, user) * native) < .0001f, "Actual source lost archive/user/instance gain product.");
        }
        private static void Mute(UnityScenarioAudioSink sink)
        { foreach (ScenarioAudioBus bus in Enum.GetValues(typeof(ScenarioAudioBus))) sink.SetModeMuted(bus, true); }
        private static void OnLog(string text, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) failure = failure ?? text + "\n" + stack; }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
