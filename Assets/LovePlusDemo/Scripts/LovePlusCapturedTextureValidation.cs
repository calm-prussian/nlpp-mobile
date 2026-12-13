using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo
{
    // Explicit diagnostic only; never called by ordinary character rendering.
    public static class LovePlusCapturedTextureValidation
    {
        public static async Task<JObject> RunFiles(string[] paths, bool interpolated, string derivativeModel = "fine", string productionShader = null)
        {
            if (paths == null || paths.Length == 0) throw new InvalidDataException("No captured texture fixtures.");
            if (derivativeModel != "fine" && derivativeModel != "coarse")
                throw new InvalidDataException("Choose one explicit derivative comparison for the complete run.");
            var library = new LovePlusFashionTextureLibrary(LovePlusExternalContentRoot.DefaultPath);
            var count = 0;
            var composedCount = 0;
            var outputMergerCount = 0;
            var statMatrixCount = 0;
            var depthCount = 0;
            var observations = new JArray();
            foreach (var path in paths)
            {
                var report = JObject.Parse(File.ReadAllText(path));
                if (productionShader != null && (!interpolated || (bool?)report["captured_depth_inputs"] != true ||
                    (bool?)report["composed_fragment_inputs"] != true || !LovePlusNativeFragmentValidation.ProductionShaders.Contains(productionShader)))
                    throw new InvalidDataException("Production triangles require captured projection, normals, textures and fragment inputs.");
                if ((bool?)report["texture_inputs_captured"] != true ||
                    (bool?)report["pixel_comparison_verified"] != false ||
                    (interpolated ? (bool?)report["captured_triangle_inputs"] != true ||
                        (int?)report["comparison_fraction_bits"] != 8 || (bool?)report["hardware_subpixel_verified"] != false :
                        (bool?)report["uv_inputs_captured"] != false))
                    throw new InvalidDataException("Expected explicitly scoped captured texture fixtures.");
                foreach (var group in report[interpolated ? "samples" : "fixtures"].GroupBy(row =>
                    ((string)row["model"], (int)row["slot"], string.Join(";", row["texture_units"].Select(u => (string)u["resolved_source_sha256"])))))
                {
                    var root = new GameObject("Actual native texture loading fixture");
                    var material = new Material(Shader.Find(productionShader ?? ((bool?)report["composed_fragment_inputs"] == true ?
                        "Hidden/LovePlus/ComposedDrawProbe" : "LovePlus/Character Unlit Cutout")));
                    var owned = new List<Texture2D>();
                    try
                    {
                        root.AddComponent<MeshRenderer>().sharedMaterial = material;
                        LovePlusNativeMaterialState.ConfigureComplexProgram(material, group.Key.Item1, group.Key.Item2);
                        await LovePlusNativeMaterialState.LoadComplexTexturesAsync(root, owned, CancellationToken.None, library);
                        var first = group.First();
                        foreach (var unit in first["texture_units"])
                        {
                            var index = (int)unit["unit"];
                            var property = "_NativeTex" + index;
                            if ((string)unit["source"] != (string)unit["resolved_source"])
                            {
                                var source = Path.ChangeExtension((string)unit["resolved_source"], ".png");
                                var levels = new List<string> { source };
                                for (var mip = 1; mip <= (int)unit["max_lod"]; mip++)
                                    levels.Add(Path.ChangeExtension(source, $".mip{(int)unit["width"] >> mip}X{(int)unit["height"] >> mip}.png"));
                                var bytes = levels.Select(value => library.Read(new LovePlus.Scenario.LovePlusFashionTextureOverrideData { path = value })).ToArray();
                                var bindings = new List<(Material, string, Texture)> { (material, property, material.GetTexture(property)) };
                                if (index == 0) bindings.Add((material, "_MainTex", material.mainTexture));
                                LovePlusOriginalTexture.Replace(bindings, Path.GetFileNameWithoutExtension(source), bytes, owned);
                            }
                            var texture = (Texture2D)material.GetTexture(property);
                            var expected = first["sampler_states"][index];
                            var state = new Vector4((float)expected["min_filter"], (float)expected["mag_filter"],
                                (float)expected["min_lod"], (float)expected["max_lod"]);
                            if (material.GetVector("_NativeSampler" + index) != state ||
                                material.GetFloat("_NativeSamplerBias" + index) != (float)expected["lod_bias"] ||
                                texture.width != (int)unit["width"] || texture.height != (int)unit["height"] ||
                                texture.mipmapCount != (int)unit["max_lod"] + 1)
                                throw new InvalidOperationException("Production texture binding differs from captured ARM state: " + group.Key);
                            foreach (var row in group)
                            {
                                var binding = row["texture_units"][index];
                                if (!JToken.DeepEquals(row["sampler_states"][index], expected) ||
                                    (int)binding["width"] != texture.width || (int)binding["height"] != texture.height ||
                                    (int)binding["max_lod"] + 1 != texture.mipmapCount ||
                                    (string)binding["resolved_source"] != (string)unit["resolved_source"])
                                    throw new InvalidDataException("Captured binding changed inside a texture fixture group.");
                                if (interpolated)
                                    VerifyInterpolatedSample(texture, state, (float)expected["lod_bias"], row, index, derivativeModel, observations);
                                else
                                {
                                    var lod = Mathf.Log((float)row["uv_step"] * Mathf.Max(texture.width, texture.height), 2);
                                    VerifyCapturedSample(texture, state, (float)expected["lod_bias"], row, index, lod);
                                }
                                count++;
                            }
                        }
                        if ((bool?)report["composed_fragment_inputs"] == true)
                        {
                            if (!interpolated || (bool?)report["alpha_depth_blend_verified"] != false)
                                throw new InvalidDataException("Expected pre-depth composed fragment scope.");
                            foreach (var row in group)
                            {
                                if ((bool?)report["controlled_output_merger_inputs"] == true && row["output_merger"] == null)
                                    throw new InvalidDataException("Controlled output report has a missing draw fixture.");
                                if ((bool?)report["captured_depth_inputs"] == true && row["captured_depth"] == null)
                                    throw new InvalidDataException("Captured depth report has a missing draw fixture.");
                                if (productionShader != null)
                                    composedCount += LovePlusProductionTriangleValidation.Run(material, row, derivativeModel);
                                else
                                {
                                    composedCount += LovePlusComposedDrawValidation.Run(material, row, derivativeModel, out var outputs, out var depthOutputs);
                                    outputMergerCount += outputs;
                                    depthCount += depthOutputs;
                                }
                            }
                        }
                    }
                    finally
                    {
                        foreach (var texture in owned) UnityEngine.Object.DestroyImmediate(texture);
                        UnityEngine.Object.DestroyImmediate(material);
                        UnityEngine.Object.DestroyImmediate(root);
                    }
                }
                if (productionShader == null && report["controlled_stat_cases"] != null)
                    statMatrixCount += LovePlusCapturedOutputMergerValidation.RunStateMatrix(report["controlled_stat_cases"], derivativeModel);
            }
            Debug.Log($"LOVEPLUS_CAPTURED_TEXTURE_SAMPLING_OK: {count}; gpu={SystemInfo.graphicsDeviceType}; colorSpace={QualitySettings.activeColorSpace}; actual textures, interpolated={interpolated}, derivatives={derivativeModel}, not LCD pixels");
            if (count == 0) throw new InvalidDataException("No captured texture sample was checked.");
            if (composedCount != 0) Debug.Log($"LOVEPLUS_COMPOSED_DRAW_GPU_OK: {composedCount}; shader={productionShader ?? "probe"}; gpu={SystemInfo.graphicsDeviceType}; before alpha/depth/blend, not LCD pixels");
            if (outputMergerCount != 0) Debug.Log($"LOVEPLUS_CONTROLLED_OUTPUT_GPU_OK: {outputMergerCount}; gpu={SystemInfo.graphicsDeviceType}; actual COMB/STAT, captured or controlled depth, controlled destination, not scene visibility");
            if (depthCount != 0) Debug.Log($"LOVEPLUS_CAPTURED_DEPTH_GPU_OK: {depthCount}; gpu={SystemInfo.graphicsDeviceType}; actual W/Z mapping and culling, not camera-owner or scene replay");
            if (statMatrixCount != 0) Debug.Log($"LOVEPLUS_CONTROLLED_STAT_MATRIX_OK: {statMatrixCount}; gpu={SystemInfo.graphicsDeviceType}; original STAT, controlled colors/depth, not captured scene fragments");
            return new JObject
            {
                ["samples"] = count, ["interpolated"] = interpolated,
                ["composed_outputs"] = composedCount,
                ["production_shader"] = productionShader,
                ["controlled_output_merger_checks"] = outputMergerCount,
                ["controlled_stat_matrix_checks"] = statMatrixCount,
                ["captured_depth_and_cull_checks"] = depthCount,
                ["derivative_comparison_model"] = derivativeModel, ["observations"] = observations,
                ["gpu"] = SystemInfo.graphicsDeviceType.ToString(),
                ["color_space"] = QualitySettings.activeColorSpace.ToString(),
                ["full_frame_verified"] = false, ["pixel_comparison_verified"] = false,
                ["pica_hardware_precision_verified"] = false
            };
        }

        private static void VerifyInterpolatedSample(Texture2D texture, Vector4 state, float bias, JToken row, int unit,
            string derivativeModel, JArray observations)
        {
            var material = new Material(Shader.Find("Hidden/LovePlus/InterpolatedTextureProbe"));
            var width = (int)row["extent"][0];
            var height = (int)row["extent"][1];
            var target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixel = new Texture2D(2, 2, TextureFormat.RGBAFloat, false, true);
            var mesh = new Mesh();
            var command = new CommandBuffer();
            var previous = RenderTexture.active;
            try
            {
                var vertices = row["vertices"].ToArray();
                mesh.vertices = new Vector3[3];
                mesh.SetUVs(0, vertices.Select(v => new Vector4((float)v["clip"][0], (float)v["clip"][1],
                    (float)v["clip"][2], (float)v["clip"][3])).ToList());
                var coordinate = (int)row["texture_units"][unit]["coordinate_index"];
                mesh.SetUVs(1, vertices.Select(v => new Vector2((float)v["uv"][coordinate][0], 1 - (float)v["uv"][coordinate][1])).ToList());
                mesh.triangles = new[] { 0, 1, 2 };
                material.SetTexture("_MainTex", texture);
                material.SetVector("_Size", new Vector4(texture.width, texture.height, 0, 0));
                material.SetVector("_State", state);
                material.SetFloat("_Bias", bias);
                target.Create();
                // Check UV/quad LOD separately before texture color. A wrong
                // derivative must not be hidden by a flat region of the texture.
                for (var mode = 0; mode < 2; mode++)
                {
                    material.SetFloat("_Output", mode);
                    command.Clear();
                    command.SetRenderTarget(target);
                    command.SetViewport(new Rect(0, 0, width, height));
                    command.ClearRenderTarget(false, true, new Color(-10, -10, -10, -10));
                    command.DrawMesh(mesh, Matrix4x4.identity, material);
                    Graphics.ExecuteCommandBuffer(command);
                    RenderTexture.active = target;
                    var x = (int)row["pixel"][0];
                    var y = (int)row["pixel"][1];
                    pixel.ReadPixels(new Rect(x / 2 * 2, y / 2 * 2, 2, 2), 0, 0);
                    pixel.Apply();
                    var reference = row["texture_samples"][unit];
                    var model = reference["derivative_models"][derivativeModel];
                    var expected = mode == 0 ? new Vector4((float)reference["uv"][0], (float)reference["uv"][1], (float)model["lod"], 1) :
                        new Vector4((float)model["expected"][0], (float)model["expected"][1], (float)model["expected"][2], (float)model["expected"][3]);
                    var actual = pixel.GetPixel(x % 2, y % 2);
                    var quad = new JArray();
                    if (mode == 0)
                    {
                        for (var lane = 0; lane < 4; lane++)
                        {
                            var value = pixel.GetPixel(lane % 2, lane / 2);
                            quad.Add(new JArray(value.r, value.g, value.b, value.a));
                            for (var channel = 0; channel < 2; channel++)
                                if (!float.IsFinite(value[channel]) || Mathf.Abs(value[channel] - (float)reference["quad_uv"][lane][channel]) > .00002f)
                                    throw new InvalidOperationException("Captured derivative helper UV differs: " + quad);
                        }
                        observations.Add(new JObject { ["model"] = (string)row["model"], ["draw"] = (int)row["trigger_index"],
                            ["unit"] = unit, ["quad_uv_lod"] = quad, ["reference_models"] = reference["derivative_models"].DeepClone() });
                    }
                    // UV strict tolerance from the standalone interpolation test;
                    // derivative subtraction amplifies float32 interpolation error.
                    var tolerance = mode == 0 ? new Vector4(.00002f, .00002f, .001f, 0) : Vector4.one * .0005f;
                    for (var channel = 0; channel < 4; channel++)
                        if (!float.IsFinite(actual[channel]) || Mathf.Abs(actual[channel] - expected[channel]) > tolerance[channel])
                            throw new InvalidOperationException($"Interpolated texture differs: draw={row["trigger_index"]}, {row["model"]}/{row["slot"]}, unit={unit}, mode={mode}, channel={channel}, derivatives={derivativeModel}: {actual.ToString("F7")} != {expected.ToString("F7")}; quad={quad.ToString(Newtonsoft.Json.Formatting.None)}");
                }
            }
            finally
            {
                RenderTexture.active = previous;
                command.Release();
                target.Release();
                foreach (var value in new UnityEngine.Object[] { material, target, pixel, mesh }) UnityEngine.Object.DestroyImmediate(value);
            }
        }

        private static void VerifyCapturedSample(Texture2D texture, Vector4 state, float bias, JToken row, int unit, float lod)
        {
            var material = new Material(Shader.Find("Hidden/LovePlus/NativeSamplerProbe"));
            var target = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            try
            {
                material.SetVector("_Size", new Vector4(texture.width, texture.height, 0, 0));
                material.SetVector("_State", state);
                material.SetVector("_Probe", new Vector4((float)row["uv"][0], (float)row["uv"][1], lod, bias));
                Graphics.Blit(texture, target, material);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 4, 4), 0, 0); pixels.Apply();
                var expected = row["tex" + unit];
                var color = new Vector4((float)expected[0], (float)expected[1], (float)expected[2], (float)expected[3]);
                if (!LovePlusNativeFragmentValidation.WithinTolerance(pixels.GetPixel(2, 2), color, .0005f))
                    throw new InvalidOperationException($"Actual texture sample differs: {row["model"]}/{row["slot"]}, unit={unit}, lod={lod}: {pixels.GetPixel(2, 2).ToString("F7")} != {color.ToString("F7")}");
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                foreach (var value in new UnityEngine.Object[] { material, target, pixels }) UnityEngine.Object.DestroyImmediate(value);
            }
        }

    }
}
