using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFoodMaterialStateSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/food_material_render_state_native.json"));
            var shader = Shader.Find("LovePlus/Character Unlit Cutout");
            if (shader == null) throw new InvalidDataException("Missing native STAT shader.");
            var root = new GameObject("Food STAT contract");
            var renderer = root.AddComponent<MeshRenderer>();
            var count = 0;
            try
            {
                foreach (var row in ((JObject)data["models"]).Properties())
                {
                    var resource = uint.Parse(row.Name, System.Globalization.CultureInfo.InvariantCulture);
                    var slots = (JArray)row.Value["slots"];
                    Require(LovePlusFoodMaterialRenderStates.SlotCount(resource) == slots.Count, "Food slot count differs from original SMAT.");
                    for (var slot = 0; slot < slots.Count; slot++)
                    {
                        var material = new Material(shader) { name = "material_" + slot + "_mat [original unlit]" };
                        try
                        {
                            renderer.sharedMaterials = new[] { material, material }; // Shared source slot is idempotent.
                            LovePlusLoverFoodPresenter.ConfigureMaterialStates(resource, new[] { renderer });
                            var registers = LovePlusFoodMaterialRenderStates.Get(resource, slot);
                            var expected = (JObject)data["states"][(int)slots[slot]]["registers"];
                            Require(expected.Properties().All(p => registers[int.Parse(p.Name)] == (uint)p.Value), "Generated food registers differ from original writer.");
                            var depth = registers[0x107];
                            var nativeCompare = (depth >> 4) & 7;
                            var comparisons = new[] { 1, 8, 3, 6, 2, 4, 5, 7 };
                            Require(material.GetFloat("_NativeZTest") == ((depth & 1) == 0 ? 8 : comparisons[nativeCompare]) &&
                                material.GetFloat("_NativeZWrite") == ((depth & 0x1000) != 0 && (registers[0x115] & 3) != 0 ? 1 : 0),
                                "Food depth test/write was replaced by shader defaults.");
                            Require(material.GetFloat("_NativeAlphaTest") == (registers[0x104] & 1) &&
                                material.GetFloat("_NativeAlphaReference") == ((registers[0x104] >> 8) & 255) &&
                                material.renderQueue == 3000, "Food alpha or existing scene adapter changed.");
                            Require(material.GetInt("_NativeTevCount") > 0 &&
                                Math.Abs(material.GetFloat("_NativeLighting") - 1f) < 1e-6f,
                                "Food native TEV or fragment lighting was not configured.");
                            count++;
                        }
                        finally { renderer.sharedMaterials = Array.Empty<Material>(); UnityEngine.Object.DestroyImmediate(material); }
                    }
                    Reject(() => LovePlusFoodMaterialRenderStates.Get(resource, -1));
                    Reject(() => LovePlusFoodMaterialRenderStates.Get(resource, slots.Count));
                }
                Reject(() => LovePlusFoodMaterialRenderStates.Get(0, 0));
                Require(LovePlusFoodMaterialRenderStates.ModelCount == 645, "Incomplete food material model coverage.");
                Debug.Log("LOVEPLUS_FOOD_MATERIAL_STATE_OK models=645 slots=" + count + " states=" + ((JArray)data["states"]).Count);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            LovePlus.Scenario.Editor.ScheduledFoodSmokeTest.RunFromCommandLine();
        }

        private static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException("Unmapped food STAT did not fail.");
        }

        private static void Require(bool value, string error)
        {
            if (!value) throw new InvalidOperationException(error);
        }
    }
}
