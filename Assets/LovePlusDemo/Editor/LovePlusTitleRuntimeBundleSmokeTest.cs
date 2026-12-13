using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusTitleRuntimeBundleSmokeTest
    {
        public static void Run(string root)
        {
            var index = JsonConvert.DeserializeObject<LovePlusUnityIndex>(
                File.ReadAllText(Path.Combine(root, "unity-index.json")));
            var record = index.assets.Single(asset => asset.resource ==
                "LovePlusDemo/Runtime/title_presentation_pack_v1");
            var bundle = AssetBundle.LoadFromFile(Path.Combine(root, record.bundle));
            if (bundle == null) throw new InvalidDataException("Cannot read the Title Android payload.");
            try
            {
                var text = bundle.LoadAsset<TextAsset>(record.address);
                if (text == null) throw new InvalidDataException("Title catalog is missing inside its bundle.");
                using var sha = SHA256.Create();
                var source = File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json");
                if (!sha.ComputeHash(text.bytes).SequenceEqual(sha.ComputeHash(source)))
                    throw new InvalidDataException("Bundled Title catalog differs from the verified source.");
                var pack = JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(text.text);
                if (pack?.backgrounds?.Length != 8 || pack.menu?.button?.Act(6) == null ||
                    pack.state_a?.logo?.Act(2) == null ||
                    pack.backgrounds.Any(background => background.layout.panes[0].origin_y != "Center"))
                    throw new InvalidDataException("Bundled Title omits the original acts or corrected origins.");
                Debug.Log("LOVEPLUS_TITLE_RUNTIME_BUNDLE_OK: actual Android TextAsset matches source SHA256, eight backgrounds and original UI acts");
            }
            finally { bundle.Unload(true); }
        }
    }
}
