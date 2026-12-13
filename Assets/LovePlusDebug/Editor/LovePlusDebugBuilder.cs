using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Debugging;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LovePlus.Debugging.Editor
{
    public static class LovePlusDebugBuilder
    {
        public const string ScenePath = "Assets/LovePlusDebug/Scenes/LovePlusDebug.unity";
        public const string AndroidOutput = "Builds/Android/LovePlusDebugRunner-dev.apk";
        public const string AndroidApplicationIdentifier = "dev.loveplus.mobile.debugrunner";

        private static readonly string[] ExcludedGeneratedAssets =
        {
            "Assets/StreamingAssets",
            "Assets/Resources/LovePlusDemo/Audio",
            "Assets/Resources/LovePlusDemo/Backgrounds",
            "Assets/Resources/LovePlusDemo/Characters",
            "Assets/Resources/LovePlusDemo/Runtime",
            "Assets/Resources/LovePlusDemo/UI",
            "Assets/Resources/LovePlusDemo/Yarn"
        };

        [MenuItem("LovePlus/Debug Runner/Build Scene")]
        public static void BuildScene()
        {
            var scene = EditorSceneManager.NewScene(
                NewSceneSetup.EmptyScene,
                NewSceneMode.Single);
            var bootstrap = new GameObject("LovePlus Debug Bootstrap");
            bootstrap.AddComponent<LovePlusDebugBootstrap>();
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
            {
                throw new InvalidOperationException("Could not save debug scene: " + ScenePath);
            }
            ApplyPlayerSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("LOVEPLUS_DEBUG_SCENE_BUILT: " + ScenePath);
        }

        public static void BuildSceneFromCommandLine()
        {
            ExcludedAssetScope.Recover();
            BuildScene();
            Debug.Log("LOVEPLUS_DEBUG_SCENE_V1_OK");
        }

        [MenuItem("LovePlus/Debug Runner/Build Android Development APK")]
        public static void BuildAndroidDevelopment()
        {
            ExcludedAssetScope.Recover();
            BuildScene();
            ApplyAndroidDevelopmentSettings();
            Directory.CreateDirectory(Path.GetDirectoryName(AndroidOutput));
            if (File.Exists(AndroidOutput))
            {
                File.Delete(AndroidOutput);
            }

            using (new ExcludedAssetScope(ExcludedGeneratedAssets))
            {
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { ScenePath },
                    locationPathName = AndroidOutput,
                    target = BuildTarget.Android,
                    options = BuildOptions.Development |
                        BuildOptions.AllowDebugging |
                        BuildOptions.CleanBuildCache
                });
                if (report.summary.result != BuildResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        "Debug Android build failed: " + report.summary.result);
                }
                Debug.Log(
                    "LOVEPLUS_DEBUG_ANDROID_APK_OK: path=" + AndroidOutput +
                    ", bytes=" + report.summary.totalSize);
            }
        }

        public static void BuildAndroidDevelopmentFromCommandLine() =>
            BuildAndroidDevelopment();

        private static void ApplyPlayerSettings()
        {
            PlayerSettings.productName = "LovePlus Debug Runner";
            PlayerSettings.companyName = "LovePlus Fan Port Prototype";
            PlayerSettings.bundleVersion = "0.14-debug";
            PlayerSettings.Android.bundleVersionCode = 14;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
            PlayerSettings.SetApplicationIdentifier(
                BuildTargetGroup.Android,
                AndroidApplicationIdentifier);
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.defaultScreenWidth = 360;
            PlayerSettings.defaultScreenHeight = 640;
            PlayerSettings.resizableWindow = false;
        }

        private static void ApplyAndroidDevelopmentSettings()
        {
            PlayerSettings.SetScriptingBackend(
                BuildTargetGroup.Android,
                ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            EditorUserBuildSettings.buildAppBundle = false;
            AssetDatabase.SaveAssets();
        }

        private sealed class ExcludedAssetScope : IDisposable
        {
            private const string BackupRelativePath = "build/debug-runner-excluded";
            private const string ManifestFileName = "manifest.txt";
            private readonly string projectRoot;
            private bool disposed;

            public ExcludedAssetScope(IEnumerable<string> assetPaths)
            {
                projectRoot = ProjectRoot;
                Recover();
                var paths = assetPaths
                    .Where(path => Directory.Exists(Path.Combine(projectRoot, path)))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                var backupRoot = Path.Combine(projectRoot, BackupRelativePath);
                Directory.CreateDirectory(backupRoot);
                File.WriteAllLines(Path.Combine(backupRoot, ManifestFileName), paths);
                try
                {
                    foreach (var path in paths)
                    {
                        MoveToBackup(projectRoot, backupRoot, path);
                    }
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                }
                catch
                {
                    Restore(projectRoot, backupRoot);
                    throw;
                }
            }

            public static void Recover()
            {
                var projectRoot = ProjectRoot;
                Restore(projectRoot, Path.Combine(projectRoot, BackupRelativePath));
            }

            public void Dispose()
            {
                if (disposed)
                {
                    return;
                }
                disposed = true;
                Restore(projectRoot, Path.Combine(projectRoot, BackupRelativePath));
            }

            private static string ProjectRoot =>
                Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

            private static void MoveToBackup(
                string root,
                string backupRoot,
                string relativePath)
            {
                var source = Path.Combine(root, relativePath);
                var destination = Path.Combine(backupRoot, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                if (Directory.Exists(destination) || File.Exists(destination))
                {
                    throw new IOException("Debug build backup already exists: " + destination);
                }
                Directory.Move(source, destination);
                var sourceMeta = source + ".meta";
                if (File.Exists(sourceMeta))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(destination + ".meta"));
                    File.Move(sourceMeta, destination + ".meta");
                }
            }

            private static void Restore(string root, string backupRoot)
            {
                var manifest = Path.Combine(backupRoot, ManifestFileName);
                if (!File.Exists(manifest))
                {
                    return;
                }
                var paths = File.ReadAllLines(manifest)
                    .Where(path => !string.IsNullOrWhiteSpace(path))
                    .Reverse()
                    .ToArray();
                foreach (var relativePath in paths)
                {
                    var backup = Path.Combine(backupRoot, relativePath);
                    var destination = Path.Combine(root, relativePath);
                    if (Directory.Exists(backup))
                    {
                        if (Directory.Exists(destination) || File.Exists(destination))
                        {
                            throw new IOException(
                                "Cannot restore debug build backup over existing path: " + destination);
                        }
                        Directory.CreateDirectory(Path.GetDirectoryName(destination));
                        Directory.Move(backup, destination);
                    }
                    var backupMeta = backup + ".meta";
                    if (File.Exists(backupMeta))
                    {
                        if (File.Exists(destination + ".meta"))
                        {
                            throw new IOException(
                                "Cannot restore debug build meta over existing path: " + destination + ".meta");
                        }
                        File.Move(backupMeta, destination + ".meta");
                    }
                }
                File.Delete(manifest);
                DeleteEmptyDirectories(backupRoot);
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            }

            private static void DeleteEmptyDirectories(string root)
            {
                if (!Directory.Exists(root))
                {
                    return;
                }
                foreach (var directory in Directory.GetDirectories(root))
                {
                    DeleteEmptyDirectories(directory);
                }
                if (!Directory.EnumerateFileSystemEntries(root).Any())
                {
                    Directory.Delete(root);
                }
            }
        }
    }
}
