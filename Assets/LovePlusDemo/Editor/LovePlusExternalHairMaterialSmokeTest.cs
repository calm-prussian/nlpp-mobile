using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using LovePlus.Content;
using LovePlus.Models;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    // No -quit: awaits the same archive/decode/bind pipeline as external models.
    public static class LovePlusExternalHairMaterialSmokeTest
    {
        public static async void RunFromCommandLine()
        {
            var root = new GameObject("Original external hair textures");
            var owned = new List<Texture2D>();
            Material material = null;
            Texture2D imported = null;
            var passed = false;
            try
            {
                root.SetActive(false);
                var shader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlitHair");
                if (shader == null) throw new InvalidOperationException("Original hair shader is missing.");
                material = new Material(shader) { name = "material_0 [external hair proof]" };
                // The GLB's temporary base is intentionally insufficient. The
                // source archive must replace it with both real original TEXUs.
                imported = new Texture2D(2, 2) { name = "Textures__m_00_010_ha1" };
                LovePlusDemoBootstrap.ConfigureOriginalHairMaterial(material, imported, true);
                root.AddComponent<MeshRenderer>().sharedMaterial = material;
                ExpectRejected(root, "A missing native material identity was accepted.");
                LovePlusNativeMaterialState.ConfigureComplexProgram(material, "Package_00249/m_00_010", 0);
                ExpectRejected(root, "Unloaded original hair textures were accepted.");
                await LovePlusNativeMaterialState.LoadComplexTexturesAsync(root, owned, CancellationToken.None,
                    new LovePlusFashionTextureLibrary(LovePlusExternalContentRoot.DefaultPath));
                LovePlusNativeMaterialState.ValidateOriginalTextureArchive(root);
                var diffuse = material.GetTexture("_NativeTex0") as Texture2D;
                var specular = material.GetTexture("_NativeTex1") as Texture2D;
                if (diffuse == null || diffuse == imported || diffuse.name != "Textures__m_00_010_ha1" ||
                    specular == null || specular.name != "Textures__m_00_010_spe" || specular.mipmapCount != 2 ||
                    material.GetInt("_NativeSamplerCount") != 2)
                    throw new InvalidOperationException("Original full hair texture/mip chain was not bound.");
                material.SetTexture("_NativeTex1", null);
                ExpectRejected(root, "A missing specular TEXU was accepted.");
                material.SetTexture("_NativeTex1", imported);
                ExpectRejected(root, "A GLB placeholder was accepted for the original specular TEXU.");
                material.SetTexture("_NativeTex1", specular);
                LovePlusNativeMaterialState.ValidateOriginalTextureArchive(root);
                passed = true;
                Debug.Log("LOVEPLUS_EXTERNAL_HAIR_MATERIAL_OK: original Package_00249/m_00_010 ha1+spe+mips from hash-checked archive; missing identity/TEXU/placeholder rejected");
            }
            catch (Exception error) { Debug.LogException(error); }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                if (material != null) UnityEngine.Object.DestroyImmediate(material);
                if (imported != null) UnityEngine.Object.DestroyImmediate(imported);
                foreach (var texture in owned) UnityEngine.Object.DestroyImmediate(texture);
                EditorApplication.Exit(passed ? 0 : 1);
            }
        }

        private static void ExpectRejected(GameObject root, string message)
        {
            try { LovePlusNativeMaterialState.ValidateOriginalTextureArchive(root); }
            catch (InvalidDataException) { return; }
            throw new InvalidOperationException(message);
        }
    }
}
