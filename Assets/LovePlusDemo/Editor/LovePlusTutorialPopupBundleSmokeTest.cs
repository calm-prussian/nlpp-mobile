using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTutorialPopupBundleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(LovePlusOfflineBuilder.DefaultBundleOutput(BuildTarget.Android));
            var index = JsonConvert.DeserializeObject<LovePlusUnityIndex>(File.ReadAllText(Path.Combine(root, "unity-index.json")));
            if (index.target != "Android") throw new InvalidDataException("Expected actual Android bundles.");
            const string prefix = "LovePlusDemo/UI/TutorialPopup/";
            var rows = index.assets.Where(value => value.resource.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            if (rows.Length != 57) throw new InvalidDataException("TutorialPopup requires all57 bundle assets.");
            var bundles = new Dictionary<string, AssetBundle>();
            var textures = 0;
            try
            {
                foreach (var row in rows)
                {
                    if (!bundles.TryGetValue(row.bundle, out var bundle))
                    {
                        bundle = AssetBundle.LoadFromFile(Path.Combine(root, row.bundle));
                        if (bundle == null) throw new InvalidDataException("Cannot load actual bundle: " + row.bundle);
                        bundles.Add(row.bundle, bundle);
                    }
                    if (row.resource == prefix + "catalog")
                    {
                        var asset = bundle.LoadAsset<TextAsset>(row.address);
                        if (asset == null) throw new InvalidDataException("The popup catalog is not a bundled TextAsset.");
                        var value = JObject.Parse(asset.text);
                        if ((string)value["schema"] != "loveplus-tutorial-popup-v1" || value["images"].Count() != 44 ||
                            (int)value["closeFrames"] != 39) throw new InvalidDataException("Incorrect bundled popup catalog.");
                    }
                    else
                    {
                        var texture = bundle.LoadAsset<Texture2D>(row.address);
                        var source = Path.Combine("unity-assets/content", row.resource + ".png");
                        var png = File.ReadAllBytes(source);
                        int Word(int offset) => png[offset] << 24 | png[offset + 1] << 16 | png[offset + 2] << 8 | png[offset + 3];
                        if (texture == null || texture.width != Word(16) || texture.height != Word(20))
                            throw new InvalidDataException("Incorrect bundled Texture2D: " + row.resource);
                        textures++;
                    }
                }
            }
            finally { foreach (var bundle in bundles.Values) bundle.Unload(true); }
            Debug.Log("LOVEPLUS_TUTORIAL_POPUP_BUNDLE_OK assets=" + rows.Length + " textures=" + textures + " bundles=" + bundles.Count);
        }
    }
}
