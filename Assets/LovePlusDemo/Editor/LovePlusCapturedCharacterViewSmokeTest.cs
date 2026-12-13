using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo.Editor
{
    // Whole matched character draws, not a replacement scene renderer.
    public static class LovePlusCapturedCharacterViewSmokeTest
    {
        public static async void RunFromCommandLine()
        {
            try
            {
                var path = Environment.GetEnvironmentVariable("LOVEPLUS_CHARACTER_VIEW_FIXTURE");
                var output = Environment.GetEnvironmentVariable("LOVEPLUS_CHARACTER_VIEW_OUTPUT");
                if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(output) || Directory.Exists(output))
                    throw new InvalidOperationException("Supply captured views and a new diagnostic output directory.");
                var report = JObject.Parse(File.ReadAllText(path));
                if ((string)report["schema"] != "loveplus-captured-character-views-v1" ||
                    (bool?)report["full_frame_verified"] != false || (bool?)report["pixel_comparison_verified"] != false)
                    throw new InvalidDataException("Expected explicitly scoped character views.");
                Directory.CreateDirectory(output);
                var results = new JArray();
                var shader = Environment.GetEnvironmentVariable("LOVEPLUS_CHARACTER_VIEW_SHADER") ?? LovePlusNativeFragmentValidation.ProductionShaders[0];
                if (!LovePlusNativeFragmentValidation.ProductionShaders.Contains(shader))
                    throw new InvalidDataException("Choose a production character shader.");
                var index = 0;
                foreach (var group in report["groups"])
                    results.Add(await Render(group, shader, Path.Combine(output, "view-" + index++)));
                File.WriteAllText(Path.Combine(output, "comparison.json"), new JObject
                {
                    ["shader"] = shader, ["groups"] = results, ["full_frame_verified"] = false,
                    ["lcd_pixels_compared"] = false, ["scope"] = "Matched character-only view, captured SHBIN versus production; shared fragment code, controlled clear"
                }.ToString());
                Debug.Log("LOVEPLUS_CHARACTER_VIEWS_RENDERED: " + results.ToString(Newtonsoft.Json.Formatting.None));
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static async Task<JObject> Render(JToken group, string shader, string prefix)
        {
            var resources = new List<UnityEngine.Object>();
            var textures = new List<Texture2D>();
            var library = new LovePlusFashionTextureLibrary(LovePlusExternalContentRoot.DefaultPath);
            var previous = RenderTexture.active;
            var previousView = Camera.main != null ? Camera.main.worldToCameraMatrix : Matrix4x4.identity;
            var previousFog = RenderSettings.fog;
            var command = new CommandBuffer();
            var width = (int)group["extent"][0];
            var height = (int)group["extent"][1];
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(width, height, TextureFormat.RGBAFloat, false, true);
            var cameraObject = new GameObject("Captured character composition camera");
            resources.AddRange(new UnityEngine.Object[] { cameraObject, target, pixels });
            try
            {
                var view = Matrix4x4.identity;
                for (var r = 0; r < 3; r++) for (var c = 0; c < 4; c++) view[r, c] = (float)group["camera"][r * 4 + c];
                var inverse = view.inverse;
                var projection = new Matrix4x4();
                for (var r = 0; r < 4; r++) for (var c = 0; c < 4; c++) projection[r, c] = (float)group["projection"][r][c];
                projection.SetRow(2, -2 * projection.GetRow(2) - projection.GetRow(3));
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.targetTexture = target;
                camera.worldToCameraMatrix = view;
                camera.projectionMatrix = projection;
                LovePlusNativeLighting.SetCameraView(view);
                RenderSettings.fog = false;
                var reference = new List<(Mesh mesh, Material material)>();
                var ordinal = 0;
                var triangles = 0;
                foreach (var row in group["draws"])
                {
                    var vertices = row["vertices"];
                    var indices = row["indices"].Select(v => (int)v).ToArray();
                    var expanded = indices.Select(i => vertices[i]).ToArray();
                    triangles += indices.Length / 3;
                    var first = Enumerable.Range(0, indices.Length).Select(i => expanded[i / 3 * 3]).ToArray();
                    var winding = Enumerable.Range(0, indices.Length / 3).SelectMany(i => new[] { i * 3, i * 3 + 2, i * 3 + 1 }).ToArray();
                    var productionMesh = new Mesh { indexFormat = IndexFormat.UInt32 };
                    var probeMesh = new Mesh { indexFormat = IndexFormat.UInt32 };
                    resources.AddRange(new UnityEngine.Object[] { productionMesh, probeMesh });
                    productionMesh.vertices = expanded.Select(v => inverse.MultiplyPoint3x4(-(Vector3)Vector(v["view"]))).ToArray();
                    productionMesh.normals = expanded.Select(v => (Vector3)Vector(v["view_normal"])).ToArray();
                    productionMesh.colors = expanded.Select(v => (Color)Vector(v["color"])).ToArray();
                    productionMesh.uv = expanded.Select(v => new Vector2((float)v["uv"][0][0], 1 - (float)v["uv"][0][1])).ToArray();
                    productionMesh.SetUVs(1, expanded.Select(v => (Vector3)Vector(v["view_normal"])).ToList());
                    productionMesh.SetUVs(2, Enumerable.Repeat(Vector4.zero, indices.Length).ToList());
                    productionMesh.SetUVs(3, Enumerable.Repeat(new Vector4(1, 0, 0, 0), indices.Length).ToList());
                    productionMesh.SetUVs(4, first.Select(v => (Vector3)Vector(v["view_normal"])).ToList());
                    productionMesh.SetUVs(5, Enumerable.Repeat(Vector4.zero, indices.Length).ToList());
                    productionMesh.SetUVs(6, Enumerable.Repeat(new Vector4(1, 0, 0, 0), indices.Length).ToList());
                    productionMesh.triangles = winding;
                    productionMesh.RecalculateBounds();
                    probeMesh.vertices = new Vector3[indices.Length];
                    probeMesh.SetUVs(0, expanded.Select(v => Vector(v["clip"])).ToList());
                    probeMesh.SetUVs(1, expanded.Select(v => new Vector4((float)v["uv"][0][0], 1 - (float)v["uv"][0][1],
                        (float)v["uv"][1][0], 1 - (float)v["uv"][1][1])).ToList());
                    probeMesh.SetUVs(2, expanded.Select(v => new Vector2((float)v["uv"][2][0], 1 - (float)v["uv"][2][1])).ToList());
                    probeMesh.SetUVs(3, expanded.Select((v, i) => Vector4.Dot(Vector(v["quaternion"]), Vector(first[i]["quaternion"])) < 0
                        ? -Vector(v["quaternion"]) : Vector(v["quaternion"])).ToList());
                    probeMesh.SetUVs(4, expanded.Select(v => Vector(v["view"])).ToList());
                    probeMesh.SetUVs(5, expanded.Select(v => Vector(v["color"])).ToList());
                    probeMesh.triangles = winding;
                    var production = await Material(row, shader, resources, textures, library);
                    var probe = await Material(row, "Hidden/LovePlus/ComposedDrawProbe", resources, textures, library);
                    var palette = new Vector4[192];
                    for (var r = 0; r < 3; r++) palette[r] = inverse.GetRow(r);
                    production.SetVectorArray("_NativeVertexBoneRows", palette);
                    production.SetFloat("_NativeVertexPath", 1);
                    production.renderQueue = (int)RenderQueue.Transparent;
                    var meshObject = new GameObject("Captured draw " + row["trigger_index"]);
                    resources.Add(meshObject);
                    meshObject.layer = 31;
                    meshObject.AddComponent<MeshFilter>().sharedMesh = productionMesh;
                    var renderer = meshObject.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = production;
                    renderer.sortingOrder = ++ordinal;
                    probe.SetFloat("_Output", 3);
                    probe.SetFloat("_UseCapturedDepth", 1);
                    probe.SetVector("_CapturedDepthMap", Vector(row["depth_map"]));
                    probe.EnableKeyword("LOVEPLUS_CAPTURED_DEPTH");
                    var coordinates = Vector4.zero;
                    foreach (var unit in row["texture_units"]) coordinates[(int)unit["unit"]] = (int)unit["coordinate_index"];
                    probe.SetVector("_CoordinateIndices", coordinates);
                    reference.Add((probeMesh, probe));
                }
                target.Create();
                camera.Render();
                Color[] Read()
                {
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                    return pixels.GetPixels();
                }
                var actual = Read();
                Save(prefix + "-production.png", actual, width, height);
                command.SetRenderTarget(target);
                command.SetViewport(new Rect(0, 0, width, height));
                // Unity's clear API takes logical depth and performs its own
                // reversed-Z conversion (unlike explicit SV_Depth output).
                command.ClearRenderTarget(true, true, Color.clear, 1);
                foreach (var draw in reference) command.DrawMesh(draw.mesh, Matrix4x4.identity, draw.material);
                Graphics.ExecuteCommandBuffer(command);
                var expected = Read();
                Save(prefix + "-shbin-reference.png", expected, width, height);
                var mismatches = 0;
                var coverage = 0;
                var nonempty = 0;
                var maxError = 0f;
                var difference = new Color[actual.Length];
                for (var i = 0; i < actual.Length; i++)
                {
                    if (actual[i] != Color.clear || expected[i] != Color.clear) nonempty++;
                    if ((actual[i].a == 0) != (expected[i].a == 0)) coverage++;
                    var error = Enumerable.Range(0, 4).Max(c => Mathf.Abs(actual[i][c] - expected[i][c]));
                    if (!float.IsFinite(error)) throw new InvalidOperationException("Non-finite composed character output");
                    if (error > .0005f) mismatches++;
                    maxError = Mathf.Max(error, maxError);
                    difference[i] = new Color(Mathf.Abs(actual[i].r - expected[i].r), Mathf.Abs(actual[i].g - expected[i].g),
                        Mathf.Abs(actual[i].b - expected[i].b), 1);
                }
                Save(prefix + "-difference.png", difference, width, height);
                command.Clear();
                command.SetRenderTarget(target);
                command.SetViewport(new Rect(0, 0, width, height));
                command.ClearRenderTarget(true, true, Color.clear, 1);
                foreach (var draw in reference.AsEnumerable().Reverse()) command.DrawMesh(draw.mesh, Matrix4x4.identity, draw.material);
                Graphics.ExecuteCommandBuffer(command);
                var reversed = Read();
                var orderSensitivePixels = Enumerable.Range(0, expected.Length).Count(i =>
                    !LovePlusNativeFragmentValidation.WithinTolerance(reversed[i], expected[i], .0005f));
                // Strict depth can make these captured draws order-independent;
                // do not falsely require an order error from non-overlapping depths.
                command.Clear();
                command.SetRenderTarget(target);
                command.SetViewport(new Rect(0, 0, width, height));
                command.ClearRenderTarget(true, true, Color.clear, 1);
                foreach (var draw in reference)
                {
                    draw.material.SetFloat("_NativeZTest", (int)CompareFunction.Always);
                    command.DrawMesh(draw.mesh, Matrix4x4.identity, draw.material);
                }
                Graphics.ExecuteCommandBuffer(command);
                var noDepth = Read();
                var depthSensitivePixels = Enumerable.Range(0, expected.Length).Count(i =>
                    !LovePlusNativeFragmentValidation.WithinTolerance(noDepth[i], expected[i], .0005f));
                if (nonempty > 0 && depthSensitivePixels == 0)
                    throw new InvalidOperationException("Visible fixture failed to detect deliberately disabled character depth testing");
                return new JObject { ["draws"] = ordinal, ["triangles"] = triangles, ["nonzero_rgba_pixels"] = nonempty,
                    ["different_pixels"] = mismatches, ["alpha_presence_difference"] = coverage, ["maximum_error"] = maxError,
                    ["reversed_order_different_pixels"] = orderSensitivePixels,
                    ["disabled_depth_different_pixels"] = depthSensitivePixels };
            }
            finally
            {
                command.Release();
                target.Release();
                RenderTexture.active = previous;
                RenderSettings.fog = previousFog;
                LovePlusNativeLighting.SetCameraView(previousView);
                foreach (var resource in resources.AsEnumerable().Reverse()) UnityEngine.Object.DestroyImmediate(resource);
                foreach (var texture in textures) UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static async Task<Material> Material(JToken row, string shader, List<UnityEngine.Object> resources,
            List<Texture2D> textures, LovePlusFashionTextureLibrary library)
        {
            var material = new Material(Shader.Find(shader));
            resources.Add(material);
            var root = new GameObject("Captured texture load scope");
            try
            {
                root.AddComponent<MeshRenderer>().sharedMaterial = material;
                LovePlusNativeMaterialState.ConfigureComplexProgram(material, (string)row["model"], (int)row["slot"]);
                await LovePlusNativeMaterialState.LoadComplexTexturesAsync(root, textures, CancellationToken.None, library);
                foreach (var unit in row["texture_units"])
                {
                    var index = (int)unit["unit"];
                    var property = "_NativeTex" + index;
                    if ((string)unit["source"] != (string)unit["resolved_source"])
                    {
                        var source = Path.ChangeExtension((string)unit["resolved_source"], ".png");
                        var levels = new List<string> { source };
                        for (var mip = 1; mip <= (int)unit["max_lod"]; mip++)
                            levels.Add(Path.ChangeExtension(source, $".mip{(int)unit["width"] >> mip}X{(int)unit["height"] >> mip}.png"));
                        var bytes = levels.Select(p => library.Read(new LovePlus.Scenario.LovePlusFashionTextureOverrideData { path = p })).ToArray();
                        var bindings = new List<(Material, string, Texture)> { (material, property, material.GetTexture(property)) };
                        if (index == 0) bindings.Add((material, "_MainTex", material.mainTexture));
                        LovePlusOriginalTexture.Replace(bindings, Path.GetFileNameWithoutExtension(source), bytes, textures);
                    }
                    var texture = (Texture2D)material.GetTexture(property);
                    var state = row["sampler_states"][index];
                    if (texture.width != (int)unit["width"] || texture.height != (int)unit["height"] || texture.mipmapCount != (int)unit["max_lod"] + 1 ||
                        material.GetVector("_NativeSampler" + index) != new Vector4((float)state["min_filter"], (float)state["mag_filter"], (float)state["min_lod"], (float)state["max_lod"]))
                        throw new InvalidOperationException("Captured view texture binding differs");
                }
                var f = row["fragment"];
                LovePlusNativeLighting.ConfigureProgram(material, (int)f["program"], (int)f["preset_candidates"][0]);
                material.SetVectorArray("_NativeTevConstants", f["constants"].Select(Vector).ToArray());
                material.SetVector("_NativeConstant0", Vector(f["constants"][0]));
                if (material.HasProperty("_HairColor")) material.SetVector("_HairColor", Vector(f["constants"][1]));
                if (material.HasProperty("_FaceConstant0")) material.SetVector("_FaceConstant0", Vector(f["constants"][0]));
                if (material.HasProperty("_FaceConstant1")) material.SetVector("_FaceConstant1", Vector(f["constants"][1]));
                LovePlusNativeMaterialState.ApplyRenderRegisters(material, row["registers"].ToObject<Dictionary<int, uint>>());
                return material;
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void Save(string path, Color[] colors, int width, int height)
        {
            // The native final transfer is RGB. Intermediate framebuffer alpha
            // is not a cutout mask: hiding alpha-zero RGB would invent holes.
            // Numeric comparison above still checks all four channels.
            var image = new Texture2D(width, height, TextureFormat.RGB24, false, true);
            try { image.SetPixels(colors); image.Apply(); File.WriteAllBytes(path, image.EncodeToPNG()); }
            finally { UnityEngine.Object.DestroyImmediate(image); }
        }

        private static Vector4 Vector(JToken v) => new Vector4((float)v[0], (float)v[1], v.Count() > 2 ? (float)v[2] : 0, v.Count() > 3 ? (float)v[3] : 0);
    }
}
