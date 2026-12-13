using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusEmbeddedNativeMaterialSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var archive = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Characters/NativeMaterials").text);
            var contract = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMaterialState").text);
            var count = 0;
            foreach (var property in ((JObject)archive["identities"]).Properties())
            {
                var host = new GameObject("Embedded native material regression");
                // Actual Android debug reset loads while the character parent
                // is hidden. Source ownership must also resolve in this state.
                host.SetActive(false);
                try
                {
                    var presentation = host.AddComponent<LovePlusCharacterPresentationController>();
                    presentation.MotionCharacterAxis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl((uint)property.Value["story_girl"]);
                    var avatar = host.AddComponent<LovePlusCharacterAvatarController>();
                    avatar.Initialize(presentation, LovePlusDemoBootstrap.ApplyOriginalUnlitMaterials);
                    var prefab = LovePlus.Content.LovePlusResources.Load<GameObject>(property.Name);
                    LovePlusEmbeddedNativeMaterials.VerifyHash(File.ReadAllBytes("Assets/LovePlusContent/" + property.Name + ".glb"),
                        (string)property.Value["sha256"]);
                    if (!avatar.LoadBaseVisual(prefab, property.Name, LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(property.Name)))
                        throw new InvalidOperationException("Embedded GLB did not load: " + property.Name);
                    var root = avatar.ActiveVisual;
                    var owner = root.GetComponent<LovePlusEmbeddedNativeMaterials>();
                    if (owner == null) throw new InvalidOperationException("Embedded GLB still uses pre-baked materials: " + property.Name);
                    VerifyImmutableTextureReuse(root, prefab, property.Name);
                    presentation.SetDatabase(LovePlusPresentationDocument.FromJson(File.ReadAllText(
                        "Assets/LovePlusContent/LovePlusDemo/Runtime/unity_presentation_v3.json")));
                    var manm = root.GetComponent<LovePlusNativeHeadManm>();
                    if (manm != null)
                    {
                        var enabled = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeHeadManm").text)["face_enabled"];
                        for (var selector = 0; selector < enabled.Count(); selector++)
                        {
                            if (!(bool)enabled[selector]) continue;
                            presentation.RequestFace((uint)selector, false);
                            if (!manm.PlaybackEnabled) throw new InvalidOperationException("Embedded face command did not reach head MANM owner");
                            manm.StepFrames(.5f);
                            break;
                        }
                    }
                    foreach (var material in root.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Distinct())
                    {
                        var model = material.GetTag("LovePlusComplexModel", false, "");
                        var slot = material.GetTag("LovePlusComplexSlot", false, "");
                        if (model.Length == 0 || material.GetInt("_NativeTevCount") == 0)
                            throw new InvalidOperationException("Embedded material lost original SMAT identity");
                        var program = contract["complex_programs"][model][slot];
                        var unit = 0;
                        foreach (var source in program["textures"])
                        {
                            var texture = material.GetTexture(unit == 0 ? "_MainTex" : "_NativeTex" + unit) as Texture2D;
                            if (texture == null || texture.mipmapCount != ((JArray)source["mips"]).Count + 1)
                                throw new InvalidOperationException("Embedded material lost original mip chain: " + model);
                            var paths = new[] { (string)source["path"] }.Concat(source["mips"].Values<string>()).ToArray();
                            for (var level = 0; level < paths.Length; level++)
                            {
                                var original = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                                try
                                {
                                    original.LoadImage(Convert.FromBase64String((string)archive["textures"][paths[level]]["data"]));
                                    if (!original.GetPixels32().SequenceEqual(texture.GetPixels32(level)))
                                        throw new InvalidOperationException("Embedded original texels changed: " + paths[level]);
                                }
                                finally { UnityEngine.Object.DestroyImmediate(original); }
                            }
                            unit++;
                        }
                        count++;
                    }
                    var nativeMaterials = root.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Distinct().ToArray();
                    var roles = property.Value["document"]["extras"]["components"]
                        .Select(component => (string)component["role"])
                        .Where(role => role == "body" || role == "hair").ToArray();
                    if (roles.Length > 0)
                    {
                        if (!avatar.ApplyFashionSlots(prefab, property.Name, Array.Empty<AnimationClip>(), roles))
                            throw new InvalidOperationException("Embedded donor was rejected");
                        var slots = root.GetComponentsInChildren<Transform>(true)
                            .Where(value => value.name.StartsWith("Fashion slot ", StringComparison.Ordinal)).ToArray();
                        foreach (var slotRoot in slots)
                        {
                            var slotOwner = slotRoot.GetComponent<LovePlusEmbeddedNativeMaterials>();
                            if (slotOwner == null || slotOwner.MaterialCount == 0 || slotOwner.TextureCount == 0)
                                throw new InvalidOperationException("Transferred donor still uses legacy material ownership");
                        }
                        var transferred = slots.SelectMany(slotRoot => slotRoot.GetComponentsInChildren<Renderer>(true))
                            .SelectMany(renderer => renderer.sharedMaterials).Distinct().ToArray();
                        if (transferred.Any(material => material == null || material.GetInt("_NativeTevCount") == 0))
                            throw new InvalidOperationException("Destroying donor invalidated transferred native materials");
                        avatar.RetainFashionRoles(Array.Empty<string>());
                        if (transferred.Any(material => material != null) || nativeMaterials.Any(material => material == null))
                            throw new InvalidOperationException("Donor release leaked materials or released the base owner");
                        if (!avatar.SetSkinnedItemAccessory("native-material-test", 0, prefab, property.Name, roles[0]))
                            throw new InvalidOperationException("Skinned donor item was rejected");
                        var itemOwner = root.GetComponentsInChildren<LovePlusEmbeddedNativeMaterials>(true)
                            .Single(value => value != owner);
                        var itemMaterial = itemOwner.GetComponentInChildren<Renderer>(true).sharedMaterial;
                        if (itemOwner.MaterialCount == 0 || itemMaterial.GetInt("_NativeTevCount") == 0)
                            throw new InvalidOperationException("Skinned item retained a legacy material");
                        avatar.RetainItemAccessoryRoles(Array.Empty<string>());
                        if (itemMaterial != null) throw new InvalidOperationException("Skinned item material leaked");
                    }
                    var hostBone = root.GetComponentsInChildren<Transform>(true)
                        .First(value => value.name.StartsWith("bone_", StringComparison.Ordinal));
                    var hostSlot = int.Parse(hostBone.name.Substring(5));
                    if (!avatar.SetAccessory(prefab, property.Name, hostSlot, true))
                        throw new InvalidOperationException("Embedded attached accessory was rejected");
                    var attachedOwner = root.GetComponentsInChildren<LovePlusEmbeddedNativeMaterials>(true)
                        .Single(value => value != owner);
                    var attachedMaterials = attachedOwner.GetComponentsInChildren<Renderer>(true)
                        .SelectMany(renderer => renderer.sharedMaterials).Distinct().ToArray();
                    if (attachedOwner.MaterialCount == 0 || attachedMaterials.Any(material => material.GetInt("_NativeTevCount") == 0))
                        throw new InvalidOperationException("Attached accessory did not receive native materials");
                    avatar.ClearAccessory();
                    if (attachedMaterials.Any(material => material != null))
                        throw new InvalidOperationException("Attached accessory leaked native materials");
                    if (!avatar.SetItemAccessory("attached-item-test", 0, prefab, property.Name, hostSlot))
                        throw new InvalidOperationException("Embedded attached item was rejected");
                    var attachedItem = root.GetComponentsInChildren<LovePlusEmbeddedNativeMaterials>(true)
                        .Single(value => value != owner);
                    var itemTextures = attachedItem.GetComponentsInChildren<Renderer>(true)
                        .SelectMany(renderer => renderer.sharedMaterials).Select(material => material.mainTexture).Distinct().ToArray();
                    if (attachedItem.MaterialCount == 0 || attachedItem.TextureCount == 0)
                        throw new InvalidOperationException("Attached item has no native ownership");
                    VerifyFailedReplacement(avatar, root, prefab, property.Name, hostSlot, attachedItem);
                    avatar.ClearItemAccessories();
                    LovePlusEmbeddedNativeMaterials.ClearPreparedTextures();
                    // These TEXI are shared with the still-live base. Eviction
                    // releases the cache's ownership, not the renderer's lease.
                    if (itemTextures.Any(texture => texture == null) || nativeMaterials.Any(material => material == null))
                        throw new InvalidOperationException("Item release or cache eviction invalidated base materials/textures");
                    avatar.LoadBaseVisual(prefab, property.Name, LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(property.Name));
                    if (nativeMaterials.Any(value => value != null)) throw new InvalidOperationException("Embedded native material release leaked materials");
                    typeof(LovePlusCharacterAvatarController).GetMethod("DestroyObject",
                        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                        .Invoke(null, new object[] { root });
                }
                finally
                {
                    foreach (var owner in host.GetComponentsInChildren<LovePlusEmbeddedNativeMaterials>(true)) owner.Release();
                    LovePlusEmbeddedNativeMaterials.ClearPreparedTextures();
                    UnityEngine.Object.DestroyImmediate(host);
                }
            }
            Debug.Log($"LOVEPLUS_EMBEDDED_NATIVE_MATERIALS_OK: models=8, materials={count}, exact mip texels, release");
        }

        private static void VerifyImmutableTextureReuse(GameObject first, GameObject prefab, string resourcePath)
        {
            var second = UnityEngine.Object.Instantiate(prefab);
            try
            {
                RequireBind(second, resourcePath);
                var original = first.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).ToArray();
                var repeated = second.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).ToArray();
                for (var index = 0; index < original.Length; index++)
                {
                    if (original[index] == repeated[index])
                        throw new InvalidOperationException("Embedded model instances share mutable materials.");
                    if (original[index].mainTexture != repeated[index].mainTexture)
                        throw new InvalidOperationException("Repeated embedded model decodes identical TEXI again.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(second); }
        }

        private static void RequireBind(GameObject root, string resourcePath)
        {
            if (!LovePlusEmbeddedNativeMaterials.TryBind(root, resourcePath))
                throw new InvalidOperationException("Repeated native material binding failed.");
        }

        private static void VerifyFailedReplacement(LovePlusCharacterAvatarController avatar,
            GameObject root, GameObject prefab, string resourcePath, int hostSlot,
            LovePlusEmbeddedNativeMaterials currentItem)
        {
            // Fault injection changes only a temporary instance, never a source
            // asset or the archive. Binding must fail without losing the old item.
            var broken=UnityEngine.Object.Instantiate(prefab);
            broken.SetActive(false);
            var invalid=new Material(LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit"))
                { name="Unresolvable native material symbol" };
            try
            {
                foreach (var renderer in broken.GetComponentsInChildren<Renderer>(true))
                    renderer.sharedMaterials=renderer.sharedMaterials.Select(_ => invalid).ToArray();
                var before=root.GetComponentsInChildren<LovePlusEmbeddedNativeMaterials>(true);
                var rejected=false;
                try { avatar.SetItemAccessory("attached-item-test",1,broken,resourcePath,hostSlot); }
                catch (InvalidDataException) { rejected=true; }
                if (!rejected || currentItem == null || currentItem.MaterialCount == 0)
                    throw new InvalidOperationException("Failed item binding destroyed the previous item");
                var after=root.GetComponentsInChildren<LovePlusEmbeddedNativeMaterials>(true);
                if (!before.SequenceEqual(after))
                    throw new InvalidOperationException("Failed item binding left a temporary owner in the character");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(broken);
                UnityEngine.Object.DestroyImmediate(invalid);
            }
        }
    }
}
