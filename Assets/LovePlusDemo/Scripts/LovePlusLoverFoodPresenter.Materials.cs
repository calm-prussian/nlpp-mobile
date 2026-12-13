using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusLoverFoodPresenter
    {
        // i_food_195_00 omits its own DUMP LUT 3 and inherits the active dish pass Fresnel table (program 49 / i_food_193_00).
        private static readonly Dictionary<int, int> DishPassInheritedLut3 = new Dictionary<int, int> { { 3, 49 } };

        // Texture replacement changes bindings on these same material instances.
        // Food was not included in the general character/background STAT database.
        public static void ConfigureMaterialStates(uint resource, IEnumerable<Renderer> renderers)
        {
            var seen = new HashSet<Material>();
            var slots = new HashSet<int>();
            var modelPath = LovePlusFoodMaterialRenderStates.GetModelPath(resource);
            foreach (var renderer in renderers)
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null) throw new InvalidDataException("Food renderer has no material.");
                if (!seen.Add(material)) continue;
                var match = Regex.Match(material.name, @"(?:^|::)material_(\d+)");
                if (!match.Success) throw new InvalidDataException("Food material has no source slot: " + material.name);
                var slot = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                LovePlusNativeMaterialState.ApplyRenderRegisters(material,
                    LovePlusFoodMaterialRenderStates.Get(resource, slot));
                var program = LovePlusFoodMaterialRenderStates.GetProgram(resource, slot);
                ConfigureFoodTevProgram(material, program);
                if (material.HasProperty("_NativeLighting"))
                {
                    if (LovePlusNativeLighting.HasIndependentLookupTables(modelPath, slot))
                        LovePlusNativeLighting.Configure(material, modelPath, slot);
                    else
                        LovePlusNativeLighting.ConfigureWithInheritedTables(material, modelPath, slot, DishPassInheritedLut3);
                }
                BindFoodTextureSampler(material, program);
                slots.Add(slot);
                // Existing scene9 adapter groups food with the character after
                // its depth clear. This is not a PICA submission-order claim.
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            if (slots.Count == 0) throw new InvalidDataException("Food model has no rendered source material.");
        }

        public static void RefreshMaterialTextureSamplers(uint resource, IEnumerable<Renderer> renderers)
        {
            var seen = new HashSet<Material>();
            foreach (var renderer in renderers)
            foreach (var material in renderer.sharedMaterials)
            {
                if (material == null || !seen.Add(material)) continue;
                var match = Regex.Match(material.name, @"(?:^|::)material_(\d+)");
                if (!match.Success) continue;
                var slot = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                BindFoodTextureSampler(material, LovePlusFoodMaterialRenderStates.GetProgram(resource, slot));
            }
        }

        private static Vector4 NativeFoodColor(int[] bytes) =>
            new Vector4(bytes[0], bytes[1], bytes[2], bytes[3]) / 255f;

        private static int FoodTevScale(int raw) => raw < 3 ? 1 << raw : 1;

        private static void ConfigureFoodTevProgram(Material material,
            LovePlusFoodMaterialRenderStates.FoodMaterialProgram program)
        {
            if (!material.HasProperty("_NativeTevCount")) return;
            var operations = new Vector4[6];
            var rgbSources = new Vector4[6];
            var alphaSources = new Vector4[6];
            var rgbOperands = new Vector4[6];
            var alphaOperands = new Vector4[6];
            for (var index = 0; index < program.Stages.Length; index++)
            {
                var row = program.Stages[index];
                operations[index] = new Vector4(row[0], row[9], FoodTevScale(row[1]), FoodTevScale(row[10]));
                rgbSources[index] = new Vector4(row[3], row[4], row[5], row[18]);
                alphaSources[index] = new Vector4(row[12], row[13], row[14], row[18]);
                rgbOperands[index] = new Vector4(row[6], row[7], row[8], row[2]);
                alphaOperands[index] = new Vector4(row[15], row[16], row[17], row[11]);
            }
            material.SetInt("_NativeTevCount", program.Stages.Length);
            material.SetVectorArray("_NativeTevOperations", operations);
            material.SetVectorArray("_NativeTevRgbSources", rgbSources);
            material.SetVectorArray("_NativeTevAlphaSources", alphaSources);
            material.SetVectorArray("_NativeTevRgbOperands", rgbOperands);
            material.SetVectorArray("_NativeTevAlphaOperands", alphaOperands);
            material.SetVectorArray("_NativeTevConstants", program.Constants.Select(NativeFoodColor).ToArray());
            material.SetColor("_NativeConstant0", NativeFoodColor(program.Constants[0]));
            material.SetVector("_NativeTevBuffer", NativeFoodColor(program.Buffer));
        }

        private static void BindFoodTextureSampler(Material material,
            LovePlusFoodMaterialRenderStates.FoodMaterialProgram program)
        {
            var texture = material.mainTexture;
            if (texture == null) return;
            texture.wrapModeU = LovePlusNativeMaterialState.ToUnityWrapMode(program.WrapU);
            texture.wrapModeV = LovePlusNativeMaterialState.ToUnityWrapMode(program.WrapV);
            if (!material.HasProperty("_NativeTex0")) return;
            material.SetTexture("_NativeTex0", texture);
            var mipCount = texture is Texture2D tex2d ? tex2d.mipmapCount : 1;
            var minimum = mipCount <= 1
                ? (program.MinFilter == 3 ? 3 : 0)
                : new[] { 2, 1, 2, 5, 1, 2 }[Math.Min((int)program.MinFilter, 5)];
            material.SetVector("_NativeSampler0", new Vector4(
                minimum,
                program.MagFilter,
                mipCount <= 1 ? 0 : program.MinLodRaw & 15,
                Math.Max(0, mipCount - 1)));
            material.SetFloat("_NativeSamplerBias0", mipCount <= 1 ? 0f :
                Math.Min(program.LodBiasRaw, 15f + 255f / 256f));
            material.SetVector("_NativeTextureSize0", new Vector4(texture.width, texture.height, 0, 0));
            material.SetInt("_NativeSamplerCount", 1);
        }
    }
}
