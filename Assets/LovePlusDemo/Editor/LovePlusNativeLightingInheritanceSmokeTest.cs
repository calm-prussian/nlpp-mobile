using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeLightingInheritanceSmokeTest
    {
        public static void RunCapturedSurfaceFromCommandLine()
        {
            var path = Environment.GetEnvironmentVariable("LOVEPLUS_CAPTURED_SURFACE_FIXTURES");
            if (string.IsNullOrEmpty(path))
                path = "build/azahar-native-inspection/signed-surface-inputs-20260912.json";
            var report = JObject.Parse(File.ReadAllText(path));
            Require((bool?)report["pixel_comparison_verified"] == false, "Expected input-only surface fixtures");
            Require(report["draws"] is JArray draws && draws.Count > 0 &&
                report["scene_preset_candidates"] is JArray presets && presets.Count > 0,
                "Captured surface fixtures must contain draws and verified candidate presets");
            var material = new Material(Shader.Find("Hidden/LovePlus Native Lighting Probe"));
            var target = new RenderTexture(2, 2, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(2, 2, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            var count = 0;
            try
            {
                foreach (var row in report["draws"])
                foreach (var preset in report["scene_preset_candidates"])
                {
                    var gpu = row["gpu"];
                    var camera = Matrix4x4.identity;
                    for (var r = 0; r < 3; r++) for (var c = 0; c < 4; c++) camera[r,c] = (float)gpu["camera"][r*4+c];
                    LovePlusNativeLighting.SetCameraView(camera);
                    LovePlusNativeLighting.ConfigureProgram(material, (int)gpu["program"], (int)preset);
                    var n = gpu["normal"].ToObject<float[]>();
                    var v = gpu["view_vector"].ToObject<float[]>();
                    material.SetVector("_ProbeNormal", new Vector4(n[0],n[1],n[2],0));
                    material.SetVector("_ProbeView", new Vector4(v[0],v[1],v[2],0));
                    for (var secondary = 0; secondary < 2; secondary++)
                    {
                        material.SetFloat("_ProbeSecondary", secondary);
                        Graphics.Blit(Texture2D.whiteTexture, target, material);
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0,0,2,2),0,0); pixels.Apply();
                        var actual = pixels.GetPixel(0,0);
                        for (var c = 0; c < 4; c++)
                            Require(Mathf.Abs(actual[c] - (float)gpu["expected"][secondary][c]) < .0002f,
                                $"Captured surface light {row["trigger_index"]}/{preset}/{secondary}/{c}: {actual[c]} != {gpu["expected"][secondary][c]}");
                        count++;
                    }
                }
                Debug.Log("LOVEPLUS_CAPTURED_SURFACE_LIGHT_GPU_OK: " + count +
                    "; source=" + report["source_sha256"] + "; not LCD pixel comparison");
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                foreach (var value in new UnityEngine.Object[] { material, target, pixels }) UnityEngine.Object.DestroyImmediate(value);
                LovePlusNativeLighting.SetCameraView(Matrix4x4.identity);
            }
        }

        public static void RunRegressionFromCommandLine()
        {
            RunSignedLookupFromCommandLine();
            RunFromCommandLine();
            LovePlusNativeLightingSmokeTest.RunFromCommandLine();
            LovePlusNativeSamplerSmokeTest.RunDerivativesFromCommandLine();
            LovePlusNativeSamplerSmokeTest.RunFromCommandLine();
            LovePlusNativeVertexLightingSmokeTest.RunFromCommandLine();
            LovePlusComplexTevSmokeTest.RunFromCommandLine();
        }

        public static void RunSignedLookupFromCommandLine()
        {
            var material = new Material(Shader.Find("Hidden/LovePlus Native Lighting Probe"));
            var lut = new Texture2D(256, 7, TextureFormat.RGBAFloat, false, true)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var target = new RenderTexture(2, 2, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(2, 2, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            try
            {
                var values = new Color[256 * 7];
                for (var index = 0; index < 256; index++) values[3 * 256 + index] = new Color(index / 255f, 0, 0, 0);
                lut.SetPixels(values); lut.Apply(false, false);
                material.SetTexture("_NativeLightingLut", lut);
                material.SetFloat("_ProbeLookup", 1);
                material.SetVector("_ProbeView", new Vector4(0, 0, 1, 0));
                var parameters = new Vector4[7];
                parameters[3] = new Vector4(1, 2, 0, 1);
                material.SetVectorArray("_NativeLightingLutParameters", parameters);
                foreach (var coordinate in new[] { -.001f, -.3f, -.999f, -1f, 0f, .001f, .3f, .999f, 1f })
                {
                    material.SetVector("_ProbeNormal", new Vector4(0, 0, coordinate, 0));
                    Graphics.Blit(Texture2D.whiteTexture, target, material);
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 2, 2), 0, 0); pixels.Apply();
                    // Exact captured Azahar revision, signed LUT address unit.
                    var index = Mathf.Clamp(Mathf.FloorToInt(coordinate * 128), -128, 127);
                    var expected = (index & 255) / 255f;
                    Require(Mathf.Abs(pixels.GetPixel(0, 0).r - expected) < .00001f,
                        $"Signed LUT address {coordinate}: {pixels.GetPixel(0, 0).r} != {expected}");
                }
                Debug.Log("LOVEPLUS_NATIVE_SIGNED_LUT_ADDRESS_OK: 9 boundaries");
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                foreach (var value in new UnityEngine.Object[] { material, lut, target, pixels })
                    UnityEngine.Object.DestroyImmediate(value);
            }
        }

        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("build/native-lighting/inheritance-fixtures.json"));
            var fixtures = (JArray)document["fixtures"].DeepClone();
            foreach (var row in document["owner_fixtures"])
                fixtures.Add(row.DeepClone());
            var owned = new List<Material>();
            var target = new RenderTexture(2, 2, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(2, 2, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            var textures = new Dictionary<string, Texture>();
            var count = 0;
            LovePlusNativeLighting.SetCameraView(Matrix4x4.identity);
            try
            {
                foreach (var fixture in fixtures)
                {
                    var history = new Dictionary<int, int>();
                    var owners = fixture["owners"] as JArray ?? new JArray(fixture.DeepClone());
                    foreach (var owner in owners)
                    {
                        var bindings = LovePlusNativeLighting.ResolveInheritedComposite(owner["models"].ToObject<string[]>(), history);
                        var expectedBindings = (JArray)owner["bindings"];
                        Require(bindings.Count == expectedBindings.Count, "Native association count: " + fixture["name"]);
                        foreach (var expected in expectedBindings)
                        {
                            var binding = bindings.Single(value => value.Model == (string)expected["model"] && value.Slot == (int)expected["slot"]);
                            var tables = expected["tables"].ToObject<Dictionary<int, int>>();
                            Require(binding.Tables.Count == tables.Count && tables.All(pair => binding.Tables[pair.Key] == pair.Value),
                                "Native predecessor differs: " + fixture["name"]);
                            var material = new Material(Shader.Find("Hidden/LovePlus Native Lighting Probe"));
                            owned.Add(material);
                            // The old isolated material path cannot supply this
                            // table; the full composite must establish it first.
                            try
                            {
                                LovePlusNativeLighting.Configure(material, binding.Model, binding.Slot);
                                throw new InvalidOperationException("Isolated inherited material silently invented an initial LUT");
                            }
                            catch (InvalidDataException) { }
                            LovePlusNativeLighting.ConfigureInherited(material, binding);
                            var texture = material.GetTexture("_NativeLightingLut");
                            var key = binding.Model + "/" + binding.Slot + "/" + string.Join(",", tables.OrderBy(pair => pair.Key));
                            if (textures.TryGetValue(key, out var cached)) Require(texture == cached, "Equivalent histories rebuilt their LUT");
                            else textures.Add(key, texture);
                            foreach (var gpu in expected["gpu"])
                            {
                                LovePlusNativeLighting.SetScenePreset((int)gpu["preset"]);
                                Require(material.GetTexture("_NativeLightingLut") == texture, "Scene change lost inherited LUT");
                                var normal = gpu["normal"].ToObject<float[]>();
                                var view = gpu["view"].ToObject<float[]>();
                                material.SetVector("_ProbeNormal", new Vector4(normal[0], normal[1], normal[2], 0));
                                material.SetVector("_ProbeView", new Vector4(view[0], view[1], view[2], 0));
                                for (var secondary = 0; secondary < 2; secondary++)
                                {
                                    material.SetFloat("_ProbeSecondary", secondary);
                                    Graphics.Blit(Texture2D.whiteTexture, target, material);
                                    RenderTexture.active = target;
                                    pixels.ReadPixels(new Rect(0, 0, 2, 2), 0, 0); pixels.Apply();
                                    var actual = pixels.GetPixel(0, 0);
                                    var expectedPixel = gpu["expected"][secondary].ToObject<float[]>();
                                    for (var channel = 0; channel < 4; channel++)
                                        Require(Mathf.Abs(actual[channel] - expectedPixel[channel]) <= .002f,
                                            $"Inherited GPU {fixture["name"]}/{gpu["preset"]}/{secondary}/{channel}: {actual[channel]} != {expectedPixel[channel]}");
                                    count++;
                                }
                            }
                        }
                    }
                }
                // All instances coexist above. Updating one must not mutate
                // another's tables; the cache is keyed by resolved history.
                Require(textures.Count > 1 && textures.Values.Distinct().Count() == textures.Count,
                    "Different native histories shared mutable table storage");
                Debug.Log($"LOVEPLUS_NATIVE_INHERITED_LIGHTING_OK: {fixtures.Count} histories; {count} GPU outputs");
            }
            finally
            {
                RenderTexture.active = previous;
                foreach (var material in owned) UnityEngine.Object.DestroyImmediate(material);
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
                LovePlusNativeLighting.SetScenePreset(0);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
