using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Models
{
    public static partial class LovePlusNativeMaterialState
    {
        private sealed class TevProgram
        {
            public string kind;
            public float[] rgb_scales;
        }

        private sealed class Data
        {
            public string schema;
            public int[][][] palettes;
            public Dictionary<string, int[]> materials;
            public Dictionary<string, TevProgram[]> tev_programs;
            public Dictionary<string, TevProgram> tev_textures;
            public Dictionary<string, Dictionary<string, ComplexProgram>> complex_programs;
            public RenderStateData render_states;
            public Dictionary<string, LovePlusFashionTextureOverrideData[]> texture_changes;
        }
        private static Data data;
        public static async Task PrepareAsync()
        {
            if (data != null) return;
            data = await LovePlusCatalogPreparation.ReadResourceAsync(
                "LovePlusDemo/NativeMaterialState", Parse);
        }

        private static Data Parse(string json)
        {
            var parsed = JsonConvert.DeserializeObject<Data>(json);
            if (parsed?.schema != "loveplus-native-material-state-v1" || parsed.palettes?.Length != 3)
                throw new InvalidDataException("Invalid native material contract.");
            return parsed;
        }

        private static Data Database
        {
            get
            {
                if (data != null) return data;
                var source = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMaterialState");
                if (source == null) throw new InvalidDataException("Native material contract is missing.");
                data = Parse(source.text);
                return data;
            }
        }

        // 0x203aa0..0x203c64: 20-entry hair ColorKind RGBA table written by 0x5bc07c to TEV Constant 5.
        private static readonly Color[] HairColorKindConstants =
        {
            new Color(1.0f, 1.0f, 1.0f, 1.0f),   // 0
            new Color(1.0f, 1.0f, 1.0f, 1.0f),   // 1
            new Color(0.3f, 0.95f, 1.0f, 1.0f),  // 2
            new Color(1.0f, 0.55f, 0.9f, 1.0f),  // 3
            new Color(1.0f, 0.9f, 0.0f, 1.0f),   // 4
            new Color(0.5f, 0.4f, 1.0f, 1.0f),   // 5
            new Color(1.0f, 0.3f, 0.3f, 1.0f),   // 6
            new Color(1.0f, 0.5f, 0.2f, 1.0f),   // 7
            new Color(1.0f, 1.0f, 1.0f, 1.0f),   // 8
            new Color(0.4f, 1.0f, 1.0f, 1.0f),   // 9
            new Color(0.7f, 0.7f, 1.0f, 1.0f),   // 10
            new Color(0.2f, 0.8f, 0.6f, 1.0f),   // 11
            new Color(1.0f, 0.7f, 0.5f, 1.0f),   // 12
            new Color(0.0f, 0.7f, 0.5f, 1.0f),   // 13
            new Color(1.0f, 1.0f, 0.5f, 1.0f),   // 14
            new Color(1.0f, 0.7f, 1.0f, 1.0f),   // 15
            new Color(1.0f, 0.5f, 0.0f, 1.0f),   // 16
            new Color(0.9f, 0.1f, 0.3f, 1.0f),   // 17
            new Color(0.5f, 0.4f, 1.0f, 1.0f),   // 18
            new Color(1.0f, 0.4f, 1.0f, 1.0f)    // 19
        };

        public static Color Constant5(byte colorKind)
        {
            var signed = unchecked((sbyte)colorKind);
            var index = signed >= 0 && signed < HairColorKindConstants.Length ? signed : 0;
            return HairColorKindConstants[index];
        }

        public static Color Constant0(int storyGirl, uint mode, uint? strength)
        {
            // 0x5bbc50..0x5bbc60: SuntanStrength > 3 clamps to 2 on the render path.
            var rawStrength = strength ?? 1u;
            var level = mode == 0 ? 0 : rawStrength > 3u ? 2 : (int)rawStrength;
            var bytes = Database.palettes[storyGirl][level];
            // 0x5bbc24..0x5bbc4c: SuntanMode 0/1 write alpha 1.0 (255); mode 2 writes alpha 0.0 (0).
            var alpha = (mode & 0xffu) == 2u ? (byte)0 : (byte)255;
            return new Color32((byte)bytes[0], (byte)bytes[1], (byte)bytes[2], alpha);
        }

        public static IReadOnlyList<LovePlusFashionTextureOverrideData> TextureChanges(int package) =>
            Database.texture_changes.TryGetValue(package.ToString(CultureInfo.InvariantCulture), out var changes)
                ? changes : Array.Empty<LovePlusFashionTextureOverrideData>();

        public static void ConfigureTextureProgram(Material material, Texture texture)
        {
            var name = texture.name.StartsWith("Textures__", StringComparison.Ordinal)
                ? texture.name.Substring("Textures__".Length) : texture.name;
            if (!Database.tev_textures.TryGetValue(name, out var program))
                throw new InvalidDataException("No verified reduced TEV program for texture: " + texture.name);
            ConfigureProgram(material, program);
        }

        private static void ConfigureProgram(Material material, TevProgram program)
        {
            if (program == null || !material.HasProperty("_TevRgbScales")) return;
            var expected = material.HasProperty("_HairColor") ? "hair" : "face";
            if (expected == "hair" && program.kind == "lit_texture" && program.rgb_scales?.Length == 2)
            {
                material.SetFloat("_TevLitTexture", 1);
                material.SetVector("_TevRgbScales", new Vector4(program.rgb_scales[0], program.rgb_scales[1], 1, 1));
                return;
            }
            if (program.kind != expected || program.rgb_scales?.Length != 5)
                throw new InvalidDataException("SMAT program does not match reduced shader: " + material.name);
            var scales = program.rgb_scales;
            if (material.HasProperty("_TevLitTexture")) material.SetFloat("_TevLitTexture", 0);
            material.SetVector("_TevRgbScales", new Vector4(scales[0], scales[1], scales[2], scales[3]));
            material.SetFloat("_TevRgbScale4", scales[4]);
        }

        public static void ConfigureModelProgram(Material material, string modelId, int slot)
        {
            if (!material.HasProperty("_TevRgbScales")) return;
            if (!Database.tev_programs.TryGetValue(modelId, out var programs) ||
                slot < 0 || slot >= programs.Length || programs[slot] == null)
                throw new InvalidDataException($"No verified reduced TEV program: {modelId}, material {slot}");
            ConfigureProgram(material, programs[slot]);
        }

        public static void Configure(GameObject root, int storyGirl)
        {
            var identity = root.GetComponent<LovePlusModelIdentity>();
            if (identity == null) throw new InvalidDataException("Missing source model identity.");
            var extra = identity.Document["extras"];
            var sources = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var source in extra?["components"] ?? new JArray())
                sources.Add((string)source["role"], ComponentId((string)source["sourceBone"]));
            var direct = ComponentId((string)extra?["sourceBone"]);
            foreach (var material in root.GetComponentsInChildren<Renderer>(true)
                         .SelectMany(value => value.sharedMaterials).Where(value => value != null).Distinct())
            {
                var match = Regex.Match(material.name, @"(?:^|::)material_(\d+)");
                if (!match.Success) continue;
                var roleEnd = material.name.IndexOf("::", StringComparison.Ordinal);
                var modelId = roleEnd >= 0 && sources.TryGetValue(material.name.Substring(0, roleEnd), out var selected)
                    ? selected : direct;
                if (modelId == null || !Database.materials.TryGetValue(modelId, out var slots)) continue;
                material.SetOverrideTag("LovePlusSourcePackage", modelId.Split('/')[0]);
                var slot = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                if (slot >= slots.Length) throw new InvalidDataException("SMAT material index exceeds source: " + modelId);
                material.SetOverrideTag("LovePlusSourceModel", modelId);
                material.SetOverrideTag("LovePlusSourceMaterial", slot.ToString(CultureInfo.InvariantCulture));
                ConfigureModelProgram(material, modelId, slot);
                ConfigureComplexProgram(material, modelId, slot);
                // Native 0x5ba490 writes all material slots. Only bind slots
                // whose COMB selects constant 2; unused slots need no uploads.
                if (Database.complex_programs.TryGetValue(modelId, out var complexSlots) &&
                    complexSlots.TryGetValue(slot.ToString(CultureInfo.InvariantCulture), out var complex))
                {
                    if (complex.stages.Any(stage => stage[18] == 2))
                        LovePlusNativeFaceColorController.Bind(root, material);
                    // Native 0x223ddc..0x223ef0: Manaka (0) and Nene (2) write eye highlight
                    // TEV Constant 4 (0x6b4900 op 10) from the eyelid controller weight.
                    if ((storyGirl == 0 || storyGirl == 2) && complex.stages.Any(stage => stage[18] == 4))
                        LovePlusNativeFaceColorController.BindBlinkHighlight(root, material);
                }
                LovePlusNativeHeadManm.Bind(root, material, modelId, slot);
                ConfigureRenderState(material, modelId, slot);
                ConfigurePerioralShadowSoftening(material, modelId, slot);
                if (material.HasProperty("_NativeLighting"))
                {
                    if (LovePlusNativeLighting.HasIndependentLookupTables(modelId, slot))
                        LovePlusNativeLighting.Configure(material, modelId, slot);
                    else
                        Debug.LogWarning($"LOVEPLUS_NATIVE_LIGHTING_INHERITED_LUT: {modelId}/{slot}; " +
                            "requires native composite history before appearance publication; cannot render this material in isolation.");
                }
                material.SetOverrideTag("LovePlusConstant0Usage", slots[slot].ToString(CultureInfo.InvariantCulture));
                material.SetOverrideTag("LovePlusStoryGirl", storyGirl.ToString(CultureInfo.InvariantCulture));
            }
        }

        public static void ConfigurePerioralShadowSoftening(Material material, string modelId, int slot)
        {
            if (material == null || !material.HasProperty("_PerioralShadowMask")) return;
            // Only Manaka's face skin mesh (Package_00236/m_face slot 1) exhibits the radial
            // mouth-corner triangle normal dip + thick lip-blush color fusion at downward close-ups.
            var mask = slot == 1 && modelId == "Package_00236/m_face"
                ? new Vector4(0.105f, 0.165f, 0.254f, 0.062f)
                : Vector4.zero;
            material.SetVector("_PerioralShadowMask", mask);
        }

        private static string ComponentId(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            return Path.GetFileName(Path.GetDirectoryName(path)) + "/" + Path.GetFileNameWithoutExtension(path);
        }

        public static void Apply(Material material, uint mode, uint? strength)
        {
            var usage = material.GetTag("LovePlusConstant0Usage", false, "");
            if (usage.Length == 0) return;
            // Original 0x5ba2d0 writes suntan constant 0 only to the character's main
            // composite model, never to independent child accessory props (e.g.
            // Package_05672/*_i_neck_032_00 bridal veil, Package_02423/*_i_neck_028_00,
            // Package_02379/*_i_head_060_00), which own custom translucent SMAT colors.
            if (IsIndependentAccessoryModel(material.GetTag("LovePlusSourceModel", false, ""))) return;
            var girl = int.Parse(material.GetTag("LovePlusStoryGirl", false), CultureInfo.InvariantCulture);
            var color = Constant0(girl, mode, strength);
            if (usage != "0" && material.HasProperty("_NativeConstant0")) material.SetColor("_NativeConstant0", color);
            if (usage == "1" && material.HasProperty("_Color")) material.color = new Color(color.r, color.g, color.b, 1f);
            if (usage == "2" && material.HasProperty("_FaceConstant0")) material.SetColor("_FaceConstant0", color);
        }

        private static bool IsIndependentAccessoryModel(string modelId)
        {
            if (string.IsNullOrEmpty(modelId)) return false;
            var slash = modelId.LastIndexOf('/');
            var name = slash >= 0 ? modelId.Substring(slash + 1) : modelId;
            return name.StartsWith("i_", StringComparison.Ordinal) ||
                name.IndexOf("_i_", StringComparison.Ordinal) >= 0;
        }
    }
}
