using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeMaterialBindingSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/native-draw-order/material-association-api.json"));
            Require((string)fixture["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Unverified original association fixture");
            var bindings = new LovePlusNativeCompositeMaterialBindings();
            var renderers = new Dictionary<(string model, int mesh), Renderer>();
            var originals = new Dictionary<Renderer, Material>();
            try
            {
                foreach (var model in fixture["cases"].SelectMany(row => row["owners"]).SelectMany(owner => owner)
                    .Select(value => (string)value).Distinct())
                foreach (var draw in LovePlusNativeLighting.ResolveCompositeDrawOrder(new[] { model }))
                {
                    var renderer = new GameObject("mesh_" + draw.Mesh).AddComponent<MeshRenderer>();
                    var source = new Material(Shader.Find("LovePlus/Character Unlit Cutout"));
                    source.SetOverrideTag("LovePlusSourceModel", model);
                    source.SetOverrideTag("LovePlusSourceMaterial", draw.SourceMaterialSlot.ToString());
                    source.SetColor("_Color", Color.magenta);
                    renderer.sharedMaterial = source;
                    renderers.Add((model, draw.Mesh), renderer);
                    originals.Add(renderer, source);
                }
                var checks = 0;
                foreach (var row in fixture["cases"])
                {
                    var owners = row["owners"].Select(owner => owner.ToObject<string[]>()).ToArray();
                    var requests = owners.Select(models => new LovePlusNativeCompositeMaterialBindings.Composite(models,
                        renderers.Where(pair => models.Contains(pair.Key.model)).Select(pair => pair.Value))).ToArray();
                    bindings.Apply(requests);
                    var expectedDefaults = new HashSet<Renderer>();
                    foreach (var draw in row["expected"].SelectMany(owner => owner))
                    {
                        var renderer = renderers[((string)draw["model"], (int)draw["mesh"])];
                        var isDefault = (int)draw["material"] < 0;
                        Require(bindings.SourceMaterial(renderer) == originals[renderer], "Lost imported material ownership");
                        Require((renderer.sharedMaterial != originals[renderer]) == isDefault, "Association differs from original ARM API");
                        if (isDefault)
                        {
                            expectedDefaults.Add(renderer);
                            Require(renderer.sharedMaterial.GetTag("LovePlusDefaultMaterial", false) == "1" &&
                                renderer.sharedMaterial.GetTag("LovePlusComplexModel", false) == "" &&
                                renderer.sharedMaterial.GetInt("_NativeSamplerCount") == 0,
                                "Default association retained discarded source texture/MANM identity");
                        }
                        checks++;
                    }
                    Require(bindings.Count == expectedDefaults.Count, "Stale default replacement retained");
                    var retained = renderers.Values.ToDictionary(renderer => renderer, renderer => renderer.sharedMaterial);
                    bindings.Apply(requests);
                    Require(retained.All(pair => pair.Key.sharedMaterial == pair.Value), "Identical publication recreated default materials");
                    foreach (var renderer in renderers.Values.Except(expectedDefaults))
                        Require(renderer.sharedMaterial == originals[renderer], "Removed default did not restore original material");
                }
                // Invalid next publication must leave the previous one intact.
                var first = fixture["cases"][0]["owners"][0].ToObject<string[]>();
                bindings.Apply(new[] { new LovePlusNativeCompositeMaterialBindings.Composite(first, renderers.Values) });
                var before = renderers.Values.ToDictionary(renderer => renderer, renderer => renderer.sharedMaterial);
                var rejected = false;
                try { bindings.Apply(new[] { new LovePlusNativeCompositeMaterialBindings.Composite(Array.Empty<string>(), renderers.Values) }); }
                catch (InvalidDataException) { rejected = true; }
                Require(rejected && before.All(pair => pair.Key.sharedMaterial == pair.Value), "Invalid publication mutated current associations");
                var replacements = before.Where(pair => pair.Value != originals[pair.Key]).Select(pair => pair.Value).ToArray();
                bindings.Clear();
                Require(bindings.Count == 0 && originals.All(pair => pair.Key.sharedMaterial == pair.Value && pair.Value != null),
                    "Clear did not restore imported materials");
                Require(replacements.All(material => material == null), "Clear leaked owned default materials");
                Debug.Log("LOVEPLUS_NATIVE_MATERIAL_BINDING_OK: draws=" + checks + "; reuse/owner-isolation/restore/atomic-rejection/clear=true");
            }
            finally
            {
                bindings.Clear();
                foreach (var pair in originals)
                {
                    UnityEngine.Object.DestroyImmediate(pair.Key.gameObject);
                    UnityEngine.Object.DestroyImmediate(pair.Value);
                }
            }
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
