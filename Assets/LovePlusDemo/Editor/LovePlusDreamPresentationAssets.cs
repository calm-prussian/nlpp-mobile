using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusDreamPresentationAssets /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 12;
        public void OnPreprocessBuild(BuildReport report)
        {
            if (LovePlusBuildPreflightAudit.VerifyExtractedSources)
            {
                StageOriginal();
                return;
            }
            if (AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Resources/LovePlusDemo/UI/DreamAuxiliary/scroll.json") == null ||
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Resources/LovePlusDemo/UI/DreamAuxiliary/firefly-palettes.json") == null ||
                AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/LovePlusDemo/UI/DreamAuxiliary/Icon_Shake_Phone.png") == null ||
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/LovePlusContent/LovePlusDemo/Runtime/DreamGallery/runtime-catalog.json") == null)
                throw new BuildFailedException("Staged Dream presentation assets missing under unity-assets/; run LovePlus/Demo/Stage Original Dream Presentation.");
        }

        [MenuItem("LovePlus/Demo/Stage Original Dream Presentation")]
        public static void StageOriginal()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            RunGenerator(repository, "-m tools.LovePlusDreamPresentationBuild");
            RunGenerator(repository, "-m tools.LovePlusDreamTextInputCatalog --runtime");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        private static void RunGenerator(string repository, string arguments)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = Application.platform == RuntimePlatform.OSXEditor ? "/usr/bin/python3" : "python3",
                Arguments = arguments,
                WorkingDirectory = repository,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var process = Process.Start(startInfo);
            if (process == null) throw new InvalidOperationException("Dream asset staging failed to start.");
            var output = process.StandardOutput.ReadToEnd();
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new BuildFailedException(output + "\n" + error);
            UnityEngine.Debug.Log("LOVEPLUS_DREAM_ASSETS: " + output.Trim());
        }
    }
}
