using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusGalleryUiAssets /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 11;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (LovePlusBuildPreflightAudit.VerifyExtractedSources)
            {
                StageOriginal();
                return;
            }
            ValidateStagedUnityAssets();
        }

        public static void ValidateStagedUnityAssets()
        {
            var capsulePath = "Assets/LovePlusContent/" + LovePlus.Scenario.LovePlusCapsuleGalleryCatalog.ResourcePath + ".json";
            var capsuleAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(capsulePath);
            if (capsuleAsset == null) throw new BuildFailedException("Capsule catalog missing: " + capsulePath);
            var catalog = LovePlus.Scenario.LovePlusCapsuleGalleryCatalog.FromJson(capsuleAsset.text);
            foreach (var rel in new[]
            {
                "Assets/LovePlusContent/LovePlusDemo/Runtime/EventGallery/catalog.json",
                "Assets/LovePlusContent/LovePlusDemo/Runtime/DreamGallery/catalog.json",
                "Assets/LovePlusContent/LovePlusDemo/Runtime/SpecialGallery/catalog.json",
            })
            {
                if (AssetDatabase.LoadAssetAtPath<TextAsset>(rel) == null)
                    throw new BuildFailedException("Staged Gallery catalog missing under unity-assets/: " + rel);
            }
            UnityEngine.Debug.Log("LOVEPLUS_GALLERY_STAGED_ASSETS_OK: capsuleEntries=" + catalog.AllEntries.Count);
        }

        [MenuItem("LovePlus/Demo/Stage Original Gallery UI")]
        public static void StageOriginal()
        {
            ValidateCapsuleSource();
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            RunBuilder(repository, "\"" + Path.Combine(repository, "tools", "LovePlusGalleryUiBuild.py") + "\"");
            RunBuilder(repository, "-m tools.LovePlusEventGalleryCatalog");
            RunBuilder(repository, "-m tools.LovePlusDreamGalleryCatalog");
            RunBuilder(repository, "-m tools.LovePlusSpecialGalleryCatalog");
            RunBuilder(repository, "-m tools.LovePlusGalleryThumbnailBuild", needsPillow: true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        //Read-only input validation, also called before bundle builds. This
        //does not regenerate UI resources or silently repair source metadata.
        public static void ValidateCapsuleSource()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            RunBuilder(repository, "-m tools.LovePlusCapsuleResourceAudit");
            var path = "Assets/LovePlusContent/" + LovePlus.Scenario.LovePlusCapsuleGalleryCatalog.ResourcePath + ".json";
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            if (asset == null) throw new BuildFailedException("Capsule catalog must import as a TextAsset: " + path);
            var catalog = LovePlus.Scenario.LovePlusCapsuleGalleryCatalog.FromJson(asset.text);
            UnityEngine.Debug.Log("LOVEPLUS_CAPSULE_RESOURCE_SOURCE_OK: entries=" + catalog.AllEntries.Count);
        }

        private static void RunBuilder(string repository, string arguments, bool needsPillow = false)
        {
            var python = Application.platform == RuntimePlatform.OSXEditor ? "/usr/bin/python3" : "python3";
            if (needsPillow)
            {
                var configured = Environment.GetEnvironmentVariable("LOVEPLUS_ASSET_PYTHON");
                python = !string.IsNullOrEmpty(configured) ? configured :
                    File.Exists("/opt/homebrew/bin/python3") ? "/opt/homebrew/bin/python3" : python;
            }
            var processInfo = new ProcessStartInfo
            {
                FileName = python,
                Arguments = arguments,
                WorkingDirectory = repository,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var process = Process.Start(processInfo);
            if (process == null) throw new InvalidOperationException("Gallery UI staging failed to start");
            var output = process.StandardOutput.ReadToEnd();
            var errors = process.StandardError.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new BuildFailedException(output + "\n" + errors);
            UnityEngine.Debug.Log("LOVEPLUS_GALLERY_UI_ASSETS: " + output.Trim());
        }
    }
}
