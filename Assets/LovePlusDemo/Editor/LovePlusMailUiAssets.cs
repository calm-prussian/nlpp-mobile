using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusMailUiAssets /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 10;
        public void OnPreprocessBuild(BuildReport report)
        {
            if (LovePlusBuildPreflightAudit.VerifyExtractedSources)
            {
                StageOriginal();
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/LovePlusContent/LovePlusDemo/UI/Mail/layouts.json") == null ||
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/LovePlusContent/LovePlusDemo/UI/Mail/ringtones.json") == null)
                throw new BuildFailedException("Staged Mail UI layouts/ringtones missing under unity-assets/; run LovePlus/Demo/Stage Original Mail UI.");
        }

        [MenuItem("LovePlus/Demo/Stage Original Mail UI")]
        public static void StageOriginal()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var processInfo = new ProcessStartInfo
            {
                FileName = Application.platform == RuntimePlatform.OSXEditor ? "/usr/bin/python3" : "python3",
                Arguments = "\"" + Path.Combine(repository, "tools", "LovePlusMailUiBuild.py") + "\"",
                WorkingDirectory = repository,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var process = Process.Start(processInfo);
            if (process == null) throw new InvalidOperationException("Mail UI staging failed to start");
            var output = process.StandardOutput.ReadToEnd();
            var errors = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new BuildFailedException(output + "\n" + errors);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            UnityEngine.Debug.Log("LOVEPLUS_MAIL_UI_ASSETS: " + output.Trim());
        }
    }
}
