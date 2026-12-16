using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>
    /// Syncs docs/known-issues.txt and root CONTRIBUTORS.md into Assets/LovePlusDemo/Resources/
    /// before player builds so Android/iOS packages always embed the latest texts for offline use.
    /// </summary>
    public sealed class LovePlusKnownIssuesSync : IPreprocessBuildWithReport
    {
        public const string DocsRelativePath = "docs/known-issues.txt";
        public const string EmbeddedResourcePath = "Assets/LovePlusDemo/Resources/LovePlusKnownIssues.txt";
        public const string ContributorsDocsRelativePath = "CONTRIBUTORS.md";
        public const string ContributorsEmbeddedResourcePath = "Assets/LovePlusDemo/Resources/LovePlusContributors.txt";

        public int callbackOrder => -100;

        public void OnPreprocessBuild(BuildReport report)
        {
            SyncFromDocs();
            SyncContributorsFromDocs();
        }

        [MenuItem("LovePlus/Sync Known Issues Text From docs")]
        public static void SyncFromDocs()
        {
            SyncTextAsset(DocsRelativePath, EmbeddedResourcePath);
        }

        [MenuItem("LovePlus/Sync Contributors Text From CONTRIBUTORS.md")]
        public static void SyncContributorsFromDocs()
        {
            SyncTextAsset(ContributorsDocsRelativePath, ContributorsEmbeddedResourcePath);
        }

        private static void SyncTextAsset(string sourceRelativePath, string embeddedAssetPath)
        {
            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var sourcePath = Path.Combine(projectRoot, sourceRelativePath);
            if (!File.Exists(sourcePath))
                return;

            var targetPath = Path.Combine(projectRoot, embeddedAssetPath);
            var targetDir = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(targetDir))
                Directory.CreateDirectory(targetDir);

            var content = File.ReadAllText(sourcePath);
            if (File.Exists(targetPath) && File.ReadAllText(targetPath) == content)
                return;

            File.WriteAllText(targetPath, content);
            AssetDatabase.ImportAsset(embeddedAssetPath, ImportAssetOptions.ForceUpdate);
        }
    }
}
