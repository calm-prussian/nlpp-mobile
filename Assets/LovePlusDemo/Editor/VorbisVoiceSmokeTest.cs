using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class VorbisVoiceSmokeTest
    {
        public static void ValidateAndBuildProbeFromCommandLine()
        {
            RunFromCommandLine();
            LovePlus.Content.Editor.OfflineContentSmokeTest.RunFromCommandLine();
            LovePlus.Content.Editor.OfflineContentSmokeTest.RunReleaseArchivesFromCommandLine();
            BuildProbeFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath("unity-assets/test-fixtures/unity-vorbis-fixture");
            var result = LovePlusVorbisSmokeProbe.Run(root);
            File.WriteAllText("build/audio-native/unity-editor-results.json", result);
            Debug.Log("LOVEPLUS_VORBIS_EDITOR_OK");
        }

        public static void BuildProbeFromCommandLine()
        {
            var oldId = PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android);
            var oldName = PlayerSettings.productName;
            var oldBackend = PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android);
            var oldArchitectures = PlayerSettings.Android.targetArchitectures;
            var oldScenes = EditorSceneManager.GetSceneManagerSetup();
            const string scenePath = "Assets/LovePlusVorbisProbe.unity";
            if (File.Exists(scenePath)) throw new IOException("Probe scene already exists.");
            try
            {
                PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "dev.loveplus.vorbisprobe");
                PlayerSettings.productName = "LovePlus Vorbis Validation";
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("Probe").AddComponent<LovePlusVorbisSmokeProbe>();
                EditorSceneManager.SaveScene(scene, scenePath);
                Directory.CreateDirectory("Builds/AudioTrial");
                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes = new[] { scenePath }, target = BuildTarget.Android,
                    locationPathName = "Builds/AudioTrial/LovePlusVorbisProbe.apk", options = BuildOptions.Development });
                if (report.summary.result != BuildResult.Succeeded) throw new Exception("Probe build failed.");
            }
            finally
            {
                PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, oldId);
                PlayerSettings.productName = oldName;
                PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, oldBackend);
                PlayerSettings.Android.targetArchitectures = oldArchitectures;
                try
                {
                    if (Array.Exists(oldScenes, entry => entry.isLoaded && entry.isActive))
                        EditorSceneManager.RestoreSceneManagerSetup(oldScenes);
                    else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                }
                finally { AssetDatabase.DeleteAsset(scenePath); }
            }
        }
    }
}
