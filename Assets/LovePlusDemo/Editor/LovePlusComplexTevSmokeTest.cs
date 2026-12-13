using System;
using System.IO;
using System.Linq;
using System.Threading;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusComplexTevSmokeTest
    {
        private sealed class Fixture
        {
            public string model;
            public int slot;
            public int texture_units;
            public float[] tex0, tex1, tex2, constant0, primary, secondary, expected;
            public float[][] constants;
        }

        private static Color ColorOf(float[] values) => new Color(values[0], values[1], values[2], values[3]);

        public static void RunFromCommandLine()
        {
            RunFixtures("build/complex-tev/gpu-fixtures.json", .005f);
        }

        public static void RunCapturedConstantsFromCommandLine()
        {
            var path = Environment.GetEnvironmentVariable("LOVEPLUS_CAPTURED_TEV_FIXTURES");
            if (string.IsNullOrEmpty(path)) throw new InvalidOperationException("Set LOVEPLUS_CAPTURED_TEV_FIXTURES.");
            RunFixtures(path, .0005f);
            Debug.Log("LOVEPLUS_CAPTURED_TEV_CONSTANTS_GPU_OK: controlled inputs, not matched LCD pixels");
        }

        private static void RunFixtures(string path, float tolerance)
        {
            var fixtures = JsonConvert.DeserializeObject<Fixture[]>(File.ReadAllText(path));
            var reduced = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMaterialState").text)["tev_programs"];
            foreach (var fixture in fixtures)
            {
                Check(fixture, tolerance: tolerance);
                if (fixture.texture_units == 3) Check(fixture, "LovePlus/Character Unlit Eye", tolerance);
                var reducedProgram = reduced[fixture.model]?[fixture.slot] as JObject;
                var kind = (string)reducedProgram?["kind"];
                if (kind == "hair" || kind == "lit_texture") Check(fixture, "LovePlus/Character Unlit Hair", tolerance);
                if (kind == "face") Check(fixture, "LovePlus/Character Unlit Face Overlay", tolerance);
            }
            Debug.Log("LOVEPLUS_COMPLEX_TEV_GPU_OK: " + fixtures.Length);
        }

        public static void RunBindingsFromCommandLine()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(
                UnityEditor.SceneManagement.NewSceneSetup.EmptyScene,
                UnityEditor.SceneManagement.NewSceneMode.Single);
            EditorApplication.playModeStateChanged += OnBindingsPlayMode;
            EditorApplication.isPlaying = true;
        }

        private static void OnBindingsPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnBindingsPlayMode;
            RunBindingsAsync();
        }

        private static async void RunBindingsAsync()
        {
            var root = new GameObject("Complex material binding regression");
            try
            {
                // This test validates selected model/texture records, not every
                // unrelated multi-GB audio archive in the full content pack.
                var scan = LovePlusExternalContentScanner.ScanFast(LovePlusExternalContentRoot.DefaultPath);
                if (!LovePlusModelDebugLibrary.TryCreate(scan, out var library, out var error))
                    throw new InvalidOperationException(error);
                var programs = (JObject)JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMaterialState").text)["complex_programs"];
                var count = 0;
                foreach (var model in programs.Properties())
                {
                    Debug.Log("LOVEPLUS_COMPLEX_BINDING_MODEL: " + model.Name);
                    using (var loaded = await LovePlusLoadedDebugModel.LoadAsync(library.Find(model.Name), root.transform,
                               0, CancellationToken.None, new GLTFast.UninterruptedDeferAgent()))
                    {
                        var materials = loaded.Container.GetComponentsInChildren<Renderer>(true)
                            .SelectMany(value => value.sharedMaterials).Where(value => value != null).Distinct();
                        foreach (var material in materials)
                        {
                            if (material.GetTag("LovePlusComplexModel", false, "") != model.Name) continue;
                            count++;
                            var slot = material.GetTag("LovePlusComplexSlot", false);
                            var units = (JArray)model.Value[slot]["textures"];
                            for (var unit = 0; unit < units.Count; unit++)
                            {
                                var texture = material.GetTexture(unit == 0 ? "_MainTex" : "_NativeTex" + unit) as Texture2D;
                                var expectedLevels = 1 + ((JArray)units[unit]["mips"]).Count;
                                if (texture == null || texture.name != (string)units[unit]["name"] || texture.mipmapCount != expectedLevels)
                                    throw new InvalidOperationException($"Native TEXU/mip binding mismatch {model.Name}/{slot}/{unit}");
                            }
                        }
                    }
                }
                if (count != programs.Properties().Sum(model => ((JObject)model.Value).Count))
                    throw new InvalidOperationException("Complex material corpus incomplete: " + count);
                Debug.Log("LOVEPLUS_COMPLEX_TEV_BINDINGS_OK: " + count);
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void Check(Fixture fixture, string shaderName = "LovePlus/Character Unlit Cutout", float tolerance = .005f)
        {
            var source = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var detail = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var highlight = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var material = new Material(Shader.Find(shaderName));
            var target = new RenderTexture(4, 4, 16, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var cameraObject = new GameObject("Complex TEV oracle camera");
            var camera = cameraObject.AddComponent<Camera>();
            var previous = RenderTexture.active;
            try
            {
                source.SetPixel(0, 0, ColorOf(fixture.tex0)); source.Apply();
                detail.SetPixel(0, 0, ColorOf(fixture.tex1)); detail.Apply();
                highlight.SetPixel(0, 0, ColorOf(fixture.tex2)); highlight.Apply();
                LovePlusNativeMaterialState.ConfigureComplexProgram(material, fixture.model, fixture.slot);
                if (fixture.constants != null)
                {
                    if (fixture.constants.Length != 6) throw new InvalidDataException("Expected six material constants.");
                    material.SetVectorArray("_NativeTevConstants", fixture.constants.Select(row => (Vector4)ColorOf(row)).ToArray());
                    if (material.HasProperty("_HairColor")) material.SetColor("_HairColor", ColorOf(fixture.constants[1]));
                    if (material.HasProperty("_FaceConstant1")) material.SetColor("_FaceConstant1", ColorOf(fixture.constants[1]));
                }
                material.mainTexture = source;
                material.SetTexture("_NativeTex1", detail);
                material.SetTexture("_NativeTex2", highlight);
                material.SetColor("_NativeConstant0", ColorOf(fixture.constant0));
                material.SetColor("_FragmentPrimary", ColorOf(fixture.primary));
                material.SetColor("_FragmentSecondary", ColorOf(fixture.secondary));
                if (material.HasProperty("_HairFragmentPrimary"))
                {
                    material.SetColor("_HairFragmentPrimary", ColorOf(fixture.primary));
                    material.SetColor("_HairFragmentSecondary", ColorOf(fixture.secondary));
                }
                if (material.HasProperty("_FaceFragmentPrimary"))
                {
                    material.SetColor("_FaceFragmentPrimary", ColorOf(fixture.primary));
                    material.SetColor("_FaceFragmentSecondary", ColorOf(fixture.secondary));
                    material.SetColor("_FaceConstant0", ColorOf(fixture.constant0));
                }
                if (material.HasProperty("_Cutoff")) material.SetFloat("_Cutoff", 0);
                quad.layer = 31;
                quad.GetComponent<Renderer>().sharedMaterial = material;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.orthographic = true;
                camera.orthographicSize = .5f;
                camera.transform.position = new Vector3(0, 0, -2);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 4, 4), 0, 0); pixels.Apply();
                var actual = pixels.GetPixel(2, 2);
                for (var channel = 0; channel < 4; channel++)
                    if (Mathf.Abs(actual[channel] - fixture.expected[channel]) > tolerance)
                        throw new InvalidOperationException($"Complex TEV mismatch {fixture.model}/{fixture.slot} channel {channel}: {actual[channel]} != {fixture.expected[channel]}");
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                foreach (var value in new UnityEngine.Object[] { source, detail, highlight, material, target, pixels, quad, cameraObject })
                    UnityEngine.Object.DestroyImmediate(value);
            }
        }
    }
}
