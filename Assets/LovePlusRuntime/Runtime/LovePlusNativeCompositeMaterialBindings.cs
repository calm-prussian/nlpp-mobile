using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LovePlus.Models
{
    // Owns only default replacement materials, never imported source materials.
    // Each Apply is prepared completely before changing any visible renderer.
    public sealed class LovePlusNativeCompositeMaterialBindings
    {
        public readonly struct Composite
        {
            public readonly IEnumerable<string> Models;
            public readonly IEnumerable<Renderer> Renderers;
            public Composite(IEnumerable<string> models, IEnumerable<Renderer> renderers)
            { Models = models; Renderers = renderers; }
        }

        private sealed class Binding
        {
            public Material Source;
            public Material Default;
        }

        private Dictionary<Renderer, Binding> bindings = new Dictionary<Renderer, Binding>();
        public int Count => bindings.Count;

        public Material SourceMaterial(Renderer renderer) => bindings.TryGetValue(renderer, out var binding)
            ? binding.Source : renderer.sharedMaterial;

        public void Apply(IEnumerable<Composite> composites)
        {
            var requested = new Dictionary<Renderer, Material>();
            foreach (var composite in composites)
            {
                var draws = LovePlusNativeLighting.ResolveCompositeDrawOrder(composite.Models)
                    .GroupBy(draw => (draw.Model, draw.Mesh)).ToDictionary(group => group.Key, group => group.ToArray());
                foreach (var renderer in composite.Renderers)
                {
                    if (renderer.sharedMaterials.Length != 1 ||
                        !LovePlusLoadedDebugModel.TryParseSourcePrimitiveIndex(renderer.name, out var mesh))
                        throw new InvalidDataException("Native association requires a source-identified primitive renderer.");
                    var source = SourceMaterial(renderer);
                    if (source == null || !draws.TryGetValue((source.GetTag("LovePlusSourceModel", false), mesh), out var matches) ||
                        !int.TryParse(source.GetTag("LovePlusSourceMaterial", false), NumberStyles.Integer, CultureInfo.InvariantCulture, out var slot) ||
                        matches.Any(draw => draw.SourceMaterialSlot != slot))
                        throw new InvalidDataException("Published primitive does not match original material metadata: " + renderer.name);
                    var defaults = matches.Count(draw => draw.MaterialSlot < 0);
                    if (defaults != 0 && defaults != matches.Length)
                        throw new InvalidDataException("Repeated source primitives need explicit registration-instance identity; cannot guess default association.");
                    if (defaults != 0) requested.Add(renderer, source);
                }
            }
            var next = new Dictionary<Renderer, Binding>();
            var created = new List<Material>();
            try
            {
                foreach (var pair in requested)
                {
                    if (bindings.TryGetValue(pair.Key, out var retained) && retained.Source == pair.Value)
                    { next.Add(pair.Key, retained); continue; }
                    var material = LovePlusNativeMaterialState.CreateDefaultMaterial();
                    created.Add(material);
                    material.SetOverrideTag("LovePlusSourceModel", pair.Value.GetTag("LovePlusSourceModel", false));
                    material.SetOverrideTag("LovePlusSourceMaterial", "-1");
                    next.Add(pair.Key, new Binding { Source = pair.Value, Default = material });
                }
            }
            catch
            {
                foreach (var material in created) Release(material);
                throw;
            }
            foreach (var pair in bindings)
            {
                if (next.TryGetValue(pair.Key, out var retained) && ReferenceEquals(pair.Value, retained)) continue;
                if (pair.Key != null && pair.Key.sharedMaterial == pair.Value.Default)
                    pair.Key.sharedMaterial = pair.Value.Source;
                Release(pair.Value.Default);
            }
            foreach (var pair in next) pair.Key.sharedMaterial = pair.Value.Default;
            bindings = next;
        }

        public void Clear()
        {
            foreach (var pair in bindings)
            {
                if (pair.Key != null && pair.Key.sharedMaterial == pair.Value.Default)
                    pair.Key.sharedMaterial = pair.Value.Source;
                Release(pair.Value.Default);
            }
            bindings.Clear();
        }

        private static void Release(Material material)
        {
            if (material == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(material);
            else UnityEngine.Object.DestroyImmediate(material);
        }
    }
}
