using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo
{
    public static class LovePlusCapturedDepthValidation
    {
        public static void Configure(Material material, JToken depth)
        {
            if (depth == null || ((int)depth["mode"] != 0 && (int)depth["mode"] != 1))
                throw new InvalidDataException("Missing original W/Z depth mapping.");
            material.SetVector("_CapturedDepthMap", new Vector4((float)depth["scale"], (float)depth["offset"], (int)depth["mode"], 0));
            material.SetFloat("_UseCapturedDepth", 1);
            // Explicit depth is required only for the original W/Z mapping.
            // Keep the legacy hardware-rasterized depth/tie checks separate.
            material.EnableKeyword("LOVEPLUS_CAPTURED_DEPTH");
        }

        // Original clip XYZ/W and winding, not a Unity camera-owner replay.
        public static int Run(Material material, Mesh mesh, JToken row)
        {
            var depth = row["captured_depth"];
            if (depth == null) return 0;
            var width = (int)row["extent"][0];
            var height = (int)row["extent"][1];
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var command = new CommandBuffer();
            var previous = RenderTexture.active;
            var indices = mesh.triangles;
            try
            {
                target.Create();
                LovePlusCapturedOutputMergerValidation.RestorePreDepthState(material);
                Configure(material, depth);
                Color Render()
                {
                    command.Clear();
                    command.SetRenderTarget(target);
                    command.SetViewport(new Rect(0,0,width,height));
                    command.ClearRenderTarget(false, true, Color.clear);
                    command.DrawMesh(mesh, Matrix4x4.identity, material);
                    Graphics.ExecuteCommandBuffer(command);
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect((int)row["pixel"][0],(int)row["pixel"][1],1,1),0,0);
                    pixels.Apply();
                    return pixels.GetPixel(0,0);
                }
                material.SetFloat("_Output", 5);
                var actual = Render();
                var expected = new Vector4((float)depth["expected"],0,0,1);
                if (!LovePlusNativeFragmentValidation.WithinTolerance(actual, expected, .000002f))
                    throw new InvalidOperationException($"Captured depth differs: draw={row["trigger_index"]}, mode={depth["mode"]}: {actual.ToString("F8")} != {expected.ToString("F8")}");
                LovePlusCapturedOutputMergerValidation.RestorePreDepthState(material, (uint)depth["registers"]["64"]);
                Configure(material, depth);
                material.SetFloat("_Output", 4);
                material.SetVector("_WitnessColor", Vector4.one);
                for (var winding = 0; winding < 2; winding++)
                {
                    mesh.triangles = winding == 0 ? indices : new[] { indices[0], indices[2], indices[1] };
                    actual = Render();
                    expected = (bool)depth["cull_survives"][winding] ? Vector4.one : Vector4.zero;
                    if (!LovePlusNativeFragmentValidation.WithinTolerance(actual, expected, .000001f))
                        throw new InvalidOperationException($"Captured culling differs: draw={row["trigger_index"]}, cull={depth["registers"]["64"]}, reversed={winding}: {actual} != {expected}");
                }
                return 3;
            }
            finally
            {
                mesh.triangles = indices;
                LovePlusCapturedOutputMergerValidation.RestorePreDepthState(material);
                RenderTexture.active = previous;
                command.Release();
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
