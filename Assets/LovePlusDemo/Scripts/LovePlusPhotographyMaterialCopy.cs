using System;
using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Demo
{
    // The native program's arrays and sampler/lighting uniforms are populated
    // at runtime, outside ShaderLab Properties. Preserve that live program when
    // switching to the otherwise identical explicit-depth fragment variant.
    public static class LovePlusPhotographyMaterialCopy
    {
        private static readonly string[] Arrays =
        {
            "_NativeTevOperations", "_NativeTevRgbSources", "_NativeTevAlphaSources",
            "_NativeTevRgbOperands", "_NativeTevAlphaOperands", "_NativeTevConstants",
            "_NativeManmUvRows", "_NativeLightingLutParameters", "_NativeLightDiffuse",
            "_NativeLightAmbient", "_NativeLightSpecular0", "_NativeLightSpecular1", "_NativeLightDirection"
        };
        private static readonly string[] Vectors =
        {
            "_NativeTevBuffer", "_NativeSampler0", "_NativeSampler1", "_NativeSampler2",
            "_NativeTextureSize0", "_NativeTextureSize1", "_NativeTextureSize2",
            "_NativeManmUvEnabled", "_NativeLightingAmbient", "_NativeLightingFlags"
        };
        private static readonly string[] Scalars =
        {
            "_NativeSamplerBias0", "_NativeSamplerBias1", "_NativeSamplerBias2"
        };

        private static readonly int[] ArrayIds = BuildIds(Arrays);
        private static readonly int[] VectorIds = BuildIds(Vectors);
        private static readonly int[] ScalarIds = BuildIds(Scalars);
        private static readonly int SamplerCountId = Shader.PropertyToID("_NativeSamplerCount");

        [ThreadStatic]
        private static List<Vector4> scratchArrayValues;

        private static int[] BuildIds(string[] names)
        {
            var ids = new int[names.Length];
            for (var i = 0; i < names.Length; i++) ids[i] = Shader.PropertyToID(names[i]);
            return ids;
        }

        public static Material Clone(Material source, Shader variant)
        {
            if (source == null || variant == null) throw new ArgumentNullException();
            var result = new Material(source);
            Copy(source, result, variant);
            return result;
        }
        public static void Copy(Material source, Material result, Shader variant)
        {
            if (source == null || result == null || variant == null) throw new ArgumentNullException();
            result.CopyPropertiesFromMaterial(source);
            if (result.shader != variant) result.shader = variant;
            var scratch = scratchArrayValues ?? (scratchArrayValues = new List<Vector4>(16));
            for (var i = 0; i < ArrayIds.Length; i++)
            {
                var id = ArrayIds[i];
                scratch.Clear();
                source.GetVectorArray(id, scratch);
                if (scratch.Count != 0) result.SetVectorArray(id, scratch);
            }
            for (var i = 0; i < VectorIds.Length; i++)
            {
                var id = VectorIds[i];
                result.SetVector(id, source.HasVector(id) ? source.GetVector(id) : Vector4.zero);
            }
            for (var i = 0; i < ScalarIds.Length; i++)
            {
                var id = ScalarIds[i];
                result.SetFloat(id, source.HasFloat(id) ? source.GetFloat(id) : 0f);
            }
            result.SetInt(SamplerCountId, source.HasInt(SamplerCountId) ? source.GetInt(SamplerCountId) : 0);
            // Bone rows and _NativeVertexPath are renderer-owned PropertyBlock
            // state. DrawRenderer keeps that block; never replace it here.
        }
    }
}
