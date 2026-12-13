using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativePresentationBundleSmokeTest
    {
        // Reads the actual Android payload, independently of the Editor's
        // source-first LovePlusResources path and its in-memory caches.
        public static void RunFromCommandLine()
        {
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_RELEASE_OUTPUT");
            if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("Set LOVEPLUS_RELEASE_OUTPUT to the scoped bundle output.");
            var bundles = new List<AssetBundle>();
            var observed = new Dictionary<string, byte[]>();
            try
            {
                foreach (var folder in new[] { "native-bundles", "character-bundles" })
                {
                    var index = JsonConvert.DeserializeObject<LovePlusUnityIndex>(File.ReadAllText(Path.Combine(root, folder, "unity-index.json")));
                    if (index.target != "Android" || index.bundles.Length != 1) throw new InvalidDataException("Expected one actual Android group: " + folder);
                    var bundle = AssetBundle.LoadFromFile(Path.Combine(root, folder, index.bundles[0].path));
                    if (bundle == null) throw new InvalidDataException("Cannot read the scoped Android payload: " + folder);
                    bundles.Add(bundle);
                    var ids = folder == "native-bundles"
                        ? new[] { "LovePlusDemo/NativeNonHeadManm", "LovePlusDemo/NativeLighting", "LovePlusDemo/NativeMaterialState" }
                        : new[] { "LovePlusDemo/Characters/NativeMaterials" };
                    foreach (var id in ids)
                    {
                        var row = index.assets.Single(a => a.resource == id);
                        var asset = bundle.LoadAsset<TextAsset>(row.address);
                        var source = File.ReadAllBytes(Path.Combine("unity-assets/content", id + ".json"));
                        if (asset == null || !asset.bytes.SequenceEqual(source))
                            throw new InvalidDataException("Bundled TextAsset differs from its generated source: " + id);
                        observed[id] = asset.bytes;
                    }
                }
                using var sha = SHA256.Create();
                var materialHash = BitConverter.ToString(sha.ComputeHash(observed["LovePlusDemo/NativeMaterialState"])).Replace("-", "").ToLowerInvariant();
                var embedded = JObject.Parse(System.Text.Encoding.UTF8.GetString(observed["LovePlusDemo/Characters/NativeMaterials"]));
                if ((string)embedded["material_contract_sha256"] != materialHash)
                    throw new InvalidDataException("Bundled character materials bind another native STAT contract.");
            }
            finally { foreach (var bundle in bundles) bundle.Unload(true); }
            Debug.Log("LOVEPLUS_NATIVE_PRESENTATION_BUNDLE_OK: four generated TextAssets byte-equal in two actual Android bundles; material contract matches.");
        }
    }
}
