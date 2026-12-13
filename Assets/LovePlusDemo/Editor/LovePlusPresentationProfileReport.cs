using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Offline reader for the opt-in Android on-cpu.raw capture.</summary>
    public static class LovePlusPresentationProfileReport
    {
        public static void RunRenderedAllocationProbeFromCommandLine()
        {
            if (Application.isBatchMode)
                throw new InvalidOperationException("Rendered replay requires a visible Game view; do not use -batchmode or -nographics.");
            renderedProbeExit = 0;
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            UnityEditor.EditorWindow.GetWindow(typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView")).Show();
            UnityEditor.EditorApplication.playModeStateChanged += OnRenderedProbePlayMode;
            UnityEditor.EditorApplication.isPlaying = true;
        }

        private static int renderedProbeExit;
        private static async void OnRenderedProbePlayMode(UnityEditor.PlayModeStateChange mode)
        {
            if (mode == UnityEditor.PlayModeStateChange.EnteredEditMode)
            {
                UnityEditor.EditorApplication.playModeStateChanged -= OnRenderedProbePlayMode;
                UnityEditor.EditorApplication.Exit(renderedProbeExit);
                return;
            }
            if (mode != UnityEditor.PlayModeStateChange.EnteredPlayMode) return;
            GameObject root = null;
            try
            {
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = true;
                root = new GameObject("Rendered allocation diagnostic");
                var bootstrap = root.AddComponent<LovePlusDemoBootstrap>();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(LovePlusDemoBootstrap).GetMethod("ShowInstructionDebug", flags).Invoke(bootstrap, null);
                var page = (LovePlusInstructionDebugPage)typeof(LovePlusDemoBootstrap).GetField("instructionDebugPage", flags).GetValue(bootstrap);
                var session = (LovePlusExternalModelCommandSession)typeof(LovePlusDemoBootstrap).GetField("scenarioFashionSession", flags).GetValue(bootstrap);
                var folder = Path.Combine(Application.persistentDataPath, "PresentationProbe");
                Directory.CreateDirectory(folder);
                var previous = new HashSet<string>(Directory.GetDirectories(folder));
                root.AddComponent<LovePlusPresentationDeviceProbe>().Run(page, session);
                var added = System.Linq.Enumerable.Single(System.Linq.Enumerable.Where(Directory.GetDirectories(folder), value => !previous.Contains(value)));
                var result = Path.Combine(added, "result.txt");
                var deadline = DateTime.UtcNow.AddMinutes(5);
                while (!File.Exists(result) && DateTime.UtcNow < deadline) await System.Threading.Tasks.Task.Delay(100);
                if (!File.Exists(result) || !File.ReadAllText(result).StartsWith("PASS:", StringComparison.Ordinal))
                    throw new InvalidOperationException("Rendered allocation replay failed: " + (File.Exists(result) ? File.ReadAllText(result) : "timeout"));
                Debug.Log("LOVEPLUS_RENDERED_ALLOCATION_REPLAY_OK: " + added);
            }
            catch (Exception exception)
            {
                renderedProbeExit = 1;
                Debug.LogException(exception);
            }
            finally
            {
                LovePlusDemoBootstrap.SkipStartupSequenceForSmokeTests = false;
                if (root != null) UnityEngine.Object.Destroy(root);
                UnityEditor.EditorApplication.isPlaying = false;
            }
        }

        public static void RunFromCommandLine()
        {
            // The editor's default 300-frame history silently drops the beginning
            // of longer device captures, including the startup we need to inspect.
            var setHistory = typeof(ProfilerDriver).GetMethod("SetMaxFrameHistoryLength",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            if (setHistory == null) throw new MissingMethodException("ProfilerDriver.SetMaxFrameHistoryLength");
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Use a separate batchmode editor for device profile reports.");
            // This native session limit does not modify the saved editor preference.
            setHistory.Invoke(null, new object[] { 2000 });
            ReadProfile();
        }

        private static void ReadProfile()
        {
            var input = Environment.GetEnvironmentVariable("LOVEPLUS_PROFILE_INPUT");
            var output = Environment.GetEnvironmentVariable("LOVEPLUS_PROFILE_OUTPUT");
            if (string.IsNullOrEmpty(input) || !File.Exists(input) || string.IsNullOrEmpty(output))
                throw new InvalidOperationException("Set LOVEPLUS_PROFILE_INPUT and LOVEPLUS_PROFILE_OUTPUT.");
            if (!ProfilerDriver.LoadProfile(input, false))
                throw new InvalidDataException("Unity could not read the captured profile: " + input);
            var frames = new List<object>();
            var slowSamples = new List<object>();
            var allFrames = Environment.GetEnvironmentVariable("LOVEPLUS_PROFILE_ALL_FRAMES") == "1";
            for (var frame = ProfilerDriver.firstFrameIndex; frame <= ProfilerDriver.lastFrameIndex; frame++)
            {
                bool slowFrame;
                using (var main = ProfilerDriver.GetRawFrameDataView(frame, 0))
                {
                    if (!main.valid) continue;
                    frames.Add(new { frame, milliseconds = main.frameTimeMs });
                    slowFrame = main.frameTimeMs >= 40;
                }
                for (var thread = 0; ; thread++)
                {
                    using (var data = ProfilerDriver.GetRawFrameDataView(frame, thread))
                    {
                        if (!data.valid) break;
                        var ancestors = new Stack<(int end, string path)>();
                        for (var index = 0; index < data.sampleCount; index++)
                        {
                            while (ancestors.Count > 0 && ancestors.Peek().end < index) ancestors.Pop();
                            var name = data.GetSampleName(index) ?? "<unnamed>";
                            var path = ancestors.Count == 0 ? name : ancestors.Peek().path + "/" + name;
                            var descendants = data.GetSampleChildrenCountRecursive(index);
                            var milliseconds = data.GetSampleTimeMs(index);
                            // Keep the targeted markers even when an improvement
                            // moves publication below the slow-frame threshold.
                            if (((slowFrame || allFrames) && milliseconds >= (allFrames ? .1f : 1f)) ||
                                name.StartsWith("LovePlus.Appearance.", StringComparison.Ordinal))
                                slowSamples.Add(new { frame, thread = data.threadName, index, name, path,
                                    milliseconds, startMs = data.GetSampleStartTimeMs(index) });
                            if (descendants > 0) ancestors.Push((index + descendants, path));
                        }
                    }
                }
            }
            if (frames.Count == 0) throw new InvalidDataException("Captured profile contains no readable frames.");
            File.WriteAllText(output, JsonConvert.SerializeObject(new { input, frames, slowSamples }, Formatting.Indented));
            Debug.Log($"LOVEPLUS_PRESENTATION_PROFILE_READ: frames={frames.Count}, samples={slowSamples.Count}, output={output}");
        }
    }
}
