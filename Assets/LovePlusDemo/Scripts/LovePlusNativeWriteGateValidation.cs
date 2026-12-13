using System;
using System.Collections.Generic;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Demo
{
    // PICA framebuffer write gates are independent of per-channel / per-test masks.
    // Reference: pinned Azahar sw_rasterizer.cpp DoDepthStencilTest / DrawTriangle.
    public static class LovePlusNativeWriteGateValidation
    {
        public static int Run()
        {
            var count = 0;
            foreach (var shader in new[] { "LovePlus/Character Unlit Cutout", "LovePlus/Character Unlit Hair",
                "LovePlus/Character Unlit Face Overlay", "LovePlus/Character Unlit Eye" })
            foreach (var colorGate in new uint[] { 0, 1, 15 })
            foreach (var depthGate in new uint[] { 0, 1, 2, 3 })
            foreach (var stencil in new[] { false, true })
            {
                Check(shader, colorGate, depthGate, stencil);
                count++;
            }
            Debug.Log("LOVEPLUS_NATIVE_WRITE_GATE_GPU_OK: " + count);
            return count;
        }

        private static Dictionary<int, uint> Registers(uint colorGate, uint depthGate, bool stencil)
        {
            return new Dictionary<int, uint>
            {
                [0x40] = 0, [0x100] = 0x100, [0x101] = 0x01010000, [0x104] = 0,
                [0x105] = stencil ? 0xff01ff11u : 0, [0x106] = stencil ? 0x200u : 0,
                // Depth test disabled, but depth writes must still obey both write controls.
                [0x107] = stencil ? 0xf10u : 0x1f10u,
                [0x113] = colorGate, [0x115] = depthGate
            };
        }

        private static void Check(string shader, uint colorGate, uint depthGate, bool stencil)
        {
            var objects = new List<UnityEngine.Object>();
            var previous = RenderTexture.active;
            var target = new RenderTexture(4, 4, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            objects.Add(target);
            var cameraObject = new GameObject("Native write gate camera");
            objects.Add(cameraObject);
            var camera = cameraObject.AddComponent<Camera>();
            try
            {
                Material Layer(Color color, float z, int order, Dictionary<int, uint> registers)
                {
                    var source = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
                    objects.Add(source);
                    source.SetPixel(0, 0, color);
                    source.Apply();
                    var material = new Material(Shader.Find(shader));
                    objects.Add(material);
                    material.mainTexture = source;
                    if (material.HasProperty("_HairColor")) material.SetColor("_HairColor", Color.white);
                    if (material.HasProperty("_FaceDetailTex")) material.SetTexture("_FaceDetailTex", source);
                    if (material.HasProperty("_FaceConstant1")) material.SetColor("_FaceConstant1", Color.white);
                    LovePlusNativeMaterialState.ApplyRenderRegisters(material, registers);
                    var unchangedQueue = (registers[0x107] & 0x1000) == 0 ? 3000 : 2000;
                    if (material.renderQueue != unchangedQueue)
                        throw new InvalidOperationException("Write gate conversion changed the existing queue policy.");
                    // Isolate output-merger semantics, not the game's unresolved global sorting.
                    material.renderQueue = order;
                    // CreatePrimitive also requests MeshCollider, which is correctly
                    // stripped from this player. The render probe needs no collider.
                    var mesh = new Mesh
                    {
                        vertices = new[] { new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0),
                            new Vector3(.5f, .5f, 0), new Vector3(-.5f, .5f, 0) },
                        uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up },
                        triangles = new[] { 0, 2, 1, 0, 3, 2 }
                    };
                    mesh.RecalculateNormals();
                    mesh.RecalculateBounds();
                    objects.Add(mesh);
                    var quad = new GameObject("Native write gate layer");
                    objects.Add(quad);
                    quad.layer = 31;
                    quad.transform.position = new Vector3(0, 0, z);
                    quad.AddComponent<MeshFilter>().sharedMesh = mesh;
                    quad.AddComponent<MeshRenderer>().sharedMaterial = material;
                    return material;
                }
                Layer(Color.red, 0, 3000, Registers(colorGate, depthGate, stencil));
                var second = Registers(15, 0, false);
                second[0x107] = stencil ? 0xf10u : 0xf51u; // Always / LessEqual, no depth writes.
                if (stencil)
                    second[0x105] = 0xff010021; // Equal reference 1, input mask 255, writes off.
                Layer(Color.blue, 1, 3001, second);
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.green;
                camera.orthographic = true;
                camera.orthographicSize = .5f;
                camera.transform.position = new Vector3(0, 0, -2);
                camera.targetTexture = target;
                camera.Render();
                var pixels = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
                objects.Add(pixels);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 4, 4), 0, 0);
                pixels.Apply();
                var actual = pixels.GetPixel(2, 2);
                var secondPasses = stencil ? depthGate != 0 : depthGate == 0;
                var expected = secondPasses ? Color.blue : colorGate != 0 ? Color.red : Color.green;
                for (var channel = 0; channel < 4; channel++)
                    if (Mathf.Abs(actual[channel] - expected[channel]) > .006f)
                        throw new InvalidOperationException($"Native write gates {shader} color={colorGate} depth={depthGate} stencil={stencil}: {actual} != {expected}");
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                for (var index = objects.Count - 1; index >= 0; index--)
                    UnityEngine.Object.DestroyImmediate(objects[index]);
            }
        }
    }
}
