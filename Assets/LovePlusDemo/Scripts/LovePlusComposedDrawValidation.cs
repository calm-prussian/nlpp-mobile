using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo
{
    public static class LovePlusComposedDrawValidation
    {
        // Uses captured clip-space input, not an invented Unity camera/pose.
        public static int Run(Material material, JToken row, string derivativeModel, out int outputMergerCount, out int depthCount)
        {
            outputMergerCount = 0;
            depthCount = 0;
            var shader = Shader.Find("Hidden/LovePlus/ComposedDrawProbe");
            if (shader == null || !shader.isSupported) throw new InvalidOperationException("Composed probe shader unavailable.");
            var previousView = Camera.main != null ? Camera.main.worldToCameraMatrix : Matrix4x4.identity;
            var previousTarget = RenderTexture.active;
            var width = (int)row["extent"][0];
            var height = (int)row["extent"][1];
            // The probe writes SV_Depth, so Metal requires an attached depth surface
            // even for the color-only checks with depth writes disabled.
            var target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixel = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var mesh = new Mesh();
            var command = new CommandBuffer();
            var count = 0;
            try
            {
                Vector4 Vector(JToken token) => new Vector4((float)token[0], (float)token[1],
                    token.Count() > 2 ? (float)token[2] : 0, token.Count() > 3 ? (float)token[3] : 0);
                var vertices = row["vertices"].ToArray();
                if (vertices.Length != 3) throw new InvalidDataException("Expected a captured triangle.");
                mesh.vertices = new Vector3[3];
                mesh.SetUVs(0, vertices.Select(v => Vector(v["clip"])).ToList());
                mesh.SetUVs(1, vertices.Select(v => new Vector4((float)v["uv"][0][0], 1 - (float)v["uv"][0][1],
                    (float)v["uv"][1][0], 1 - (float)v["uv"][1][1])).ToList());
                mesh.SetUVs(2, vertices.Select(v => new Vector2((float)v["uv"][2][0], 1 - (float)v["uv"][2][1])).ToList());
                mesh.SetUVs(3, vertices.Select(v => Vector(v["quaternion"])).ToList());
                mesh.SetUVs(4, vertices.Select(v => Vector(v["view"])).ToList());
                mesh.SetUVs(5, vertices.Select(v => Vector(v["color"])).ToList());
                // These vertices bypass the glTF importer's winding conversion.
                // Convert PICA's CCW front to Unity's CW front for captured
                // culling, just as the imported-geometry path does. The raw
                // capture and expected native visibility remain unchanged.
                mesh.triangles = row["captured_depth"] == null ? new[] { 0, 1, 2 } : new[] { 0, 2, 1 };
                var fragment = row["fragment"];
                var camera = Matrix4x4.identity;
                for (var r = 0; r < 3; r++) for (var c = 0; c < 4; c++) camera[r,c] = (float)fragment["camera"][r*4+c];
                LovePlusNativeLighting.SetCameraView(camera);
                // Unity clears vector-array bindings on shader replacement.
                // Select this shader BEFORE configuring/loading the material.
                if (material.shader != shader || material.GetVectorArray("_NativeTevOperations") == null)
                    throw new InvalidDataException("Configure the composed shader before binding its material arrays.");
                LovePlusCapturedOutputMergerValidation.RestorePreDepthState(material);
                var coordinates = Vector4.zero;
                foreach (var unit in row["texture_units"]) coordinates[(int)unit["unit"]] = (int)unit["coordinate_index"];
                material.SetVector("_CoordinateIndices", coordinates);
                material.SetVectorArray("_NativeTevConstants", fragment["constants"].Select(Vector).ToArray());
                material.SetVector("_NativeConstant0", Vector(fragment["constants"][0]));
                target.Create();
                foreach (var preset in fragment["preset_candidates"])
                {
                    LovePlusNativeLighting.ConfigureProgram(material, (int)fragment["program"], (int)preset);
                    for (var mode = 0; mode < 3; mode++)
                    {
                        material.SetFloat("_Output", mode);
                        command.Clear();
                        command.SetRenderTarget(target);
                        command.SetViewport(new Rect(0, 0, width, height));
                        command.ClearRenderTarget(false, true, new Color(-10, -10, -10, -10));
                        command.DrawMesh(mesh, Matrix4x4.identity, material);
                        Graphics.ExecuteCommandBuffer(command);
                        RenderTexture.active = target;
                        pixel.ReadPixels(new Rect((int)row["pixel"][0], (int)row["pixel"][1], 1, 1), 0, 0);
                        pixel.Apply();
                        var expected = Vector(mode == 0 ? fragment["primary"] : mode == 1 ? fragment["secondary"] : fragment["expected"][derivativeModel]);
                        var actual = pixel.GetPixel(0, 0);
                        if (!LovePlusNativeFragmentValidation.WithinTolerance(actual, expected, mode == 2 ? .0005f : .0002f))
                            throw new InvalidOperationException($"Composed draw differs: {row["model"]}/{row["slot"]}, draw={row["trigger_index"]}, preset={preset}, output={mode}: {actual.ToString("F7")} != {expected.ToString("F7")}");
                        count++;
                    }
                    depthCount += LovePlusCapturedDepthValidation.Run(material, mesh, row);
                    outputMergerCount += LovePlusCapturedOutputMergerValidation.Run(material, mesh, row, derivativeModel);
                }
                if (count == 0) throw new InvalidDataException("No captured light preset was checked.");
                return count;
            }
            finally
            {
                LovePlusNativeLighting.SetCameraView(previousView);
                RenderTexture.active = previousTarget;
                command.Release();
                target.Release();
                foreach (var value in new UnityEngine.Object[] { mesh, target, pixel }) UnityEngine.Object.DestroyImmediate(value);
            }
        }
    }
}
