using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusLplusStatusArtPreflight /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 12;
        public void OnPreprocessBuild(BuildReport report) => Validate();
        public static void Validate()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var rows = (JArray)JObject.Parse(File.ReadAllText(Path.Combine(root,
                "docs/learning/assets/lplus-status-icons-redraw-20261119-v2/approved-icons.json")))["assets"];
            if (rows.Count != 5) throw new BuildFailedException("Expected five approved L+ status masters.");
            using var hash = SHA256.Create();
            foreach (var row in rows)
            {
                var file = (string)row["png"];
                if (Path.GetFileName(file) != file) throw new BuildFailedException("Invalid L+ icon name.");
                var path = Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/UI/LplusStatus", file);
                var sha = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
                var image = LovePlusLplusStatusArt.Load((string)row["id"]);
                if (sha != (string)row["pngSha256"] || !File.Exists(path + ".meta") ||
                    !LovePlusBuildPreflightAudit.MatchesApprovedDimensions(image, (int)row["size"][0], (int)row["size"][1], 512) ||
                    !LovePlusBuildPreflightAudit.IsApprovedUiTextureFormat(image.format))
                    throw new BuildFailedException("Missing, changed or downscaled approved L+ icon: " + file);
            }
            Debug.Log("LOVEPLUS_LPLUS_STATUS_ART_PASS count=5 approved-v2 original-size RGBA32");
        }
    }
}
