using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>
    /// Syncs docs/known-issues.txt into Assets/LovePlusDemo/Resources/LovePlusKnownIssues.txt
    /// before player builds so Android/iOS packages always embed the latest known-issues text.
    /// </summary>
    public sealed class LovePlusKnownIssuesSync : IPreprocessBuildWithReport
    {
        public const string DocsRelativePath = "docs/known-issues.txt";
        public const string EmbeddedResourcePath = "Assets/LovePlusDemo/Resources/LovePlusKnownIssues.txt";

        public int callbackOrder => -100;

        public void OnPreprocessBuild(BuildReport report)
        {
            SyncFromDocs();
        }

        [MenuItem("LovePlus/Sync Known Issues Text From docs")]
        public static void SyncFromDocs()
        {
            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var sourcePath = Path.Combine(projectRoot, DocsRelativePath);
            if (!File.Exists(sourcePath))
                return;

            var targetPath = Path.Combine(projectRoot, EmbeddedResourcePath);
            var targetDir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(targetDir))
                Directory.CreateDirectory(targetDir);

            var content = File.ReadAllText(sourcePath);
            if (File.Exists(targetPath) && File.ReadAllText(targetPath) == content)
                return;

            File.WriteAllText(targetPath, content);
            AssetDatabase.ImportAsset(EmbeddedResourcePath, ImportAssetOptions.ForceUpdate);
        }
    }
}
