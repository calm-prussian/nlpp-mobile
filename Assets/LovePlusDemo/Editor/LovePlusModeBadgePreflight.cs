using System;
using System.IO;
using System.Security.Cryptography;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusModeBadgePreflight /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 12;
        public void OnPreprocessBuild(BuildReport report) => Validate();
        public static void Validate()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var rows = (JArray)JObject.Parse(File.ReadAllText(Path.Combine(root,
                "docs/learning/assets/myroom-mode-badges-20261119/approved-icons.json")))["assets"];
            if (rows.Count != 4) throw new BuildFailedException("Expected the four approved mode badges.");
            using var hash = SHA256.Create();
            foreach (var row in rows)
            {
                var file = (string)row["file"];
                if (Path.GetFileName(file) != file) throw new BuildFailedException("Invalid mode badge name.");
                var path = Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/UI/ModeBadges", file);
                var digest = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
                var image = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/ModeBadges/" + Path.GetFileNameWithoutExtension(file));
                if (digest != (string)row["sha256"] || !File.Exists(path + ".meta") || image == null ||
                    !LovePlusBuildPreflightAudit.MatchesApprovedDimensions(image, (int)row["size"][0], (int)row["size"][1], 512) ||
                    !LovePlusBuildPreflightAudit.IsApprovedUiTextureFormat(image.format))
                    throw new BuildFailedException("Missing, changed or downscaled approved mode badge: " + file);
            }
            Debug.Log("LOVEPLUS_MODE_BADGE_ART_OK: approved-v3 count=4 original-size RGBA32");
        }
    }
}
