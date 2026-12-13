using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Models
{
    public static partial class LovePlusNativeMaterialState
    {
        private sealed class RenderStateData
        {
            public NativeRenderState[] states;
            public Dictionary<string, int[]> models;
        }

        private sealed class NativeRenderState
        {
            public string stat;
            public Dictionary<int, uint> registers;
        }

        // PICA comparison/factor encodings are not Unity enum values.
        private static readonly CompareFunction[] CompareFunctions = {
            CompareFunction.Never, CompareFunction.Always, CompareFunction.Equal,
            CompareFunction.NotEqual, CompareFunction.Less, CompareFunction.LessEqual,
            CompareFunction.Greater, CompareFunction.GreaterEqual };
        private static readonly BlendMode[] BlendFactors = {
            BlendMode.Zero, BlendMode.One, BlendMode.SrcColor, BlendMode.OneMinusSrcColor,
            BlendMode.DstColor, BlendMode.OneMinusDstColor, BlendMode.SrcAlpha,
            BlendMode.OneMinusSrcAlpha, BlendMode.DstAlpha, BlendMode.OneMinusDstAlpha };

        public static void ConfigureRenderState(Material material, string modelId, int slot)
        {
            var database = Database.render_states;
            if (database == null || !database.models.TryGetValue(modelId, out var slots) ||
                slot < 0 || slot >= slots.Length)
                throw new InvalidDataException($"Missing native STAT: {modelId}/{slot}");
            ApplyRenderRegisters(material, database.states[slots[slot]].registers);
        }

        public static void ApplyRenderRegisters(Material material, IReadOnlyDictionary<int, uint> registers)
        {
            if (!material.HasProperty("_NativeAlphaTest"))
                throw new InvalidDataException("Shader cannot represent native STAT: " + material.shader.name);
            uint Read(int address) => registers.TryGetValue(address, out var value) ? value : 0;
            var alpha = Read(0x104);
            var depth = Read(0x107);
            var blend = Read(0x101);
            var stencil = Read(0x105);
            var stencilOps = Read(0x106);
            // PICA framebuffer gates are independent of the material write masks.
            // Any nonzero gate enables writes; these are not per-channel bitmasks.
            var colorWriteAllowed = (Read(0x113) & 15) != 0;
            var depthStencilWriteAllowed = (Read(0x115) & 3) != 0;
            var depthWrite = depthStencilWriteAllowed && (depth & 0x1000) != 0;
            if ((Read(0x100) & 0x100) == 0)
                throw new InvalidDataException("PICA logic operations require a separate render path.");
            material.SetFloat("_NativeAlphaTest", (alpha & 1) != 0 ? 1 : 0);
            material.SetFloat("_NativeAlphaFunction", (alpha >> 4) & 7);
            material.SetFloat("_NativeAlphaReference", (alpha >> 8) & 255);
            // PICA keeps CCW faces (2). The GLTF importer changes handedness
            // AND reverses indices, preserving those front faces in Unity.
            var cull = Read(0x40) & 3;
            if (cull > 2) throw new InvalidDataException("Invalid PICA face culling.");
            material.SetFloat("_NativeCull", cull == 0 ? (int)CullMode.Off :
                cull == 2 ? (int)CullMode.Back : (int)CullMode.Front);
            material.SetFloat("_NativeZTest", (int)((depth & 1) == 0 ? CompareFunction.Always : CompareFunctions[(depth >> 4) & 7]));
            material.SetFloat("_NativeZWrite", depthWrite ? 1 : 0);
            material.SetFloat("_NativeColorMask", colorWriteAllowed ? ((depth >> 8) & 1) * 8 +
                ((depth >> 9) & 1) * 4 + ((depth >> 10) & 1) * 2 + ((depth >> 11) & 1) : 0);
            string[] properties = { "_NativeSrcBlend", "_NativeDstBlend", "_NativeSrcBlendAlpha", "_NativeDstBlendAlpha" };
            for (var i = 0; i < properties.Length; i++)
            {
                var factor = (blend >> (16 + 4 * i)) & 15;
                if (factor >= BlendFactors.Length && factor != 14)
                    throw new InvalidDataException("Unsupported PICA constant blend factor: " + factor);
                material.SetFloat(properties[i], (int)(factor == 14 ? BlendMode.SrcAlphaSaturate : BlendFactors[factor]));
            }
            if ((blend & 7) > 4 || ((blend >> 8) & 7) > 4)
                throw new InvalidDataException("Invalid PICA blend equation.");
            material.SetFloat("_NativeBlendOp", blend & 7);
            material.SetFloat("_NativeBlendOpAlpha", (blend >> 8) & 7);
            material.SetFloat("_NativeStencilCompare", (int)((stencil & 1) == 0 ? CompareFunction.Always : CompareFunctions[(stencil >> 4) & 7]));
            material.SetFloat("_NativeStencilReadMask", (stencil >> 24) & 255);
            material.SetFloat("_NativeStencilWriteMask", (stencil & 1) == 0 || !depthStencilWriteAllowed ? 0 : (stencil >> 8) & 255);
            material.SetFloat("_NativeStencilRef", (stencil >> 16) & 255);
            material.SetFloat("_NativeStencilFail", stencilOps & 7);
            material.SetFloat("_NativeStencilZFail", (stencilOps >> 4) & 7);
            material.SetFloat("_NativeStencilPass", (stencilOps >> 8) & 7);
            material.renderQueue = (depth & 0x1000) == 0 ? (int)RenderQueue.Transparent :
                (alpha & 1) != 0 ? (int)RenderQueue.AlphaTest : (int)RenderQueue.Geometry;
        }
    }
}
