using System;
using System.IO;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusTitleBarArtAssets /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 11;
        public void OnPreprocessBuild(BuildReport report) => Validate();

        public static void VerifyUiFromCommandLine()
        {
            Validate();
            LovePlusGameSettingsSmokeTest.RunVisualFromCommandLine();
            LovePlusEventGalleryUiSmokeTest.RunVisualFromCommandLine();
            LovePlusCapsuleGalleryUiSmokeTest.RunVisualFromCommandLine();
            Debug.Log("LOVEPLUS_TITLE_BAR_UI_OK: settings, gallery and Capsule live headings; native/HD and two portrait ratios");
        }

        public static void Validate()
        {
            const string name = "Com_M_Sel_Plate_V_Base";
            const string prefix = "Assets/Resources/LovePlusDemo/UI/TitleBarRedraw/";
            var root = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../unity-assets/bootstrap/LovePlusDemo/UI/TitleBarRedraw"));
            var catalog = JObject.Parse(File.ReadAllText(Path.Combine(root, "catalog.json")));
            var path = Path.Combine(root, name + ".png");
            using var hash = SHA256.Create();
            var digest = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
            var original = Path.GetFullPath(Path.Combine(Application.dataPath,
                "../unity-assets/content/LovePlusDemo/UI/Gallery/" + name + ".png"));
            var originalDigest = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(original))).Replace("-", "").ToLowerInvariant();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(prefix + name + ".png");
            var importer = (TextureImporter)AssetImporter.GetAtPath(prefix + name + ".png");
            if ((string)catalog["schema"] != "loveplus-title-bar-art-v1" || (string)catalog["id"] != name ||
                digest != (string)catalog["sha256"] || !File.Exists(path + ".meta") ||
                originalDigest != (string)catalog["sourceSha256"] ||
                (string)catalog["approvedSheetSha256"] != "1a54a052f82badf1e54708ca44566d564a2ca76955c0e0903dec3f3c9b1c221d" ||
                (int)catalog["width"] != 2016 || (int)catalog["height"] != 312 ||
                texture == null || texture.width != 2016 || texture.height != 312 ||
                !LovePlusBuildPreflightAudit.IsApprovedUiTextureFormat(texture.format) ||
                importer == null || importer.mipmapEnabled || importer.npotScale != TextureImporterNPOTScale.None ||
                importer.textureCompression != TextureImporterCompression.Uncompressed)
                throw new BuildFailedException("Title bar art bytes/meta/import differ; run tools.LovePlusTitleBarArt --check.");
            Debug.Log("LOVEPLUS_TITLE_BAR_ART_OK: 2016x312 RGBA32, source canvas and approved PNG SHA verified");
        }
    }
}
