using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeSoundEffectOutputSmokeTest
    {
        private static GameObject root;
        private static UnityScenarioAudioSink sink;
        private static ScenarioRuntime runtime;
        private static ScenarioAsyncTicket wait;
        private static LovePlusAudioDocument document;
        private static bool previousOptionsEnabled, stopping, played, delayedPastFiveSeconds, fadedRelease;
        private static EnterPlayModeOptions previousOptions;
        private static string output, failure;
        private static uint selector;
        private static int phase;
        private static double started, next;
        private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            output = Path.GetFullPath("build/se-pool-20261031/output-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            stopping = played = delayedPastFiveSeconds = fadedRelease = false; failure = null; phase = 0;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                Application.logMessageReceived += OnLog;
                try
                {
                    root = new GameObject("Native SE output isolated QA");
                    root.AddComponent<AudioListener>();
                    sink = root.AddComponent<UnityScenarioAudioSink>();
                    document = LovePlusAudioDocument.FromJson(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_audio_v1").text);
                    var entry = document.entries.Where(e => e.playback_status == "rendered" && e.layers.Length > 0)
                        .Where(e => e.layers.SelectMany(l => l.assets).Any() && e.layers.SelectMany(l => l.assets).All(a => a.role == "one_shot"))
                        .Where(e => e.layers.SelectMany(l => l.assets).Max(a => a.duration_seconds) >= 1 &&
                            e.layers.SelectMany(l => l.assets).Max(a => a.duration_seconds) <= 3)
                        .OrderBy(e => e.selector).First();
                    selector = entry.selector;
                    sink.Initialize(document, null);
                    foreach (ScenarioAudioBus bus in Enum.GetValues(typeof(ScenarioAudioBus))) sink.SetModeMuted(bus, true);
                    runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null, audio: sink));
                    Call(10, 7000, 0, selector);
                    wait = sink.CreateWaitTicket(ScenarioAudioWaitKind.SoundEffect);
                    Require(sink.SoundEffectPool.Slots[0].State == 4 && !sink.IsComplete(wait), "Delayed native output was not pending.");
                    started = EditorApplication.timeSinceStartup;
                    EditorApplication.update += Tick;
                }
                catch (Exception error) { Fail(error); }
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                Application.logMessageReceived -= OnLog;
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                { passed = failure == null, failure, phase, selector, played, delayedPastFiveSeconds, fadedRelease,
                    elapsed = EditorApplication.timeSinceStartup - started,
                    scope = "Isolated empty scene; actual native handlers, original slot rules, local OGG decode and scheduled AudioSources; task mute preserves clocks; no player save/prefs or device." }, Formatting.Indented));
                Debug.Log((failure == null ? "LOVEPLUS_NATIVE_SE_OUTPUT_OK: " : "LOVEPLUS_NATIVE_SE_OUTPUT_FAILED: ") + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                if (failure != null) { Finish(); return; }
                var now = EditorApplication.timeSinceStartup;
                Require(now - started < 40, "Real native sound output did not finish in the test budget.");
                if (phase == 0 && now - started >= 5.3)
                {
                    Require(sink.SoundEffectPool.Slots[0].State == 4 && !sink.IsComplete(wait) && root.GetComponents<AudioSource>().Length == 0,
                        "Native wait stopped at five seconds, started early, or lost the delayed request.");
                    delayedPastFiveSeconds = true; phase = 1;
                }
                if (phase == 1)
                {
                    played |= CurrentSources().Any(source => source != null && source.isPlaying && source.clip != null);
                    if (!sink.IsComplete(wait)) return;
                    Require(played && !sink.IsComplete(wait), "Real decoded output never played or its ticket completed twice.");
                    wait = sink.CreateWaitTicket(ScenarioAudioWaitKind.SoundEffect);
                    Call(10, selector);
                    Require(!sink.IsComplete(wait), "A preexisting ticket ignored newly-produced live sound.");
                    phase = 2;
                }
                if (phase == 2 && CurrentSources().Any(source => source != null && source.isPlaying))
                {
                    Call(13, 500, selector);
                    Require(sink.SoundEffectPool.IsBusy && !sink.IsComplete(wait), "Stop skipped its actual release fade.");
                    next = now + .2; phase = 3;
                }
                if (phase == 3 && now >= next)
                {
                    Require(!sink.IsComplete(wait), "Actual release completed before its thirty native frames.");
                    next = now + .4; phase = 4;
                }
                if (phase == 4 && now >= next)
                {
                    Require(sink.IsComplete(wait), "Actual release fade never retired its slot.");
                    fadedRelease = true;
                    Call(10, selector);
                    sink.ResetAtPortableBoundary();
                    Require(!sink.SoundEffectPool.IsBusy && !sink.IsComplete(wait), "Reset retained a delayed/live wait.");
                    next = now + .7; phase = 5;
                }
                if (phase == 5 && now >= next)
                {
                    Require(root.GetComponents<AudioSource>().Length == 0 && GroupCount() == 0,
                        "A cancelled in-flight decode published late sources or leaked a group.");
                    sink.Initialize(document, null);
                    foreach (ScenarioAudioBus bus in Enum.GetValues(typeof(ScenarioAudioBus))) sink.SetModeMuted(bus, true);
                    Call(11, selector); Call(18, 0);
                    Require(sink.IsComplete(sink.CreateWaitTicket(ScenarioAudioWaitKind.SoundEffect)),
                        "Environment/footstep output blocked general sound wait.");
                    sink.ResetAtPortableBoundary(); next = now + .7; phase = 6;
                }
                if (phase == 6 && now >= next)
                {
                    Require(!sink.SoundEffectPool.IsBusy && root.GetComponents<AudioSource>().Length == 0 && GroupCount() == 0,
                        "Reset/reinitialization retained sound outputs or slots.");
                    Finish();
                }
            }
            catch (Exception error) { Fail(error); }
        }

        private static void Call(int native, params uint[] arguments)
        {
            Require(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(native, arguments))) ==
                ScenarioRuntimeStatus.Completed, "Output producer failed: " + runtime.Error);
        }
        private static int GroupCount() => ((System.Collections.IDictionary)typeof(UnityScenarioAudioSink).GetField("groups", Private)
            .GetValue(sink)).Values.Cast<System.Collections.IList>().Sum(values => values.Count);
        private static AudioSource[] CurrentSources()
        {
            var playback = typeof(LovePlusNativeSoundEffectPool.Slot).GetField("Playback", Private).GetValue(sink.SoundEffectPool.Slots[0]);
            var group = playback?.GetType().GetField("Group").GetValue(playback);
            return group == null ? Array.Empty<AudioSource>() :
                ((System.Collections.Generic.List<AudioSource>)group.GetType().GetField("Sources").GetValue(group)).ToArray();
        }
        private static void OnLog(string text, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) failure = failure ?? text + "\n" + stack; }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static void Fail(Exception error) { failure = error.ToString(); Finish(); }
        private static void Finish()
        {
            if (stopping) return;
            stopping = true; EditorApplication.update -= Tick;
            if (sink != null && sink.Document != null) sink.ResetAtPortableBoundary();
            EditorApplication.isPlaying = false;
        }
    }
}
