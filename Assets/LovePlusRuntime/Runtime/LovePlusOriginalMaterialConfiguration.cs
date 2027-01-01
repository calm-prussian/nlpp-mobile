using System;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Models
{
    /// <summary>
    /// Shared original 3DS character material setup helpers consumed by both
    /// runtime model loaders and demo presentation bootstrap.
    /// </summary>
    public static class LovePlusOriginalMaterialConfiguration
    {
        public static bool IsOriginalFaceOverlayTextureName(string textureName)
        {
            var normalized = LovePlusFashionTextureLibrary.NormalizeName(textureName);
            if (string.IsNullOrEmpty(normalized))
            {
                return false;
            }
            foreach (var prefix in new[] { 'm', 'n', 'r' })
            {
                if (string.Equals(
                        normalized,
                        $"{prefix}_face_col",
                        StringComparison.Ordinal) ||
                    string.Equals(
                        normalized,
                        $"{prefix}_face_col_2",
                        StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return false;
        }

        public static void ConfigureOriginalFaceOverlayMaterial(
            Material material,
            Texture maskTexture,
            Texture detailTexture,
            char characterPrefix,
            bool requireOriginalTextureArchive = false)
        {
            if (material == null)
            {
                throw new ArgumentNullException(nameof(material));
            }
            if (maskTexture == null)
            {
                throw new ArgumentNullException(nameof(maskTexture));
            }
            if (detailTexture == null && !requireOriginalTextureArchive)
            {
                throw new ArgumentNullException(nameof(detailTexture));
            }
            if (characterPrefix != 'm' &&
                characterPrefix != 'n' &&
                characterPrefix != 'r')
            {
                throw new ArgumentOutOfRangeException(
                    nameof(characterPrefix),
                    characterPrefix,
                    "Original face character prefix must be m, n, or r.");
            }

            material.mainTexture = maskTexture;
            material.color = Color.white;
            if (detailTexture != null)
            {
                material.SetTexture("_FaceDetailTex", detailTexture);
            }
            if (requireOriginalTextureArchive)
            {
                LovePlusNativeMaterialState.RequireOriginalTextureArchive(material);
            }
            LovePlusNativeMaterialState.ConfigureTextureProgram(material, maskTexture);
            material.SetColor("_FaceConstant1", Color.black);
            material.SetColor("_FaceFragmentPrimary", Color.white);
            material.SetColor("_FaceFragmentSecondary", Color.clear);
        }

        public static void ConfigureOriginalBaseMaterial(
            Material material,
            string sourceMaterialName,
            Texture originalTexture)
        {
            if (material == null)
            {
                throw new ArgumentNullException(nameof(material));
            }
            if (originalTexture == null)
            {
                throw new ArgumentNullException(nameof(originalTexture));
            }

            material.mainTexture = originalTexture;
            material.color = Color.white;
            material.SetFloat("_Cutoff", 0.02f);
            // The neutral preview preserves source texture colour. Native
            // fragment lighting is scene state, not a character-name tint.
            // In r_01_001 the bare arm and r_hand have identical SMAT
            // MATC/STAT/COMB payloads; assigning different fragment inputs
            // from a guessed material index creates a visible wrist seam.
            material.SetColor("_FragmentPrimary", Color.white);
            material.SetColor("_FragmentSecondary", Color.clear);
        }

        public static char OriginalCharacterPrefix(string characterId)
        {
            if (string.IsNullOrWhiteSpace(characterId))
            {
                throw new ArgumentException(
                    "Original character id is required.",
                    nameof(characterId));
            }
            switch (characterId)
            {
                case "manaka":
                    return 'm';
                case "nene":
                    return 'n';
                case "rinko":
                    return 'r';
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(characterId),
                        characterId,
                        "Original character id must be manaka, nene, or rinko.");
            }
        }

        public static bool IsOriginalHairBaseTextureName(string textureName) =>
            !string.IsNullOrEmpty(textureName) &&
            (textureName.EndsWith("_ha1", StringComparison.Ordinal) ||
             string.Equals(
                 textureName,
                 "Textures__r_backhead",
                 StringComparison.Ordinal) ||
             string.Equals(
                 textureName,
                 "Textures__nene_hairA4_alb",
                 StringComparison.Ordinal));

        public static void ConfigureOriginalHairMaterial(
            Material material,
            Texture originalTexture) =>
            ConfigureOriginalHairMaterial(material, originalTexture, false);

        public static void ConfigureOriginalHairMaterial(
            Material material,
            Texture originalTexture,
            bool requireOriginalTextureArchive)
        {
            if (material == null)
            {
                throw new ArgumentNullException(nameof(material));
            }
            if (originalTexture == null ||
                !IsOriginalHairBaseTextureName(originalTexture.name))
            {
                throw new ArgumentException(
                    "Original hair material requires an _ha1 base texture.",
                    nameof(originalTexture));
            }

            var specular = requireOriginalTextureArchive
                ? null
                : LoadOriginalHairSpecularLayer(originalTexture.name);
            if (requireOriginalTextureArchive)
            {
                LovePlusNativeMaterialState.RequireOriginalTextureArchive(material);
            }
            else if (specular == null)
            {
                Debug.LogError(
                    $"LOVEPLUS_HAIR_LAYER_MISSING: " +
                    $"texture={originalTexture.name}");
            }
            originalTexture.filterMode = FilterMode.Point;
            originalTexture.wrapMode = TextureWrapMode.Repeat;
            if (specular != null)
            {
                specular.filterMode = FilterMode.Point;
                specular.wrapMode = TextureWrapMode.Repeat;
            }
            material.mainTexture = originalTexture;
            material.SetTexture("_HairSpecTex", specular);
            var hairColor = DefaultOriginalHairColor(
                OriginalCharacterTexturePrefix(originalTexture));
            material.SetColor("_HairColor", hairColor);
            LovePlusNativeMaterialState.ConfigureTextureProgram(material, originalTexture);
            material.SetColor("_HairFragmentPrimary", Color.white);
            material.SetColor("_HairFragmentSecondary", Color.clear);
            material.SetFloat("_HairCameraOffset", 0);
            material.SetFloat("_Cutoff", 0.02f);
        }

        public static char OriginalCharacterTexturePrefix(Texture texture)
        {
            if (texture == null)
            {
                return '\0';
            }
            foreach (var prefix in new[] { 'm', 'n', 'r' })
            {
                if (texture.name.StartsWith(
                        $"Textures__{prefix}_", StringComparison.Ordinal))
                {
                    return prefix;
                }
                if (texture.name.StartsWith(
                        $"{prefix}_", StringComparison.Ordinal))
                {
                    return prefix;
                }
            }
            if (string.Equals(
                    texture.name,
                    "Textures__nene_hairA4_alb",
                    StringComparison.Ordinal))
            {
                return 'n';
            }
            return '\0';
        }

        public static Color DefaultOriginalHairColor(char prefix)
        {
            switch (prefix)
            {
                case 'm':
                    return new Color32(38, 38, 41, 255);
                case 'n':
                    return new Color32(76, 51, 43, 255);
                case 'r':
                    return new Color32(38, 38, 51, 255);
                default:
                    return Color.black;
            }
        }

        public static Texture2D LoadOriginalHairSpecularLayer(
            string baseTextureName)
        {
            if (string.IsNullOrEmpty(baseTextureName) ||
                !IsOriginalHairBaseTextureName(baseTextureName))
            {
                return null;
            }
            string specularName;
            if (string.Equals(
                    baseTextureName,
                    "Textures__nene_hairA4_alb",
                    StringComparison.Ordinal))
            {
                specularName = "Textures__nene_hairA_sp";
            }
            else if (string.Equals(
                         baseTextureName,
                         "Textures__r_backhead",
                         StringComparison.Ordinal))
            {
                specularName = "Textures__r_backhead_spe";
            }
            else
            {
                specularName =
                    baseTextureName.Substring(
                        0,
                        baseTextureName.Length - 4) + "_spe";
            }
            return LovePlusResources.Load<Texture2D>(
                $"LovePlusDemo/Characters/MaterialLayers/{specularName}");
        }
    }
}
