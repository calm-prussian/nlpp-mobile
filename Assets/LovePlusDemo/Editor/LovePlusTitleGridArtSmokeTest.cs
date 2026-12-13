using System;
using System.IO;
using System.Security.Cryptography;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusTitleGridArtSmokeTest /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 13;
        public void OnPreprocessBuild(BuildReport report) => Validate();

        public static void RunFromCommandLine()
        {
            try
            {
                Validate();
                LovePlusTitleFullscreenSmokeTest.RunGeometry();
                Debug.Log("LOVEPLUS_TITLE_GRID_ART_OK: eight original bindings, native fallback, original logical sizes and white band seam coverage");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError("LOVEPLUS_TITLE_GRID_ART_FAILED: " + exception);
                EditorApplication.Exit(1);
            }
        }

        public static void Validate()
        {
            const string root = "unity-assets/bootstrap/LovePlusDemo/UI/TitleGridRedraw/";
            var catalog = JObject.Parse(File.ReadAllText(root + "catalog.json"));
            if ((string)catalog["schema"] != "loveplus-title-grid-redraw-v1" ||
                (int)catalog["scale"] != 8 || ((JArray)catalog["sources"]).Count != 8)
                throw new BuildFailedException("Rebuild the exact Title grid with tools.LovePlusTitleGridArt.");
            using var hash = SHA256.Create();
            foreach (var output in catalog["outputs"])
            {
                var file = (string)output["file"];
                var digest = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(root + file))).Replace("-", "").ToLowerInvariant();
                if (digest != (string)output["sha256"])
                    throw new BuildFailedException("Title grid pixels differ from the generated catalog: " + file);
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/LovePlusDemo/UI/TitleGridRedraw/" + file);
                if (texture == null || texture.width != (int)output["width"] || texture.height != (int)output["height"] ||
                    texture.filterMode != FilterMode.Bilinear || texture.wrapMode != TextureWrapMode.Clamp ||
                    texture.format != TextureFormat.RGBA32)
                    throw new BuildFailedException("Title grid import shrank the drawing or changed sampling: " + file);
            }
            var previous = LovePlusHighDefinitionUi.Enabled;
            try
            {
                foreach (var source in catalog["sources"])
                {
                    var logical = (string)source["resource"];
                    var sprite = LovePlusResources.Load<Sprite>(logical);
                    if (sprite == null) throw new BuildFailedException("Missing original Title grid: " + logical);
                    var texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/LovePlusDemo/UI/TitleGridRedraw/" + (string)source["drawing"] + ".png");
                    LovePlusTitleGridArt.Register(sprite, logical);
                    LovePlusHighDefinitionUi.SetEnabled(true);
                    var resolved = LovePlusHighDefinitionUi.Resolve(sprite.texture);
                    if (resolved?.Texture != texture || sprite.rect.width != (int)source["width"] ||
                        sprite.rect.height != (int)source["height"] ||
                        LovePlusHighDefinitionUi.MapUv(Vector2.zero, resolved) != Vector2.zero ||
                        LovePlusHighDefinitionUi.MapUv(Vector2.one, resolved) != Vector2.one)
                        throw new BuildFailedException("Title grid changed its original logical size or full UV: " + logical);
                    LovePlusHighDefinitionUi.SetEnabled(false);
                    if (LovePlusHighDefinitionUi.Resolve(sprite.texture) != null)
                        throw new BuildFailedException("Title grid native comparison no longer works.");
                }
            }
            finally { LovePlusHighDefinitionUi.SetEnabled(previous); }
        }
    }
}
