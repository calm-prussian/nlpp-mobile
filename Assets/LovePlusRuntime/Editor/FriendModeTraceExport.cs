using System;
using System.IO;
using System.Text;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>
    /// Exports the same read-only Friend Mode snapshot as the Development-Build
    /// debug window, directly from a copied save. This lets device validation use
    /// one identical save document without opening or mutating an Editor save.
    /// </summary>
    public static class FriendModeTraceExport
    {
        public const string SaveRootEnvironment = "LOVEPLUS_DEMO_SAVE_ROOT";
        public const string OutputEnvironment = "LOVEPLUS_FRIEND_TRACE_OUTPUT";

        [MenuItem("LovePlus/Verify/Export Friend Mode Trace From Save 01")]
        public static void RunFromMenu()
        {
            var path = ExportFromEnvironment();
            EditorUtility.DisplayDialog("LovePlus", "Friend trace exported:\n" + path, "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                var path = ExportFromEnvironment();
                Debug.Log("LOVEPLUS_FRIEND_TRACE_EXPORT_OK: " + path);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static string Export(string saveRoot, string outputPath)
        {
            if (string.IsNullOrWhiteSpace(saveRoot))
            {
                throw new ArgumentException("Friend trace save root is empty.", nameof(saveRoot));
            }
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                throw new ArgumentException("Friend trace output path is empty.", nameof(outputPath));
            }

            var store = new LovePlusJsonSaveStore(Path.GetFullPath(saveRoot));
            if (!store.TryLoad("save01", out var document))
            {
                throw new FileNotFoundException(
                    "Friend trace requires save01.json in the supplied save root.",
                    Path.Combine(saveRoot, "save01.json"));
            }
            var loaded = LovePlusSaveCodec.Restore(document);
            // Match InitializeDemoCoroutine -> RecreateStoryModeSession on Android.
            // Initialize owner/time context in this in-memory copy; do not save,
            // advance a day, execute a script, or filter these keys from the diff.
            _ = new LovePlusStoryModeSession(loaded.Progression, loaded.ScenarioState,
                loaded.StoryMode, LovePlusStoryModeDemoContent.Create());
            var snapshot = LovePlusFriendModeDebugSnapshot.Capture(
                loaded.Revision,
                loaded.Progression,
                loaded.ScenarioState,
                loaded.StoryMode);
            var fullOutputPath = Path.GetFullPath(outputPath);
            var outputDirectory = Path.GetDirectoryName(fullOutputPath);
            if (!string.IsNullOrEmpty(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }
            File.WriteAllText(
                fullOutputPath,
                JsonConvert.SerializeObject(snapshot, Formatting.Indented),
                new UTF8Encoding(false));
            return fullOutputPath;
        }

        private static string ExportFromEnvironment()
        {
            var saveRoot = Environment.GetEnvironmentVariable(SaveRootEnvironment);
            var outputPath = Environment.GetEnvironmentVariable(OutputEnvironment);
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                outputPath = Path.Combine(
                    Path.GetTempPath(),
                    "loveplus-friend-mode-editor-current.json");
            }
            return Export(saveRoot, outputPath);
        }
    }
}
