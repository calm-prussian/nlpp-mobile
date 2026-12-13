using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo
{
    public static class LovePlusCapturedInterpolationValidation
    {
        // Explicit probe only: normal character rendering never calls this.
        public static JObject RunFiles(string[] paths, string fractionBits, bool rejectAffine = false)
        {
            if (paths == null || paths.Length == 0) throw new InvalidOperationException("Provide interpolation fixtures.");
            if (!string.IsNullOrEmpty(fractionBits) && fractionBits != "4" && fractionBits != "8")
                throw new InvalidDataException("Choose an explicit 4/8-bit comparison, or continuous coordinates.");
            var material = new Material(Shader.Find("Hidden/LovePlus Captured Interpolation Probe"));
            var previous = RenderTexture.active;
            var count = 0;
            var maximum = 0f;
            var maximumByOutput = new float[5];
            try
            {
                foreach (var path in paths)
                {
                    var report = JObject.Parse(File.ReadAllText(path));
                    if ((bool?)report["captured_triangle_inputs"] != true ||
                        (bool?)report["pixel_comparison_verified"] != false ||
                        (bool?)report["hardware_subpixel_verified"] != false)
                        throw new InvalidDataException("Expected captured triangle input report with explicit scope.");
                    foreach (var row in report["samples"])
                    {
                        var reference = string.IsNullOrEmpty(fractionBits) ? row : row["subpixel_comparison_models"][fractionBits];
                        var width = (int)row["extent"][0];
                        var height = (int)row["extent"][1];
                        var mesh = new Mesh();
                        var target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                        var pixel = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
                        var command = new CommandBuffer();
                        try
                        {
                            Vector4 Vector(JToken token) => new Vector4((float)token[0], (float)token[1],
                                token.Count() > 2 ? (float)token[2] : 0, token.Count() > 3 ? (float)token[3] : 0);
                            var vertices = row["vertices"].ToArray();
                            if (vertices.Length != 3) throw new InvalidDataException("Expected an original triangle.");
                            mesh.vertices = new Vector3[3];
                            mesh.SetUVs(0, vertices.Select(v => Vector(v["clip"])).ToList());
                            mesh.SetUVs(1, vertices.Select(v => new Vector4((float)v["uv"][0][0], (float)v["uv"][0][1],
                                (float)v["uv"][1][0], (float)v["uv"][1][1])).ToList());
                            mesh.SetUVs(2, vertices.Select(v => Vector(v["uv"][2])).ToList());
                            mesh.SetUVs(3, vertices.Select(v => Vector(v["quaternion"])).ToList());
                            mesh.SetUVs(4, vertices.Select(v => Vector(v["view"])).ToList());
                            mesh.triangles = new[] { 0, 1, 2 };
                            target.Create();
                            for (var mode = 0; mode < 5; mode++)
                            {
                                material.SetFloat("_Output", mode);
                                command.Clear();
                                command.SetRenderTarget(target);
                                command.SetViewport(new Rect(0, 0, width, height));
                                command.ClearRenderTarget(false, true, new Color(0, 0, 0, 0));
                                command.DrawMesh(mesh, Matrix4x4.identity, material);
                                Graphics.ExecuteCommandBuffer(command);
                                RenderTexture.active = target;
                                pixel.ReadPixels(new Rect((int)row["pixel"][0], (int)row["pixel"][1], 1, 1), 0, 0);
                                pixel.Apply();
                                var actual = pixel.GetPixel(0, 0);
                                if (actual.a != 1) throw new InvalidOperationException($"Captured interior pixel not covered: {path}, {row["trigger_index"]}");
                                for (var channel = 0; channel < (mode < 3 ? 2 : 3); channel++)
                                {
                                    var expected = (float)reference["expected"][mode][channel];
                                    if (rejectAffine && mode < 3)
                                        expected = Enumerable.Range(0, 3).Sum(i =>
                                            (float)reference["weights"][i] * (float)vertices[i]["uv"][mode][channel]);
                                    var error = Mathf.Abs(actual[channel] - expected);
                                    maximum = Mathf.Max(maximum, error);
                                    maximumByOutput[mode] = Mathf.Max(maximumByOutput[mode], error);
                                    // Continuous reference versus hardware subpixel rasterizer;
                                    // this is not a promise of PICA fixed-point bit equality.
                                    if (!float.IsFinite(actual[channel]) || error > .00002f * Mathf.Max(1, Mathf.Abs(expected)))
                                        throw new InvalidOperationException($"Captured interpolation differs: {path}, draw={row["trigger_index"]}, output={mode}, channel={channel}: {actual[channel]} != {expected}; error={error}");
                                }
                                count++;
                            }
                        }
                        finally
                        {
                            RenderTexture.active = previous;
                            command.Release();
                            target.Release();
                            foreach (var value in new UnityEngine.Object[] { mesh, target, pixel }) UnityEngine.Object.DestroyImmediate(value);
                        }
                    }
                }
                if (count == 0) throw new InvalidDataException("No interpolation sample was checked.");
                if (rejectAffine) throw new InvalidOperationException("Affine negative control was not distinguished by this fixture set.");
                Debug.Log($"LOVEPLUS_CAPTURED_INTERPOLATION_GPU_OK: samples={count}, maximumAbsoluteError={maximum}, byOutput={string.Join(",", maximumByOutput)}, fractionBits={fractionBits ?? "continuous"}, gpu={SystemInfo.graphicsDeviceType}; isolated triangles, not LCD pixels");
                return new JObject
                {
                    ["samples"] = count, ["maximum_absolute_error"] = maximum,
                    ["maximum_by_output"] = new JArray(maximumByOutput),
                    ["comparison_fraction_bits"] = fractionBits ?? "continuous",
                    ["gpu"] = SystemInfo.graphicsDeviceType.ToString(),
                    ["full_frame_verified"] = false, ["pixel_comparison_verified"] = false,
                    ["pica_hardware_precision_verified"] = false
                };
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(material);
            }
        }
    }
}
