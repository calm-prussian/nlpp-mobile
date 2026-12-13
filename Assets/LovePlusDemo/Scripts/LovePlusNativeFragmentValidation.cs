using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo
{
    public static class LovePlusNativeFragmentValidation
    {
        // Explicit diagnostic entry point only; never part of normal rendering.
        public static readonly string[] ProductionShaders = {
            "LovePlus/Character Unlit Cutout", "LovePlus/Character Unlit Eye",
            "LovePlus/Character Unlit Hair", "LovePlus/Character Unlit Face Overlay"
        };

        public static int Run(JObject report, string shaderName, bool production = true, bool lightOnly = false)
        {
            if ((bool?)report["pixel_comparison_verified"] != false ||
                (bool?)report["texture_inputs_captured"] != false ||
                !(report["fixtures"] is JArray fixtures) || fixtures.Count == 0)
                throw new InvalidDataException("Expected input-only paired fragment fixtures.");
            if (lightOnly && production) throw new InvalidOperationException("Choose a single fragment test path.");
            var shader = Shader.Find(shaderName);
            if (shader == null || !shader.isSupported) throw new InvalidOperationException("Unsupported fragment shader: " + shaderName);
            if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat) ||
                !SystemInfo.SupportsTextureFormat(TextureFormat.RGBAFloat))
                throw new InvalidOperationException("Fragment comparison requires floating-point readback.");
            var previousView = Camera.main != null ? Camera.main.worldToCameraMatrix : Matrix4x4.identity;
            var material = new Material(shader);
            var size = production ? 3 : 2;
            var target = new RenderTexture(size, size, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(size, size, TextureFormat.RGBAFloat, false, true);
            var cameraObject = production ? new GameObject("Paired original fragment camera") : null;
            var meshObject = production ? new GameObject("Paired original fragment sample") : null;
            var mesh = production ? new Mesh() : null;
            var renderCamera = production ? cameraObject.AddComponent<Camera>() : null;
            var fog = RenderSettings.fog;
            if (production)
            {
                RenderSettings.fog = false;
                renderCamera.enabled = false;
                renderCamera.cullingMask = 1 << 31;
                renderCamera.clearFlags = CameraClearFlags.SolidColor;
                renderCamera.backgroundColor = Color.clear;
                renderCamera.targetTexture = target;
                meshObject.layer = 31;
                meshObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                meshObject.AddComponent<MeshRenderer>().sharedMaterial = material;
                mesh.vertices = new Vector3[4];
                mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                mesh.colors = Enumerable.Repeat(Color.white, 4).ToArray();
                mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
            }
            var textures = Enumerable.Range(0, 3).Select(_ =>
                new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true)).ToArray();
            var previous = RenderTexture.active;
            var failures = new List<string>();
            var count = 0;
            try
            {
                foreach (var row in fixtures)
                foreach (var preset in row["preset_candidates"])
                {
                    var camera = Matrix4x4.identity;
                    for (var r = 0; r < 3; r++) for (var c = 0; c < 4; c++) camera[r,c] = (float)row["camera"][r*4+c];
                    LovePlusNativeLighting.SetCameraView(camera);
                    if (!lightOnly) LovePlusNativeMaterialState.ConfigureComplexProgram(material, (string)row["model"], (int)row["slot"]);
                    LovePlusNativeLighting.ConfigureProgram(material, (int)row["program"], (int)preset);
                    material.SetVectorArray("_NativeTevConstants", row["constants"].Select(Vector).ToArray());
                    material.SetVector("_NativeConstant0", Vector(row["constant0"]));
                    if (material.HasProperty("_HairColor")) material.SetVector("_HairColor", Vector(row["constants"][1]));
                    if (material.HasProperty("_FaceConstant0")) material.SetVector("_FaceConstant0", Vector(row["constant0"]));
                    if (material.HasProperty("_FaceConstant1")) material.SetVector("_FaceConstant1", Vector(row["constants"][1]));
                    material.SetVector("_ProbeNormal", Vector(row["normal"]));
                    material.SetVector("_ProbeView", Vector(row["view"]));
                    if (production)
                    {
                        // Three pixels place the centre sample exactly at the
                        // captured view vector. The quad is a sampling fixture,
                        // not an invented reconstruction of the original mesh.
                        var centre = -(Vector3)Vector(row["view"]);
                        renderCamera.worldToCameraMatrix = camera;
                        renderCamera.projectionMatrix = Matrix4x4.Ortho(centre.x - .5f, centre.x + .5f,
                            centre.y - .5f, centre.y + .5f, .01f, 10000f);
                        mesh.vertices = new[] { new Vector3(-.5f,-.5f,0), new Vector3(.5f,-.5f,0),
                            new Vector3(-.5f,.5f,0), new Vector3(.5f,.5f,0) }
                            .Select(offset => camera.inverse.MultiplyPoint3x4(centre + offset)).ToArray();
                        mesh.normals = Enumerable.Repeat(camera.inverse.MultiplyVector((Vector3)Vector(row["normal"])), 4).ToArray();
                        mesh.RecalculateBounds();
                        material.SetFloat("_Cutoff", 0);
                    }
                    for (var unit = 0; unit < 3; unit++)
                    {
                        textures[unit].SetPixel(0, 0, (Color)Vector(row["tex" + unit]));
                        textures[unit].Apply();
                        material.SetTexture(unit == 0 ? "_MainTex" : "_NativeTex" + unit, textures[unit]);
                        if (!lightOnly)
                        {
                            material.SetTexture("_NativeTex" + unit, textures[unit]);
                            material.SetVector("_NativeTextureSize" + unit, Vector4.one);
                            material.SetVector("_NativeSampler" + unit, Vector4.zero);
                        }
                    }
                    foreach (var samplerCount in lightOnly ? new[] { 0 } : new[] { 0, 3 })
                    foreach (var output in production ? new[] { 0 } : lightOnly ? new[] { 1, 2 } : new[] { 1, 2, 0 })
                    {
                        if (!lightOnly) material.SetInt("_NativeSamplerCount", samplerCount);
                        material.SetFloat("_ProbeOutput", output);
                        if (lightOnly) material.SetFloat("_ProbeSecondary", output == 2 ? 1 : 0);
                        if (production) renderCamera.Render();
                        else Graphics.Blit(textures[0], target, material);
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect(0, 0, size, size), 0, 0); pixels.Apply();
                        var actual = pixels.GetPixel(size / 2, size / 2);
                        var expected = Vector(row[output == 1 ? "primary" : output == 2 ? "secondary" : "expected"]);
                        // TEV's byte-quantized output must reach the floating
                        // render target without an extra half/fixed conversion.
                        // This is not an original LCD/full-frame comparison.
                        if (!WithinTolerance(actual, expected, production ? .000001f : output == 0 ? .0005f : .0002f))
                            failures.Add($"{row["model"]}/{row["slot"]} trigger={row["trigger_index"]} vertex={row["vertex_index"]} preset={preset} samplers={samplerCount} output={output}: {actual.ToString("F7")} != {expected.ToString("F7")}");
                        count++;
                    }
                }
                foreach (var failure in failures.Take(30)) Debug.LogError("LOVEPLUS_PAIRED_FRAGMENT_MISMATCH: " + failure);
                if (failures.Count != 0)
                    throw new InvalidOperationException($"Paired fragment outputs differ: {failures.Count}/{count}");
                Debug.Log($"LOVEPLUS_PAIRED_FRAGMENT_GPU_OK: {count}; shader={material.shader.name}; gpu={SystemInfo.graphicsDeviceType}; controlled textures, not LCD pixels");
                return count;
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                foreach (var texture in textures) UnityEngine.Object.DestroyImmediate(texture);
                foreach (var value in new UnityEngine.Object[] { material, target, pixels, cameraObject, meshObject, mesh }) UnityEngine.Object.DestroyImmediate(value);
                RenderSettings.fog = fog;
                LovePlusNativeLighting.SetCameraView(previousView);
            }
        }

        public static bool WithinTolerance(Color actual, Vector4 expected, float tolerance)
        {
            for (var channel = 0; channel < 4; channel++)
            {
                var error = Mathf.Abs(actual[channel] - expected[channel]);
                if (float.IsNaN(error) || float.IsInfinity(error) || error > tolerance) return false;
            }
            return true;
        }

        private static Vector4 Vector(JToken row) => new Vector4((float)row[0], (float)row[1], (float)row[2], row.Count() > 3 ? (float)row[3] : 0);
    }
}
