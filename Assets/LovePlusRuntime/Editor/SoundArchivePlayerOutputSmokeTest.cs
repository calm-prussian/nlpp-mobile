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
    public static class SoundArchivePlayerOutputSmokeTest
    {
        private static GameObject root;
        private static UnityScenarioAudioSink sink;
        private static ScenarioRuntime runtime;
        private static ScenarioAsyncTicket wait;
        private static bool previousEnabled, stopping, loopPlayed, endPlayed, delayedReplacement;
        private static EnterPlayModeOptions previousOptions;
        private static string output, failure;
        private static int phase;
        private static double started, next;
        private const uint Loop = 0x010005b9, End = 0x010005ba;
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_ARCHIVE_PLAYER_OUTPUT") ??
                "build/archive-player-output-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            previousEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            stopping = loopPlayed = endPlayed = delayedReplacement = false; failure = null; phase = 0;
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
                    root = new GameObject("Archive player original loop replacement QA");
                    root.AddComponent<AudioListener>();
                    sink = root.AddComponent<UnityScenarioAudioSink>();
                    var doc = LovePlusAudioDocument.FromJson(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_audio_v1").text);
                    sink.Initialize(doc, null);
                    foreach (ScenarioAudioBus bus in Enum.GetValues(typeof(ScenarioAudioBus))) sink.SetModeMuted(bus, true);
                    runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null, audio: sink));
                    Call(Loop);
                    wait = sink.CreateWaitTicket(ScenarioAudioWaitKind.SoundEffect);
                    started = EditorApplication.timeSinceStartup;
                    EditorApplication.update += Tick;
                }
                catch (Exception error) { Fail(error); }
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                Application.logMessageReceived -= OnLog;
                EditorSettings.enterPlayModeOptionsEnabled = previousEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                { passed = failure == null, failure, phase, loopPlayed, endPlayed, delayedReplacement,
                    seconds = EditorApplication.timeSinceStartup - started,
                    scope = "Original selectors B9/BA; actual native10/21, portable BCSEQ samples and OGG DSP output, muted locally. No player saves/preferences/device." }, Formatting.Indented));
                Debug.Log((failure == null ? "LOVEPLUS_ARCHIVE_PLAYER_OUTPUT_OK: " : "LOVEPLUS_ARCHIVE_PLAYER_OUTPUT_FAILED: ") + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                if (failure != null) { Finish(); return; }
                var now = EditorApplication.timeSinceStartup;
                Need(now - started < 30, "Archive loop replacement timed out.");
                if (phase == 0 && Playing(Loop))
                { loopPlayed = true; next = now + 3; phase = 1; }
                if (phase == 1 && now >= next)
                {
                    Need(!sink.IsComplete(wait), "Loop ended without a stop/replacement.");
                    Call(End);
                    Need(!sink.IsComplete(wait), "Replacement skipped the one-shot wait.");
                    phase = 2;
                }
                if (phase == 2)
                {
                    endPlayed |= Playing(End);
                    if (!sink.IsComplete(wait)) return;
                    Need(endPlayed && !sink.IsComplete(wait), "Ending sound never played or wait completed twice.");
                    Call(Loop); phase = 3;
                }
                if (phase == 3 && Playing(Loop))
                {
                    Call(End, 1500);
                    Need(sink.SoundEffectPool.Slots.Any(s => s.Selector == End && s.State == 4), "Delayed sound did not remain pending.");
                    wait = sink.CreateWaitTicket(ScenarioAudioWaitKind.SoundEffect);
                    next = now + .3; phase = 4;
                }
                if (phase == 4 && now >= next)
                {
                    Need(Playing(Loop) && !sink.IsComplete(wait), "Delayed request stole the archive player before native Start.");
                    delayedReplacement = true; phase = 5;
                }
                if (phase == 5 && sink.IsComplete(wait))
                {
                    Call(Loop); Call(End);
                    sink.ResetAtPortableBoundary();
                    next = now + .7; phase = 6;
                }
                if (phase == 6 && now >= next)
                {
                    Need(!sink.SoundEffectPool.IsBusy && root.GetComponentsInChildren<AudioSource>().Length == 0,
                        "Retirement allowed late decoder output.");
                    Finish();
                }
            }
            catch (Exception error) { Fail(error); }
        }

        private static bool Playing(uint selector)
        {
            foreach (var slot in sink.SoundEffectPool.Slots.Where(s => s.Selector == selector))
            {
                var playback = typeof(LovePlusNativeSoundEffectPool.Slot).GetField("Playback", Private).GetValue(slot);
                var group = playback?.GetType().GetField("Group").GetValue(playback);
                if (group == null) continue;
                var sources = (System.Collections.Generic.List<AudioSource>)group.GetType().GetField("Sources").GetValue(group);
                if (sources.Any(s => s != null && s.isPlaying && s.clip != null)) return true;
            }
            return false;
        }
        private static void Call(uint selector, uint delay = 0) => Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(
            LoverDateScriptSmokeTest.Call(10, delay, 0, selector))) == ScenarioRuntimeStatus.Completed, "Sound producer failed: " + runtime.Error);
        private static void OnLog(string text, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) failure = failure ?? text + "\n" + stack; }
        private static void Need(bool value, string reason) { if (!value) throw new InvalidOperationException(reason); }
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
