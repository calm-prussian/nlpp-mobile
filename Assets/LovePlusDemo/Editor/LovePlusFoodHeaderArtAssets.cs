using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusFoodHeaderArtAssets /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 11;
        public void OnPreprocessBuild(BuildReport report) => Validate();
        public static void Validate()
        {
            var root = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath,
                "../unity-assets/bootstrap/LovePlusDemo/UI/FoodHeaderArt")) + Path.DirectorySeparatorChar;
            var catalog = JObject.Parse(File.ReadAllText(root + "catalog.json"));
            if ((string)catalog["schema"] != "loveplus-food-header-art-v1" || ((JArray)catalog["assets"]).Count != 47)
                throw new BuildFailedException("Missing approved food header set; run tools.LovePlusFoodHeaderArtBuild.");
            using var hash = SHA256.Create();
            foreach (var row in catalog["assets"])
            {
                var id = (string)row["id"];
                if (id.Contains("/") || id.Contains("..")) throw new BuildFailedException("Invalid food header identity.");
                var path = root + id + ".png";
                var digest = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
                if (digest != (string)row["sha256"] || !File.Exists(path + ".meta"))
                    throw new BuildFailedException("Approved food header bytes/meta differ: " + id);
                var importer = UnityEditor.AssetImporter.GetAtPath("Assets/Resources/LovePlusDemo/UI/FoodHeaderArt/" + id + ".png")
                    as UnityEditor.TextureImporter;
                if (importer == null || importer.GetDefaultPlatformTextureSettings().maxTextureSize <
                    Math.Max((int)row["width"], (int)row["height"]))
                    throw new BuildFailedException("Food header importer would shrink the approved PNG: " + id);
            }
        }
    }
}
