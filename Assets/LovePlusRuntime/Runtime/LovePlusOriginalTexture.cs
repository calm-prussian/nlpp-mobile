using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LovePlus.Models
{
    /// <summary>Upload decoded original TEXI levels without regenerating their texels.</summary>
    public static class LovePlusOriginalTexture
    {
        public static int Replace(IReadOnlyList<(Material Material, string Property, Texture Texture)> bindings,
            string name, byte[][] levels, IList<Texture2D> ownedTextures)
        {
            if (bindings.Count == 0) return 0;
            // Unity stores sampler state on Texture. The source TEXI may be
            // shared by units with different TEXU states; never let whichever
            // material happens to enumerate first choose every unit's filter.
            foreach (var group in bindings.GroupBy(binding => (binding.Texture.filterMode,
                binding.Texture.wrapModeU, binding.Texture.wrapModeV, binding.Texture.anisoLevel)))
            {
                var texture = Create(name, levels, group.First().Texture);
                ownedTextures.Add(texture);
                foreach (var binding in group)
                {
                    binding.Material.SetTexture(binding.Property, texture);
                    LovePlusNativeMaterialState.RefreshReplacementSampler(binding.Material, binding.Property, texture);
                }
            }
            return bindings.Count;
        }

        public static Texture2D Create(string name, IReadOnlyList<byte[]> pngLevels, Texture samplingSource)
        {
            if (samplingSource == null) throw new ArgumentNullException(nameof(samplingSource));
            if (pngLevels == null || pngLevels.Count == 0) throw new InvalidDataException("Missing original texture levels");
            var decoded = new List<Texture2D>();
            Texture2D result = null;
            try
            {
                for (var index = 0; index < pngLevels.Count; index++)
                {
                    var level = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                    decoded.Add(level);
                    if (!level.LoadImage(pngLevels[index], false))
                        throw new InvalidDataException($"Invalid original PNG: {name}, mip={index}");
                    if (index > 0 && (level.width != Math.Max(1, decoded[index - 1].width / 2) ||
                        level.height != Math.Max(1, decoded[index - 1].height / 2)))
                        throw new InvalidDataException($"Discontinuous original mip chain: {name}, mip={index}");
                }
                result = new Texture2D(decoded[0].width, decoded[0].height, TextureFormat.RGBA32, decoded.Count, false)
                {
                    name = "Textures__" + LovePlusFashionTextureLibrary.NormalizeName(name),
                    filterMode = samplingSource.filterMode,
                    wrapModeU = samplingSource.wrapModeU,
                    wrapModeV = samplingSource.wrapModeV,
                    anisoLevel = samplingSource.anisoLevel
                };
                for (var index = 0; index < decoded.Count; index++) result.SetPixels32(decoded[index].GetPixels32(), index);
                result.Apply(false, false);
                return result;
            }
            catch
            {
                if (result != null) UnityEngine.Object.Destroy(result);
                throw;
            }
            finally
            {
                foreach (var level in decoded) UnityEngine.Object.Destroy(level);
            }
        }
    }
}
