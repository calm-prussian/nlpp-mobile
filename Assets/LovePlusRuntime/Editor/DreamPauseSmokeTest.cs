using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Rendered-frame regressions for voice sequencing and VM timer pause.</summary>
    public static class DreamPauseSmokeTest
    {
        private static IEnumerator running;
        private static bool oldOptionsEnabled, stopping;
        private static EnterPlayModeOptions oldOptions;
        private static int previousFrame;
        private static double deadline;
        private static string failure;

        // Do not pass -quit: this command owns entry to and exit from PlayMode.
        public static void RunFromCommandLine()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Run from EditMode.");
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            stopping = false;
            failure = null;
            EditorApplication.playModeStateChanged += StateChanged;
            EditorApplication.isPlaying = true;
        }

        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                previousFrame = -1;
                deadline = EditorApplication.timeSinceStartup + 30;
                running = VerifyAll();
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged;
                EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;
                EditorSettings.enterPlayModeOptions = oldOptions;
                Directory.CreateDirectory("build/dream-pause");
                File.WriteAllText("build/dream-pause/report.json", Newtonsoft.Json.JsonConvert.SerializeObject(
                    new { passed = failure == null, failure, cases = new[] { "voice-sequence-pause", "timer-pause" } },
                    Newtonsoft.Json.Formatting.Indented));
                if (failure == null) Debug.Log("LOVEPLUS_DREAM_PAUSE_OK");
                else Debug.LogError("LOVEPLUS_DREAM_PAUSE_FAILED: " + failure);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }

        private static void Tick()
        {
            try
            {
                Require(EditorApplication.timeSinceStartup < deadline, "Pause smoke exceeded 30 seconds.");
                if (previousFrame == Time.frameCount) return;
                previousFrame = Time.frameCount;
                if (running.MoveNext()) return;
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
            }
            (running as IDisposable)?.Dispose();
            running = null;
            EditorApplication.update -= Tick;
            stopping = true;
            EditorApplication.isPlaying = false;
        }

        /// <summary>Can also be yielded by another PlayMode coroutine runner.</summary>
        public static IEnumerator VerifyAll()
        {
            using (var voice = (IDisposable)VerifyVoicePause())
            {
                var routine = (IEnumerator)voice;
                while (routine.MoveNext()) yield return routine.Current;
            }
            using (var timer = (IDisposable)VerifyDriverTimerPause())
            {
                var routine = (IEnumerator)timer;
                while (routine.MoveNext()) yield return routine.Current;
            }
        }

        public static IEnumerator VerifyVoicePause()
        {
            Require(Application.isPlaying, "Voice pause requires rendered PlayMode frames.");
            var root = new GameObject("Dream Pause Voice Fixture");
            var first = AudioClip.Create("Dream pause cue 1", 22050, 1, 22050, false);
            var second = AudioClip.Create("Dream pause cue 2", 11025, 1, 22050, false);
            try
            {
                if (UnityEngine.Object.FindObjectOfType<AudioListener>() == null) root.AddComponent<AudioListener>();
                var source = root.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.mute = true;
                var sink = root.AddComponent<UnityScenarioPresentationSink>();
                sink.Initialize(source, null, null, null, null);
                sink.VoiceResolver = id => id == 1 ? first : second;
                var started = new List<uint>();
                sink.VoiceStarted += id => started.Add(id);
                sink.PlayVoiceSequence(new[] { Cue(1, 0), Cue(2, 250) });
                var timeout = Time.realtimeSinceStartupAsDouble + 3;
                while ((sink.ActiveVoiceSource == null || !sink.ActiveVoiceSource.isPlaying) && Time.realtimeSinceStartupAsDouble < timeout) yield return null;
                var activeSource = sink.ActiveVoiceSource;
                Require(activeSource != null && activeSource.isPlaying && started.Count == 1 && started[0] == 1, "First generated cue must actually play.");

                sink.SetVoiceSequencePaused(true);
                sink.SetVoiceSequencePaused(true); // Idempotent application pause notification.
                var start = Time.realtimeSinceStartupAsDouble;
                var firstFrame = Time.frameCount;
                while (Time.realtimeSinceStartupAsDouble - start < 1.2 || Time.frameCount - firstFrame < 8)
                {
                    Require(activeSource != null && !activeSource.isPlaying, "Paused AudioSource reports isPlaying false.");
                    Require(sink.IsVoiceSequencePlaying, "Paused sequence must retain its presentation barrier.");
                    Require(started.Count == 1 && activeSource.clip == first, "Pause must not skip to the second cue.");
                    yield return null;
                }

                sink.SetVoiceSequencePaused(false);
                timeout = Time.realtimeSinceStartupAsDouble + 4;
                while (sink.IsVoiceSequencePlaying && Time.realtimeSinceStartupAsDouble < timeout) yield return null;
                Require(!sink.IsVoiceSequencePlaying, "Resumed sequence must finish.");
                Require(started.Count == 2 && started[0] == 1 && started[1] == 2, "Both cues must play exactly once in order.");

                // A pause inside a pre-cue delay must preserve the delay too.
                started.Clear();
                sink.PlayVoiceSequence(new[] { Cue(2, 450) });
                sink.SetVoiceSequencePaused(true);
                start = Time.realtimeSinceStartupAsDouble;
                while (Time.realtimeSinceStartupAsDouble - start < .6)
                {
                    Require(started.Count == 0 && sink.IsVoiceSequencePlaying, "Paused pre-cue delay must not fire.");
                    yield return null;
                }
                sink.SetVoiceSequencePaused(false);
                start = Time.realtimeSinceStartupAsDouble;
                while (Time.realtimeSinceStartupAsDouble - start < .2)
                {
                    Require(started.Count == 0, "Resume must retain unconsumed pre-cue delay.");
                    yield return null;
                }
                timeout = Time.realtimeSinceStartupAsDouble + 3;
                while (sink.IsVoiceSequencePlaying && Time.realtimeSinceStartupAsDouble < timeout) yield return null;
                Require(started.Count == 1 && !sink.IsVoiceSequencePlaying, "Delayed cue completes after resume.");
            }
            finally
            {
                UnityEngine.Object.Destroy(root);
                UnityEngine.Object.Destroy(first);
                UnityEngine.Object.Destroy(second);
            }
        }

        public static IEnumerator VerifyDriverTimerPause()
        {
            Require(Application.isPlaying, "Driver pause requires rendered PlayMode frames.");
            var root = new GameObject("Dream Pause Timer Fixture");
            try
            {
                var driver = root.AddComponent<ScenarioRuntimeDriver>();
                var commands = new NativeCommandRegistry();
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(
                    new ScenarioAsyncTicket(ScenarioTicketKind.Timer, 500, "Pause regression fixture")));
                driver.Initialize(new ScenarioGameState(), commands);
                var scenario = new ScenarioObjectIr
                {
                    index = 0,
                    entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "L_timer", code_offset = 0 } },
                    blocks = new[]
                    {
                        new ScenarioBasicBlock
                        {
                            label = "L_timer",
                            operations = new[] { new ScenarioOperation { op = "call_native", function_id = 65000,
                                source_offsets = new[] { 0 } } },
                            state_out = new ScenarioBlockState
                            {
                                accumulator = new ScenarioExpression { kind = "constant", value = 7 },
                                condition_flag = new ScenarioExpression { kind = "constant", value = 0 }
                            },
                            terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 7 } }
                        }
                    }
                };
                Require(driver.StartScenario(scenario) == ScenarioRuntimeStatus.Suspended, "Fixture must suspend on a real timer.");
                var ticket = driver.Runtime.PendingTicket;
                driver.SetPaused(true);
                driver.SetPaused(true);
                var start = Time.realtimeSinceStartupAsDouble;
                while (Time.realtimeSinceStartupAsDouble - start < .7)
                {
                    Require(driver.Runtime.PendingTicket == ticket && driver.Runtime.Status == ScenarioRuntimeStatus.Suspended,
                        "Paused driver must retain its pending timer after the unpaused deadline passes.");
                    yield return null;
                }
                driver.SetPaused(false);
                driver.SetPaused(false);
                start = Time.realtimeSinceStartupAsDouble;
                while (Time.realtimeSinceStartupAsDouble - start < .2)
                {
                    Require(driver.Runtime.Status == ScenarioRuntimeStatus.Suspended, "Timer must retain remaining time after resume.");
                    yield return null;
                }
                var timeout = Time.realtimeSinceStartupAsDouble + 3;
                while (driver.Runtime.Status == ScenarioRuntimeStatus.Suspended && Time.realtimeSinceStartupAsDouble < timeout)
                    yield return null;
                Require(driver.Runtime.Status == ScenarioRuntimeStatus.Completed && driver.Runtime.ReturnValue == 7,
                    "Resumed timer must complete the original continuation exactly once.");
            }
            finally { UnityEngine.Object.Destroy(root); }
        }

        private static SceneVoiceCue Cue(uint id, long delay)
        {
            var cue = new SceneVoiceCue();
            // Production binding owns internal setters; only this synthetic fixture writes them.
            typeof(SceneVoiceCue).GetProperty(nameof(SceneVoiceCue.VoiceId)).SetValue(cue, id);
            typeof(SceneVoiceCue).GetProperty(nameof(SceneVoiceCue.TimingValue)).SetValue(cue, delay);
            return cue;
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
