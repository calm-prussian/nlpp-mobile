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
    public sealed class LovePlusTitleOrnamentArtSmokeTest /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 14;
        public void OnPreprocessBuild(BuildReport report) => Validate();

        public static void RunFromCommandLine()
        {
            try
            {
                Validate();
                Debug.Log("LOVEPLUS_TITLE_ORNAMENT_ART_OK: 48 drawings, 55 original identities, CLTP frames, formats, native UV and fallback");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogError("LOVEPLUS_TITLE_ORNAMENT_ART_FAILED: " + exception);
                EditorApplication.Exit(1);
            }
        }

        public static void Validate()
        {
            const string root = "unity-assets/bootstrap/LovePlusDemo/UI/TitleOrnamentRedraw/";
            var catalog = JObject.Parse(File.ReadAllText(root + "catalog.json"));
            if ((string)catalog["schema"] != "loveplus-title-ornament-redraw-v1" ||
                (int)catalog["scale"] != 8 || ((JArray)catalog["sources"]).Count != 55 ||
                ((JArray)catalog["outputs"]).Count != 48)
                throw new BuildFailedException("Rebuild Title ornaments with tools.LovePlusTitleOrnamentArt.");
            using var hash = SHA256.Create();
            string Digest(string file) => BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(file))).Replace("-", "").ToLowerInvariant();
            if (Digest(LovePlusBuildPreflightAudit.ResolveUnityAssetPath((string)catalog["pack"])) != (string)catalog["packSha256"])
                throw new BuildFailedException("Title ornament coverage is stale relative to the production animation pack.");
            foreach (var output in catalog["outputs"])
            {
                var file = (string)output["file"];
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/LovePlusDemo/UI/TitleOrnamentRedraw/" + file);
                var isAlpha8 = (string)output["format"] == "Alpha8";
                var formatValid = texture != null && (isAlpha8
                    ? texture.format == TextureFormat.Alpha8
                    : LovePlusBuildPreflightAudit.IsApprovedUiTextureFormat(texture.format));
                if (Digest(root + file) != (string)output["sha256"] || texture == null ||
                    !LovePlusBuildPreflightAudit.MatchesApprovedDimensions(texture, (int)output["width"], (int)output["height"], 1024) ||
                    !formatValid || texture.filterMode != FilterMode.Bilinear || texture.wrapMode != TextureWrapMode.Clamp)
                    throw new BuildFailedException("Title ornament import/pixels changed: " + file);
            }
            var previous = LovePlusHighDefinitionUi.Enabled;
            try
            {
                foreach (var source in catalog["sources"])
                {
                    var logical = (string)source["resource"];
                    if (Digest(LovePlusBuildPreflightAudit.ResolveUnityAssetPath((string)source["source"])) != (string)source["sourceSha256"])
                        throw new BuildFailedException("Original Title source changed: " + logical);
                    var sprite = LovePlusResources.Load<Sprite>(logical);
                    var texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/LovePlusDemo/UI/TitleOrnamentRedraw/" + (string)source["drawing"] + ".png");
                    LovePlusTitleOrnamentArt.Register(sprite, logical);
                    LovePlusHighDefinitionUi.SetEnabled(true);
                    var resolved = LovePlusHighDefinitionUi.Resolve(sprite?.texture);
                    if (sprite == null || resolved?.Texture != texture || sprite.rect.width != (int)source["width"] ||
                        sprite.rect.height != (int)source["height"] ||
                        LovePlusHighDefinitionUi.MapUv(Vector2.zero, resolved) != Vector2.zero ||
                        LovePlusHighDefinitionUi.MapUv(Vector2.one, resolved) != Vector2.one)
                        throw new BuildFailedException("Title ornament lost original size or full UV: " + logical);
                    LovePlusHighDefinitionUi.SetEnabled(false);
                    if (LovePlusHighDefinitionUi.Resolve(sprite.texture) != null)
                        throw new BuildFailedException("Title ornament native fallback changed: " + logical);
                }
            }
            finally { LovePlusHighDefinitionUi.SetEnabled(previous); }
        }
    }
}
