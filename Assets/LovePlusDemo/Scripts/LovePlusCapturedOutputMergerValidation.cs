using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo
{
    // Actual COMB/STAT, controlled destination/depth. Not original visibility.
    public static class LovePlusCapturedOutputMergerValidation
    {
        public static int RunStateMatrix(JToken cases, string derivativeModel)
        {
            var material = new Material(Shader.Find("Hidden/LovePlus/ComposedDrawProbe"));
            var mesh = new Mesh();
            try
            {
                mesh.vertices = new Vector3[3];
                mesh.SetUVs(0, new List<Vector4> { new Vector4(-1,-1,0,1),
                    new Vector4(3,-1,0,1), new Vector4(-1,3,0,1) });
                mesh.triangles = new[] { 0, 1, 2 };
                var count = 0;
                foreach (var row in cases)
                {
                    if (row["controlled_source_rgba"] == null)
                        throw new InvalidDataException("STAT matrix needs an explicit controlled source color.");
                    count += Run(material, mesh, row, derivativeModel);
                }
                if (count == 0) throw new InvalidDataException("Empty controlled STAT matrix.");
                return count;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(material);
            }
        }

        public static void RestorePreDepthState(Material material, uint cull = 0)
        {
            LovePlusNativeMaterialState.ApplyRenderRegisters(material, new Dictionary<int, uint>
            {
                [0x40] = cull, [0x100] = 0x100, [0x101] = 0x01010000, [0x107] = 0xf10, [0x113] = 15
            });
            material.SetFloat("_ProbeDepth", .5f);
            material.SetFloat("_UseCapturedDepth", 0);
            material.DisableKeyword("LOVEPLUS_CAPTURED_DEPTH");
        }

        public static int Run(Material material, Mesh mesh, JToken row, string derivativeModel)
        {
            var fixture = row["output_merger"];
            if (fixture == null) return 0; // Older pre-depth fixtures remain supported.
            var registers = fixture["registers"].ToObject<Dictionary<int, uint>>();
            if ((registers[0x105] & 1) != 0 || fixture["cases"].HasValues == false)
                throw new InvalidDataException("Expected nonempty controlled output cases with stencil disabled.");
            var width = (int)row["extent"][0];
            var height = (int)row["extent"][1];
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            var witness = new Material(material.shader);
            var command = new CommandBuffer();
            var previous = RenderTexture.active;
            var count = 0;
            Color Bytes(JToken value) => new Color((float)value[0]/255, (float)value[1]/255,
                (float)value[2]/255, (float)value[3]/255);
            try
            {
                target.Create();
                if (target.depth < 24) throw new InvalidOperationException("Output probe needs a 24-bit depth attachment.");
                RestorePreDepthState(witness);
                witness.SetFloat("_Output", 4);
                witness.SetFloat("_NativeZTest", (int)CompareFunction.LessEqual);
                witness.SetFloat("_ProbeDepth", (float)fixture["witness_depth"]);
                witness.SetVector("_WitnessColor", Bytes(fixture["witness_color"]));
                LovePlusNativeMaterialState.ApplyRenderRegisters(material, registers);
                // Legacy fixtures deliberately disable culling. Captured-depth
                // fixtures additionally verify original clip winding and W/Z.
                if ((bool?)fixture["captured_depth"] == true)
                    LovePlusCapturedDepthValidation.Configure(material, row["captured_depth"]);
                else
                    material.SetFloat("_NativeCull", (int)CullMode.Off);
                material.SetFloat("_Output", row["controlled_source_rgba"] == null ? 3 : 4);
                if (row["controlled_source_rgba"] != null)
                    material.SetVector("_WitnessColor", Bytes(row["controlled_source_rgba"]));
                foreach (var sample in fixture["cases"])
                {
                    material.SetFloat("_ProbeDepth", (float)sample["depth"]);
                    command.Clear();
                    command.SetRenderTarget(target);
                    command.SetViewport(new Rect(0, 0, width, height));
                    var logicalClear = (float?)sample["clear_depth"] ?? (float)fixture["clear_depth"];
                    // CommandBuffer accepts logical near-to-far clear depth;
                    // the backend handles reversed Z (unlike explicit SV_Depth).
                    command.ClearRenderTarget(true, true, Bytes(fixture["background"]), logicalClear);
                    command.DrawMesh(mesh, Matrix4x4.identity, material);
                    Graphics.ExecuteCommandBuffer(command);
                    for (var pass = 0; pass < 2; pass++)
                    {
                        if (pass == 1)
                        {
                            command.Clear();
                            command.SetRenderTarget(target);
                            command.SetViewport(new Rect(0, 0, width, height));
                            command.DrawMesh(mesh, Matrix4x4.identity, witness);
                            Graphics.ExecuteCommandBuffer(command);
                        }
                        RenderTexture.active = target;
                        pixels.ReadPixels(new Rect((int)row["pixel"][0], (int)row["pixel"][1], 1, 1), 0, 0);
                        pixels.Apply();
                        var actual = pixels.GetPixel(0, 0);
                        var expected = Bytes(sample["expected"][derivativeModel][pass == 0 ? "color" : "witness"]);
                        // Pinned software blending truncates; UNorm hardware may
                        // round instead. This explicit one-byte bound is not a
                        // widening of the r43 pre-blend floating-point tolerance.
                        if (!LovePlusNativeFragmentValidation.WithinTolerance(actual, expected, 1f/255 + .000001f))
                            throw new InvalidOperationException($"Captured output differs: {row["model"]}/{row["slot"]}, draw={row["trigger_index"]}, depth={sample["depth"]}, clear={logicalClear}, witness={pass}, attachment={target.depthStencilFormat}: {actual.ToString("F7")} != {expected.ToString("F7")}");
                        count++;
                    }
                }
                return count;
            }
            finally
            {
                RestorePreDepthState(material);
                RenderTexture.active = previous;
                command.Release();
                target.Release();
                foreach (var value in new UnityEngine.Object[] { witness, target, pixels }) UnityEngine.Object.DestroyImmediate(value);
            }
        }
    }
}
