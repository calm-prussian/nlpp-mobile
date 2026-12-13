using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LovePlus.Models
{
    public static partial class LovePlusNativeLighting
    {
        private sealed class DrawModel
        {
            public uint[] symbols;
            public int[] slots;
        }

        public sealed class InheritedBinding
        {
            public string Model { get; internal set; }
            public int Slot { get; internal set; }
            public Dictionary<int, int> Tables { get; internal set; }
        }

        // A zero-material/zero-mesh original MDL is a populated composition
        // slot with no draw work. It does not require a placeholder GLB.
        public static bool IsEmptyCompositeModel(string model) =>
            Database.models.TryGetValue(model, out var programs) && programs.Length == 0 &&
            Database.draw_models.TryGetValue(model, out var draw) &&
            draw.symbols.Length == 0 && draw.slots.Length == 0;

        private static readonly Dictionary<string, Texture2D> inheritedTables =
            new Dictionary<string, Texture2D>(StringComparer.Ordinal);

        private static bool SamplerEnabled(Dictionary<int, uint> registers, int sampler)
        {
            var mode = (registers[0x1c3] >> 4) & 15;
            var supported = sampler == 0 ? mode != 1 : sampler == 1 ? mode != 0 && mode != 1 && mode != 5 :
                sampler == 3 ? mode != 0 && mode != 2 && mode != 4 :
                sampler == 6 ? mode != 3 : sampler == 4 || sampler == 5 ? mode == 4 || mode == 5 || mode == 8 : false;
            // PICA Config1 RR/RG/RB bits are reversed relative to sampler IDs.
            var disableBit = sampler >= 4 ? 26 - sampler : 16 + sampler;
            return supported && (registers[0x1c4] & (1u << disableBit)) == 0;
        }

        private static string InheritanceKey(int program, Dictionary<int, int> history) =>
            history == null || history.Count == 0 ? null : program.ToString(CultureInfo.InvariantCulture) + "/" +
                string.Join(",", history.OrderBy(pair => pair.Key).Select(pair =>
                    pair.Key.ToString(CultureInfo.InvariantCulture) + ":" + pair.Value.ToString(CultureInfo.InvariantCulture)));

        private static Dictionary<int, int> ReadInheritance(Material material)
        {
            var value = material.GetTag("LovePlusLightingInheritance", false, "");
            if (value.Length == 0) return null;
            var result = new Dictionary<int, int>();
            foreach (var entry in value.Split(','))
            {
                var pair = entry.Split(':');
                result.Add(int.Parse(pair[0], CultureInfo.InvariantCulture),
                    int.Parse(pair[1], CultureInfo.InvariantCulture));
            }
            return result;
        }

        // Caller supplies ORIGINAL composite registration order, never Unity
        // renderer/load order. 0x6b0c0c registers matname first; a duplicate
        // nonzero matname selects the default association but retains its mesh.
        // 0x6ac6b4 submits material-major meshes. The original default material
        // (0x68d9cc, selected by 0x691550) uploads no LUT; it is not a table reset.
        public static IReadOnlyList<InheritedBinding> ResolveInheritedComposite(IEnumerable<string> modelOrder,
            Dictionary<int, int> precedingTables = null)
        {
            if (Database.draw_models == null) throw new InvalidDataException("Native material-order contract is missing.");
            var claimed = new HashSet<uint>();
            // Each composite starts a fresh material-name registry, but GPU
            // LUT uploads persist across owners in a selected character pass.
            var history = precedingTables ?? new Dictionary<int, int>();
            var result = new List<InheritedBinding>();
            foreach (var model in modelOrder)
            {
                if (!Database.draw_models.TryGetValue(model, out var draw) ||
                    !Database.models.TryGetValue(model, out var programs) || draw.symbols.Length != programs.Length)
                    throw new InvalidDataException("Missing native composite model: " + model);
                for (var slot = 0; slot < programs.Length; slot++)
                {
                    var symbol = draw.symbols[slot];
                    var duplicate = !claimed.Add(symbol) && symbol != 0;
                    if (duplicate || Array.IndexOf(draw.slots, slot) < 0) continue;
                    var programIndex = programs[slot];
                    var program = Database.programs[programIndex];
                    foreach (var table in program.luts) history[table.Key] = programIndex;
                    var inherited = new Dictionary<int, int>();
                    for (var sampler = 0; sampler < 7; sampler++)
                    {
                        if (!SamplerEnabled(program.presets[0], sampler) || program.luts.ContainsKey(sampler)) continue;
                        if (!history.TryGetValue(sampler, out var predecessor))
                            throw new InvalidDataException($"Unresolved native LUT {sampler} before {model}/{slot}; no initial table may be invented.");
                        inherited.Add(sampler, predecessor);
                    }
                    if (inherited.Count != 0)
                        result.Add(new InheritedBinding { Model = model, Slot = slot, Tables = inherited });
                }
            }
            return result;
        }

        public static void ConfigureInherited(Material material, InheritedBinding binding)
        {
            var program = Database.models[binding.Model][binding.Slot];
            ConfigureProgram(material, program, ScenePreset, binding.Tables);
            if (material.GetTag("LovePlusLightingProgram", false, "").Length == 0)
                materials.Add(new WeakReference<Material>(material));
            material.SetOverrideTag("LovePlusLightingProgram", program.ToString(CultureInfo.InvariantCulture));
            var key = InheritanceKey(program, binding.Tables);
            material.SetOverrideTag("LovePlusLightingInheritance", key.Substring(key.IndexOf('/') + 1));
        }

        public static void ConfigureWithInheritedTables(Material material, string modelId, int slot, Dictionary<int, int> tables) =>
            ConfigureInherited(material, new InheritedBinding { Model = modelId, Slot = slot, Tables = tables });

        public static int ConfigureInheritedComposite(IEnumerable<string> modelOrder, IEnumerable<GameObject> roots)
        {
            return ConfigureInheritedMaterials(modelOrder, roots.Where(root => root != null).SelectMany(root =>
                root.GetComponentsInChildren<Renderer>(true)).SelectMany(renderer => renderer.sharedMaterials));
        }

        public static int ConfigureInheritedMaterials(IEnumerable<string> modelOrder, IEnumerable<Material> materials)
        {
            var bindings = ResolveInheritedComposite(modelOrder);
            if (bindings.Count == 0) return 0;
            var targets = materials.Where(material => material != null).Distinct().ToArray();
            var configured = 0;
            foreach (var binding in bindings)
            foreach (var material in targets)
            {
                if (material.GetTag("LovePlusSourceModel", false) != binding.Model ||
                    material.GetTag("LovePlusSourceMaterial", false) != binding.Slot.ToString(CultureInfo.InvariantCulture)) continue;
                ConfigureInherited(material, binding);
                configured++;
            }
            return configured;
        }
    }
}
