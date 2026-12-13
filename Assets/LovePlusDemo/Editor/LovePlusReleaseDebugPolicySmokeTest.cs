using System;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.Build.Player;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusReleaseDebugPolicySmokeTest
    {
        // Compiles the actual Android player preprocessor branch without
        // rebuilding/moving user assets or replacing an installed tester APK.
        public static void CompileNonDevelopmentPlayerFromCommandLine()
        {
            try
            {
                var output = Path.GetFullPath("build/friend-nondevelopment-player-scripts");
                Directory.CreateDirectory(output);
                var result = PlayerBuildInterface.CompilePlayerScripts(new ScriptCompilationSettings
                {
                    group = BuildTargetGroup.Android,
                    target = BuildTarget.Android,
                    options = ScriptCompilationOptions.None
                }, output);
                Require(result.assemblies != null && result.assemblies.Any(path =>
                    Path.GetFileName(path) == "Assembly-CSharp.dll"), "Android player compilation produced no game assembly");
                using var sha = SHA256.Create();
                var assemblies = result.assemblies.Select(path => Path.IsPathRooted(path) ? path : Path.Combine(output, path))
                    .OrderBy(path => path, StringComparer.Ordinal)
                    .Select(path => new {
                        path,
                        sha256 = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant()
                    }).ToArray();
                File.WriteAllText(Path.Combine(output, "compilation-report.json"), JsonConvert.SerializeObject(new {
                    target = "Android", compilation_options = "None", development = false,
                    scope = "Actual non-Development player scripts; not APK, IL2CPP, or on-device UI validation", assemblies
                }, Formatting.Indented));
                Debug.Log("LOVEPLUS_NONDEVELOPMENT_PLAYER_COMPILE_OK assemblies=" + assemblies.Length);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunFromCommandLine()
        {
            try
            {
                var flags = BindingFlags.Static | BindingFlags.NonPublic;
                var type = typeof(LovePlusDemoBootstrap);
                var tools = type.GetMethod("ShouldAllowDeveloperTools", flags);
                var title = type.GetMethod("ShouldOpenTitleInstructionDebug", flags);
                var overlay = type.GetMethod("ShouldAllowScenarioDebugUi", flags);
                Require(tools != null && title != null && overlay != null,
                    "Missing build gate for title instruction-debug entry");
                var contexts = 0;
                foreach (var editor in new[] { false, true })
                foreach (var development in new[] { false, true })
                {
                    var allowed = editor || development;
                    Require((bool)tools.Invoke(null, new object[] { editor, development }) == allowed,
                        "Developer tools exposed outside Editor/Development");
                    for (var selection = -1; selection <= 6; selection++)
                    {
                        Require((bool)title.Invoke(null, new object[] { selection, editor, development }) ==
                            (selection == 4 && allowed), "Title debug gate differs");
                        contexts++;
                    }
                    foreach (var gameplay in new[] { false, true })
                    foreach (var summary in new[] { false, true })
                    {
                        Require((bool)overlay.Invoke(null, new object[] { editor, development, gameplay, summary }) ==
                            (allowed && (gameplay || summary)), "Overlay debug gate differs");
                        contexts++;
                    }
                }
                Debug.Log("LOVEPLUS_RELEASE_DEBUG_POLICY_OK contexts=" + contexts);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
