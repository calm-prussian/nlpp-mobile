using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Content.Editor
{
    public static class OfflineBundleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT")
                ?? "resource/runtime-content/v1");
            LovePlusOfflineContent.ValidateRoot(root);
            var mount = LovePlusResources.Mount(root);
            while (mount.MoveNext())
                if (mount.Current is AssetBundleCreateRequest request && request.assetBundle == null)
                    throw new Exception("Bundle mount failed.");
            var index = JsonConvert.DeserializeObject<LovePlusUnityIndex>(File.ReadAllText(Path.Combine(root, "unity-index.json")));
            foreach (var girl in new[] { "manaka", "rinko", "nene" })
            {
                var name = "LovePlusDemo/Characters/" + girl + "_opening_presentation_animated";
                Require(LovePlusResources.Load<GameObject>(name) != null, "baseline " + girl);
                Require(LovePlusResources.LoadAll<AnimationClip>(name).Length > 0, "clips " + girl);
            }
            foreach (var category in new[] { "HighDefinition/Backgrounds/", "HighDefinition/EventSprites/", "UI/Title/" })
            {
                var images = index.assets.Where(a => a.resource.StartsWith("LovePlusDemo/" + category, StringComparison.Ordinal) &&
                    (a.address.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                     a.address.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                     a.address.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase))).ToArray();
                Require(images.Length > 0, "catalog images " + category);
                foreach (var shard in images.GroupBy(a => a.bundle))
                {
                    var entry = shard.First();
                    var texture = LovePlusResources.Load<Texture2D>(entry.resource);
                    Require(texture != null, "texture " + entry.resource);
                    Require(LovePlusResources.Load<Sprite>(entry.resource) != null, "sprite " + entry.resource);
                    if (category.StartsWith("HighDefinition/", StringComparison.Ordinal))
                        Require(texture.width == 941 && texture.height == 1672, "HD dimensions " + entry.resource);
                }
            }
            var audio = index.assets.First(a => a.bundle.StartsWith("audio/") && a.address.EndsWith(".wav"));
            Require(LovePlusResources.Load<AudioClip>(audio.resource) != null, "external AudioClip");
            Require(LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMaterialState") != null, "material contract");
            Require(LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit") != null, "bootstrap shader");
            Require(LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular") != null, "bootstrap font");
            Require(File.Exists(Path.Combine(root, "scene-data/scene_data_index_v1.json")) ||
                File.Exists(LovePlusResources.StreamingPath("LovePlusDemo/Scenario/scene_data_index_v1.json")), "scenario index");
            Debug.Log("LOVEPLUS_OFFLINE_BUNDLE_LOAD_OK: bundles=" + index.bundles.Length);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception("Offline bundle regression: " + message);
        }
    }
}
