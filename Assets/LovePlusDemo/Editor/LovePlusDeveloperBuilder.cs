using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Opt-in iteration settings, restricted to the fixed build worker.</summary>
    public static class LovePlusDeveloperBuilder
    {
        public static void BuildFromCommandLine()
        {
            var worker = Environment.GetEnvironmentVariable("LOVEPLUS_PIPELINE_WORKER");
            var project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            if (string.IsNullOrEmpty(worker) || Path.GetFullPath(worker) != project)
                throw new InvalidOperationException("Use LovePlusDevPipeline in the configured build worker.");
            var profile = Environment.GetEnvironmentVariable("LOVEPLUS_PIPELINE_PROFILE");
            if (profile != "fast" && profile != "release")
                throw new InvalidOperationException("Specify fast or release build profile.");
            var fast = profile == "fast";
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android,
                fast ? Il2CppCodeGeneration.OptimizeSize : Il2CppCodeGeneration.OptimizeSpeed);
            PlayerSettings.SetIl2CppCompilerConfiguration(BuildTargetGroup.Android,
                fast ? Il2CppCompilerConfiguration.Debug : Il2CppCompilerConfiguration.Release);
            Debug.Log("LOVEPLUS_DEVELOPER_BUILD_PROFILE: " + profile +
                "; fast builds are for UI/function checks, not performance acceptance.");
            var bundles = Environment.GetEnvironmentVariable("LOVEPLUS_PIPELINE_BUNDLES");
            if (bundles == "1")
                LovePlusOfflineBuilder.BuildBundles();
            else if (bundles == "schedule")
                LovePlusOfflineBuilder.BuildScheduleIconBundles(
                    Path.Combine(Environment.GetEnvironmentVariable("LOVEPLUS_RELEASE_OUTPUT"), "schedule-bundles"));
            LovePlusOfflineBuilder.BuildApkFromCommandLine();
        }
    }
}
