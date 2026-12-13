using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using LovePlus.Content;
using UnityEditor;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using LovePlus.Models;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeSamplerSmokeTest
    {
        public static async void RunProductionTrianglesFromCommandLine()
        {
            try
            {
                var paths = Environment.GetEnvironmentVariable("LOVEPLUS_INTERPOLATED_TEXTURE_FIXTURES");
                if (string.IsNullOrEmpty(paths)) throw new InvalidOperationException("Provide captured production triangle fixtures.");
                foreach (var shader in LovePlusNativeFragmentValidation.ProductionShaders)
                    await LovePlusCapturedTextureValidation.RunFiles(paths.Split(Path.PathSeparator), true, "fine", shader);
                Debug.Log("LOVEPLUS_PRODUCTION_TRIANGLES_OK: actual textures and posed triangles; not full-frame or live skinning validation");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static async void RunCapturedTexturesFromCommandLine()
        {
            try
            {
                var interpolatedPaths = Environment.GetEnvironmentVariable("LOVEPLUS_INTERPOLATED_TEXTURE_FIXTURES");
                var interpolated = !string.IsNullOrEmpty(interpolatedPaths);
                var paths = interpolated ? interpolatedPaths : Environment.GetEnvironmentVariable("LOVEPLUS_CAPTURED_TEXTURE_FIXTURES");
                if (string.IsNullOrEmpty(paths)) throw new InvalidOperationException("Provide captured texture fixtures.");
                await LovePlusCapturedTextureValidation.RunFiles(paths.Split(Path.PathSeparator), interpolated,
                    Environment.GetEnvironmentVariable("LOVEPLUS_TEXTURE_DERIVATIVE_MODEL") ?? "fine");
                RunFromCommandLine();
                RunDerivativesFromCommandLine();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunDerivativesFromCommandLine()
        {
            var texture = new Texture2D(8, 8, TextureFormat.RGBAFloat, 4, true)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            var material = new Material(Shader.Find("Hidden/LovePlus/NativeSamplerProbe"));
            var target = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            try
            {
                for (var level = 0; level < 4; level++)
                    texture.SetPixels(Enumerable.Repeat(new Color(0, 0, level / 4f, 1), (8 >> level) * (8 >> level)).ToArray(), level);
                texture.Apply(false, false);
                material.SetFloat("_UseDerivatives", 1);
                material.SetVector("_State", new Vector4(5, 1, 0, 3));
                foreach (var gradient in new[] { new Vector4(2,2,0,0), new Vector4(1.25f,1.25f,0,0),
                    new Vector4(-3,3,0,0), new Vector4(0,0,2,2), new Vector4(1,0,0,4), new Vector4(.5f,.5f,0,0) })
                {
                    material.SetVector("_DerivativeX", new Vector4(gradient.x, gradient.y, 0, 0));
                    material.SetVector("_DerivativeY", new Vector4(gradient.z, gradient.w, 0, 0));
                    Graphics.Blit(texture, target, material);
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0,0,4,4),0,0); pixels.Apply();
                    var footprint = Mathf.Max(Mathf.Abs(gradient.x), Mathf.Abs(gradient.y), Mathf.Abs(gradient.z), Mathf.Abs(gradient.w));
                    var expected = Mathf.Clamp(Mathf.Log(footprint, 2), 0, 3) / 4;
                    if (Mathf.Abs(pixels.GetPixel(2, 2).b - expected) > .0001f)
                        throw new InvalidOperationException($"Native derivative mip {gradient}: {pixels.GetPixel(2, 2).b} != {expected}");
                }
                Debug.Log("LOVEPLUS_NATIVE_DERIVATIVE_MIP_OK: 6 gradients");
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                foreach (var value in new UnityEngine.Object[] { texture, material, target, pixels })
                    UnityEngine.Object.DestroyImmediate(value);
            }
        }

        private sealed class Fixture
        {
            public float[] state, uv, expected;
            public float lod, bias;
        }
        public static void RunFromCommandLine()
        {
            VerifySharedImageIndependentSamplers();
            VerifyReplacementSamplerLevels();
            var fixtures = JsonConvert.DeserializeObject<Fixture[]>(File.ReadAllText("build/native-sampler/gpu-fixtures.json"));
            var texture = new Texture2D(8, 8, TextureFormat.RGBAFloat, 4, true)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            var material = new Material(Shader.Find("Hidden/LovePlus/NativeSamplerProbe"));
            var target = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            try
            {
                for (var level = 0; level < 4; level++)
                {
                    var size = 8 >> level;
                    var colors = new Color[size * size];
                    for (var y = 0; y < size; y++)
                        for (var x = 0; x < size; x++)
                            colors[y*size+x] = new Color(x/8f, y/8f, level/4f, 1);
                    texture.SetPixels(colors, level);
                }
                texture.Apply(false, false);
                foreach (var fixture in fixtures)
                {
                    material.SetVector("_State", new Vector4(fixture.state[0],fixture.state[1],fixture.state[2],fixture.state[3]));
                    material.SetVector("_Probe", new Vector4(fixture.uv[0],fixture.uv[1],fixture.lod,fixture.bias));
                    Graphics.Blit(texture, target, material);
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0,0,4,4),0,0); pixels.Apply();
                    var actual = pixels.GetPixel(2,2);
                    for (var channel=0; channel<4; channel++)
                        if (Mathf.Abs(actual[channel]-fixture.expected[channel]) > .002f)
                            throw new InvalidOperationException($"Native sampler mismatch state={string.Join(",",fixture.state)}, lod={fixture.lod}, channel={channel}: {actual[channel]} != {fixture.expected[channel]}");
                }
                Debug.Log("LOVEPLUS_NATIVE_SAMPLER_GPU_OK:" + fixtures.Length);
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                foreach (var value in new UnityEngine.Object[] {texture, material, target, pixels})
                    UnityEngine.Object.DestroyImmediate(value);
            }
        }

        private static void VerifySharedImageIndependentSamplers()
        {
            var shader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit");
            var first = new Material(shader);
            var second = new Material(shader);
            var linear = new Texture2D(8, 8, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var point = new Texture2D(4, 4, TextureFormat.RGBA32, false)
                { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            var owned = new System.Collections.Generic.List<Texture2D>();
            try
            {
                linear.SetPixels(Enumerable.Repeat(Color.red, 64).ToArray()); linear.Apply();
                point.SetPixels(Enumerable.Repeat(Color.green, 16).ToArray()); point.Apply();
                var levels = new[] { linear.EncodeToPNG(), point.EncodeToPNG() };
                var bindings = new[] { (first, "_MainTex", (Texture)linear),
                    (second, "_MainTex", (Texture)point), (second, "_NativeTex0", (Texture)point) };
                LovePlusOriginalTexture.Replace(bindings, "fixture", levels, owned);
                if (first.mainTexture.filterMode != FilterMode.Bilinear || second.mainTexture.filterMode != FilterMode.Point ||
                    first.mainTexture.wrapMode != TextureWrapMode.Clamp || second.mainTexture.wrapMode != TextureWrapMode.Repeat)
                    throw new InvalidOperationException("Shared replacement image overwrote per-material sampler state");
                if (first.mainTexture == second.mainTexture || second.mainTexture != second.GetTexture("_NativeTex0"))
                    throw new InvalidOperationException("Replacement aliasing ignored sampler identity");
                foreach (var texture in owned)
                    if (texture.mipmapCount != 2 || texture.GetPixels32(0).Any(color => !color.Equals((Color32)Color.red)) ||
                        texture.GetPixels32(1).Any(color => !color.Equals((Color32)Color.green)))
                        throw new InvalidOperationException("Original authored mip pixels were regenerated");
                Debug.Log("LOVEPLUS_NATIVE_SHARED_TEXTURE_SAMPLERS_OK");
            }
            finally
            {
                foreach (var texture in owned) UnityEngine.Object.DestroyImmediate(texture);
                foreach (var value in new UnityEngine.Object[] { first, second, linear, point }) UnityEngine.Object.DestroyImmediate(value);
            }
        }

        private static void VerifyReplacementSamplerLevels()
        {
            var programs = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMaterialState").text)["complex_programs"];
            var original = JObject.Parse(File.ReadAllText("build/native-sampler/replacement-fixtures.json"));
            var material = new Material(LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit"));
            var single = new Texture2D(8, 8, TextureFormat.RGBA32, 1, false);
            var multiple = new Texture2D(8, 8, TextureFormat.RGBA32, 4, false);
            var count = 0;
            try
            {
                foreach (var model in ((JObject)programs).Properties())
                    foreach (var slot in ((JObject)model.Value).Properties())
                    {
                        LovePlusNativeMaterialState.ConfigureComplexProgram(material, model.Name, int.Parse(slot.Name));
                        var units = slot.Value["textures"];
                        for (var unit = 0; unit < units.Count(); unit++)
                        {
                            var source = units[unit];
                            foreach (var texture in new[] { multiple, single, multiple })
                            {
                                LovePlusNativeMaterialState.RefreshReplacementSampler(material, "_NativeTex" + unit, texture);
                                var key = $"{source["min_filter"]}:{source["mag_filter"]}:{texture.mipmapCount}";
                                var row = original[key];
                                var actual = material.GetVector("_NativeSampler" + unit);
                                var expected = new Vector4((float)row["min_filter"], (float)row["mag_filter"],
                                    (float)row["min_lod"], (float)row["max_lod"]);
                                if (actual != expected) throw new InvalidOperationException("Replacement sampler retained old TEXI levels: " + key);
                                if (material.GetVector("_NativeTextureSize" + unit) != new Vector4(8, 8, 0, 0))
                                    throw new InvalidOperationException("Replacement sampler retained old dimensions");
                                count++;
                            }
                        }
                    }
                Debug.Log("LOVEPLUS_NATIVE_REPLACEMENT_SAMPLER_OK: " + count);
            }
            finally
            {
                foreach (var value in new UnityEngine.Object[] { material, single, multiple }) UnityEngine.Object.DestroyImmediate(value);
            }
        }
    }
}
