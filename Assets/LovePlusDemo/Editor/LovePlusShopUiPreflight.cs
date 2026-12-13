using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusShopUiPreflight /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 12;
        public void OnPreprocessBuild(BuildReport report) => Validate();
        public static void Validate()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, "../unity-assets/bootstrap/LovePlusDemo/UI/Shop"));
            var catalog = JObject.Parse(File.ReadAllText(Path.Combine(root, "catalog.json")));
            if ((string)catalog["schema"] != "loveplus-shop-ui-v1" || ((JArray)catalog["images"]).Count != 32)
                throw new BuildFailedException("Prepare original store UI with tools.LovePlusShopUiBuild.");
            using var hash = SHA256.Create();
            foreach (var row in catalog["images"])
            {
                var name = (string)row["name"];
                if (name.Contains("/") || name.Contains("..")) throw new BuildFailedException("Invalid shop art identity.");
                var path = Path.Combine(root, name + ".png");
                var digest = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
                if (digest != (string)row["sha256"] || !File.Exists(path + ".meta"))
                    throw new BuildFailedException("Missing/changed original shop artwork: " + name);
                var image = LovePlusShopUiAssets.OriginalTexture(name);
                if (image.width != (int)row["width"] || image.height != (int)row["height"])
                    throw new BuildFailedException("Shop artwork import dimensions differ: " + name);
            }
            var artRoot = Path.GetFullPath(Path.Combine(root, "../ShopRedraw"));
            var art = JObject.Parse(File.ReadAllText(Path.Combine(artRoot, "catalog.json")));
            if ((string)art["schema"] != "loveplus-shop-redraw-v1" || (int)art["scale"] != 8 || ((JArray)art["images"]).Count != 32)
                throw new BuildFailedException("Prepare the complete32-image shop redraw set.");
            foreach (var row in art["images"])
            {
                var name = (string)row["name"];
                if (name.Contains("/") || name.Contains("..")) throw new BuildFailedException("Invalid shop redraw identity.");
                var path = Path.Combine(artRoot, name + ".png");
                var digest = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
                if (digest != (string)row["sha256"] || !File.Exists(path + ".meta"))
                    throw new BuildFailedException("Missing/changed shop redraw: " + name);
                var image = LovePlusShopUiAssets.Texture(name);
                if (!LovePlusBuildPreflightAudit.MatchesApprovedDimensions(image, (int)row["width"], (int)row["height"], 1024))
                    throw new BuildFailedException("Downscaled shop redraw: " + name);
            }
        }
    }
}
