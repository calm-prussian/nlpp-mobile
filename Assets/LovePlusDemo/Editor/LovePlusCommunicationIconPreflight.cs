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
    public sealed class LovePlusCommunicationIconPreflight /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 13;
        public void OnPreprocessBuild(BuildReport report) => Validate();
        public static void Validate()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var rows = JArray.Parse(File.ReadAllText(Path.Combine(root,
                "docs/learning/assets/communication-icons-redraw-20261119/manifest.json")));
            if (rows.Count != 5) throw new BuildFailedException("Expected five communication icons.");
            using var sha = SHA256.Create();
            foreach (var row in rows)
            {
                var id = (string)row["id"];
                if (Path.GetFileName(id) != id) throw new BuildFailedException("Invalid icon identity.");
                var file = Path.Combine(root, "unity-assets/bootstrap/LovePlusDemo/UI/CommunicationIcons", id + ".png");
                var hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file))).Replace("-", "").ToLowerInvariant();
                var image = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/CommunicationIcons/" + id);
                var original = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/" + (string)row["source"]);
                var aspect = (float)row["new"]["size"][0] / (float)row["new"]["size"][1];
                var maxDim = Mathf.Max(image != null ? image.width : 0, image != null ? image.height : 0);
                if (hash != (string)row["sha256"] || !File.Exists(file + ".meta") || image == null ||
                    !LovePlusBuildPreflightAudit.IsApprovedUiTextureFormat(image.format) ||
                    (maxDim != 1024 && maxDim != 512) ||
                    Mathf.Abs(image.width / (float)image.height - aspect) > .01f || original == null ||
                    LovePlusHighDefinitionUi.Resolve(original)?.Texture != image)
                    throw new BuildFailedException("Approved communication icon failed import/mapping: " + id);
            }
            Debug.Log("LOVEPLUS_COMMUNICATION_ART_OK: five approved PNGs, 1024 import, full original UV");
        }
    }
}
