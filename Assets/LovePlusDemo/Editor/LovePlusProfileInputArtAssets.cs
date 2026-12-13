using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusProfileInputArtAssets /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 11;
        public void OnPreprocessBuild(BuildReport report) => Validate();

        public static void Validate()
        {
            const string prefix = "Assets/Resources/LovePlusDemo/UI/ProfileInput/";
            var root = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../unity-assets/bootstrap/LovePlusDemo/UI/ProfileInput"));
            var catalog = JObject.Parse(File.ReadAllText(Path.Combine(root, "catalog.json")));
            var rows = (JArray)catalog["assets"];
            var expected = new[] { "desk", "paper", "pen", "eraser", "highlighters", "title" };
            if ((string)catalog["schema"] != "loveplus-profile-input-art-v1" ||
                !rows.Select(row => (string)row["id"]).OrderBy(id => id).SequenceEqual(expected.OrderBy(id => id)))
                throw new BuildFailedException("Missing profile stationery identities; run tools.LovePlusProfileInputArt.");
            using var hash = SHA256.Create();
            foreach (var row in rows)
            {
                var id = (string)row["id"];
                var path = Path.Combine(root, id + ".png");
                var digest = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + id + ".png");
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(prefix + id + ".png");
                if (digest != (string)row["sha256"] || !File.Exists(path + ".meta") || texture == null || sprite == null ||
                    !LovePlusBuildPreflightAudit.MatchesApprovedDimensions(texture, (int)row["width"], (int)row["height"], 1024))
                    throw new BuildFailedException("Profile art bytes/meta/import dimensions differ: " + id);
            }
        }
    }
}
