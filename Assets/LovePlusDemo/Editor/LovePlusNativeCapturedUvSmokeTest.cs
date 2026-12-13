using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    /// <summary>Production UV helper versus executed SHBIN vertex outputs, not LCD pixels.</summary>
    public static class LovePlusNativeCapturedUvSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var paths = Environment.GetEnvironmentVariable("LOVEPLUS_CAPTURED_UV_FIXTURES");
            if (string.IsNullOrEmpty(paths)) throw new InvalidOperationException("Set LOVEPLUS_CAPTURED_UV_FIXTURES.");
            var material = new Material(Shader.Find("Hidden/LovePlus Native Fragment Probe"));
            var target = new RenderTexture(2, 2, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(2, 2, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            var count = 0;
            try
            {
                material.SetFloat("_ProbeOutput", 3);
                material.SetVector("_NativeManmUvEnabled", Vector4.one);
                foreach (var path in paths.Split(Path.PathSeparator))
                {
                    var report = JObject.Parse(File.ReadAllText(path));
                    if ((bool?)report["vertex_uv_inputs_captured"] != true ||
                        (bool?)report["pixel_comparison_verified"] != false)
                        throw new InvalidDataException("Expected captured vertex UV report, not whole-frame evidence.");
                    foreach (var draw in report["uv_draws"])
                    {
                        if ((bool?)draw["affine_path"] != true)
                            throw new InvalidDataException("Captured projection UV branch requires a separate production comparison.");
                        var rows = draw["matrices"].Select(row => new Vector4(
                            (float)row[0], (float)row[1], (float)row[2], (float)row[3])).ToArray();
                        if (rows.Length != 6) throw new InvalidDataException("Expected three UV matrices.");
                        material.SetVectorArray("_NativeManmUvRows", rows);
                        foreach (var sample in draw["samples"])
                        {
                            var uv = sample["uv"];
                            for (var unit = 0; unit < 3; unit++)
                            {
                                // Exporter flips V once. The production helper conjugates
                                // the native transform by that same coordinate conversion.
                                material.SetVector("_ProbeUv", new Vector4((float)uv[0], 1 - (float)uv[1], unit, 0));
                                Graphics.Blit(Texture2D.whiteTexture, target, material);
                                RenderTexture.active = target;
                                pixels.ReadPixels(new Rect(0, 0, 2, 2), 0, 0);
                                pixels.Apply();
                                var expected = sample["outputs"][unit];
                                var actual = pixels.GetPixel(0, 0);
                                if (!float.IsFinite(actual.r) || !float.IsFinite(actual.g) ||
                                    Mathf.Abs(actual.r - (float)expected[0]) > .000002f ||
                                    Mathf.Abs(actual.g - (1 - (float)expected[1])) > .000002f)
                                    throw new InvalidOperationException($"Production UV mismatch: {path}, draw={draw["trigger_index"]}, unit={unit}");
                                count++;
                            }
                        }
                    }
                }
                if (count == 0) throw new InvalidDataException("No captured UV samples were checked.");
                Debug.Log($"LOVEPLUS_CAPTURED_UV_GPU_OK: samples={count}; gpu={SystemInfo.graphicsDeviceType}; not interpolated LCD pixels");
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
